from __future__ import annotations

import base64
import io
import json
import os
import socket
import sys
import threading
import time
import traceback
import urllib.parse
import uuid
import webbrowser
from http import HTTPStatus
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

from PIL import Image, ImageFilter

from matting import PortraitMattingError, remove_portrait_background


SOURCE_ROOT = Path(__file__).resolve().parent
RESOURCE_ROOT = Path(getattr(sys, "_MEIPASS", SOURCE_ROOT))
RUNTIME_ROOT = Path(sys.executable).resolve().parent if getattr(sys, "frozen", False) else SOURCE_ROOT
STATIC_DIR = RESOURCE_ROOT / "static"
UI_DIR = RESOURCE_ROOT / "UI" if getattr(sys, "frozen", False) else SOURCE_ROOT.parent / "UI"
OUTPUT_DIR = RUNTIME_ROOT / "output"
MODEL_DIR = RUNTIME_ROOT / "models"
os.environ.setdefault("U2NET_HOME", str(MODEL_DIR))
SHARE_DIR = OUTPUT_DIR / "share"
CAPTURE_DIR = OUTPUT_DIR / "captures"
FOREGROUND_DIR = OUTPUT_DIR / "foregrounds"
for directory in (SHARE_DIR, CAPTURE_DIR, FOREGROUND_DIR, MODEL_DIR):
    directory.mkdir(parents=True, exist_ok=True)

COVER_NAMES = ("兴国寺.png", "董永公园.png", "董永祠.png", "麻大湖.png")
ALLOWED_STATIC_PREFIXES = ("/static/", "/ui/", "/share/")
MAX_BODY_BYTES = 24 * 1024 * 1024


def _json_bytes(payload: dict) -> bytes:
    return json.dumps(payload, ensure_ascii=False).encode("utf-8")


def _decode_data_url(data_url: str) -> bytes:
    if "," not in data_url:
        raise ValueError("图片数据格式错误")
    header, encoded = data_url.split(",", 1)
    if ";base64" not in header:
        raise ValueError("图片不是 base64 数据")
    return base64.b64decode(encoded, validate=True)


def _safe_output_name(name: str) -> str:
    clean_name = Path(name).name
    if clean_name not in COVER_NAMES:
        raise ValueError("未找到选择的背景图")
    return clean_name


def _contain(image: Image.Image, size: tuple[int, int]) -> Image.Image:
    result = image.copy()
    result.thumbnail(size, Image.Resampling.LANCZOS)
    return result


def _compose_result(
    cover_name: str, foreground_path: Path, note_data_url: str | None
) -> Path:
    background = Image.open(UI_DIR / "Covers" / cover_name).convert("RGBA")
    foreground = Image.open(foreground_path).convert("RGBA")
    canvas_w, canvas_h = background.size

    person = _contain(foreground, (int(canvas_w * 0.78), int(canvas_h * 0.91)))
    alpha = person.getchannel("A")
    bbox = alpha.getbbox()
    if bbox:
        person = person.crop(bbox)
        alpha = person.getchannel("A")

    x = (canvas_w - person.width) // 2
    y = canvas_h - person.height

    shadow_alpha = alpha.filter(ImageFilter.GaussianBlur(max(4, canvas_w // 260)))
    shadow = Image.new("RGBA", person.size, (43, 28, 18, 0))
    shadow.putalpha(shadow_alpha.point(lambda value: int(value * 0.28)))
    background.alpha_composite(shadow, (x + max(4, canvas_w // 220), y + max(5, canvas_h // 180)))
    background.alpha_composite(person, (x, y))

    if note_data_url:
        note = Image.open(io.BytesIO(_decode_data_url(note_data_url))).convert("RGBA")
        note = _contain(note, (int(canvas_w * 0.82), int(canvas_h * 0.18)))
        note_x = (canvas_w - note.width) // 2
        note_y = canvas_h - note.height - int(canvas_h * 0.025)
        note_card = Image.new("RGBA", (note.width + 48, note.height + 28), (255, 247, 224, 205))
        background.alpha_composite(note_card, (note_x - 24, note_y - 14))
        background.alpha_composite(note, (note_x, note_y))

    result_id = f"{time.strftime('%Y%m%d-%H%M%S')}-{uuid.uuid4().hex[:8]}"
    result_path = SHARE_DIR / f"{result_id}.jpg"
    flattened = Image.new("RGB", background.size, (248, 239, 217))
    flattened.paste(background, mask=background.getchannel("A"))
    flattened.save(result_path, quality=94, optimize=True, progressive=True)
    return result_path


def _host_for_qr(request_host: str) -> str:
    configured = os.getenv("PUBLIC_BASE_URL", "").strip().rstrip("/")
    if configured:
        return configured
    port = int(os.getenv("PORT", "8765"))
    try:
        udp = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        udp.connect(("8.8.8.8", 80))
        lan_ip = udp.getsockname()[0]
        udp.close()
        return f"http://{lan_ip}:{port}"
    except OSError:
        return f"http://{request_host}"


class KioskHandler(SimpleHTTPRequestHandler):
    server_version = "PhotoKiosk/1.0"

    def log_message(self, fmt: str, *args: object) -> None:
        sys.stdout.write(f"[{self.log_date_time_string()}] {fmt % args}\n")

    def _send_json(self, payload: dict, status: int = HTTPStatus.OK) -> None:
        body = _json_bytes(payload)
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def _send_file(self, path: Path) -> None:
        if not path.is_file():
            self.send_error(HTTPStatus.NOT_FOUND)
            return
        content_type = self.guess_type(str(path))
        stat = path.stat()
        self.send_response(HTTPStatus.OK)
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(stat.st_size))
        self.send_header("Cache-Control", "no-cache")
        self.end_headers()
        with path.open("rb") as file:
            self.copyfile(file, self.wfile)

    def _resolve_file(self, parsed_path: str) -> Path | None:
        decoded = urllib.parse.unquote(parsed_path)
        roots = {
            "/static/": STATIC_DIR,
            "/ui/": UI_DIR,
            "/share/": SHARE_DIR,
        }
        for prefix, root in roots.items():
            if decoded.startswith(prefix):
                candidate = (root / decoded[len(prefix) :]).resolve()
                if root.resolve() in candidate.parents or candidate == root.resolve():
                    return candidate
        return None

    def do_GET(self) -> None:
        parsed = urllib.parse.urlparse(self.path)
        if parsed.path == "/":
            self._send_file(STATIC_DIR / "index.html")
            return
        if parsed.path == "/api/config":
            self._send_json(
                {
                    "covers": [
                        {"name": name.removesuffix(".png"), "file": name}
                        for name in COVER_NAMES
                        if (UI_DIR / "Covers" / name).exists()
                    ],
                    "model": os.getenv("MATTING_MODEL", "birefnet-portrait"),
                }
            )
            return
        if parsed.path == "/health":
            self._send_json({"status": "ok"})
            return
        if parsed.path == "/api/runtime":
            try:
                import onnxruntime as ort

                ort.preload_dlls()
                self._send_json(
                    {
                        "python": sys.version.split()[0],
                        "frozen": bool(getattr(sys, "frozen", False)),
                        "providers": ort.get_available_providers(),
                        "model_dir": str(MODEL_DIR),
                    }
                )
            except Exception as exc:
                self._send_json({"error": str(exc)}, HTTPStatus.SERVICE_UNAVAILABLE)
            return
        file_path = self._resolve_file(parsed.path)
        if file_path:
            self._send_file(file_path)
            return
        self.send_error(HTTPStatus.NOT_FOUND)

    def do_POST(self) -> None:
        parsed = urllib.parse.urlparse(self.path)
        if parsed.path != "/api/process":
            self.send_error(HTTPStatus.NOT_FOUND)
            return
        try:
            length = int(self.headers.get("Content-Length", "0"))
            if not 0 < length <= MAX_BODY_BYTES:
                raise ValueError("上传图片大小不正确")
            payload = json.loads(self.rfile.read(length))
            cover_name = _safe_output_name(payload["cover"])
            photo_bytes = _decode_data_url(payload["photo"])
            note = payload.get("note")

            capture_path = CAPTURE_DIR / f"{uuid.uuid4().hex}.jpg"
            capture_path.write_bytes(photo_bytes)
            foreground_path = FOREGROUND_DIR / f"{capture_path.stem}.png"
            remove_portrait_background(capture_path, foreground_path)
            result_path = _compose_result(cover_name, foreground_path, note)

            share_url = f"{_host_for_qr(self.headers.get('Host', '127.0.0.1:8765'))}/share/{result_path.name}"
            self._send_json(
                {
                    "ok": True,
                    "result": f"/share/{result_path.name}",
                    "share_url": share_url,
                    "qr": f"/api/qr?url={urllib.parse.quote(share_url, safe='')}",
                }
            )
        except PortraitMattingError as exc:
            self._send_json({"ok": False, "error": str(exc)}, HTTPStatus.SERVICE_UNAVAILABLE)
        except Exception as exc:
            traceback.print_exc()
            self._send_json({"ok": False, "error": str(exc)}, HTTPStatus.BAD_REQUEST)

    def do_HEAD(self) -> None:
        self.send_error(HTTPStatus.METHOD_NOT_ALLOWED)


class QrKioskHandler(KioskHandler):
    def do_GET(self) -> None:
        parsed = urllib.parse.urlparse(self.path)
        if parsed.path != "/api/qr":
            super().do_GET()
            return
        try:
            import qrcode

            target = urllib.parse.parse_qs(parsed.query).get("url", [""])[0]
            if not target.startswith(("http://", "https://")):
                raise ValueError("二维码地址不正确")
            qr = qrcode.QRCode(version=None, box_size=12, border=3)
            qr.add_data(target)
            qr.make(fit=True)
            image = qr.make_image(fill_color="#5e463c", back_color="#fffaf0")
            buffer = io.BytesIO()
            image.save(buffer, format="PNG")
            body = buffer.getvalue()
            self.send_response(HTTPStatus.OK)
            self.send_header("Content-Type", "image/png")
            self.send_header("Content-Length", str(len(body)))
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            self.wfile.write(body)
        except Exception as exc:
            self._send_json({"ok": False, "error": str(exc)}, HTTPStatus.BAD_REQUEST)


def main() -> None:
    host = os.getenv("HOST", "0.0.0.0")
    port = int(os.getenv("PORT", "8765"))
    server = ThreadingHTTPServer((host, port), QrKioskHandler)
    local_url = f"http://127.0.0.1:{port}"
    print(f"时光印记服务已启动: {local_url}")
    print("按 Ctrl+C 停止服务")
    if os.getenv("KIOSK_OPEN_BROWSER", "1") != "0":
        threading.Timer(1.0, lambda: webbrowser.open(local_url)).start()
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()


if __name__ == "__main__":
    main()
