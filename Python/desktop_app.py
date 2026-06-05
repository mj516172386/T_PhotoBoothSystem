from __future__ import annotations

import os
import socket
import subprocess
import sys
import time
import urllib.request
from typing import Any

import webview

class DesktopApi:
    def __init__(self) -> None:
        self.window: Any | None = None

    def close_app(self) -> None:
        if self.window is not None:
            self.window.destroy()


def _wait_for_service(url: str, timeout: float = 20.0) -> None:
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        try:
            with opener.open(f"{url}/health", timeout=1.0) as response:
                if response.status == 200:
                    return
        except OSError:
            time.sleep(0.25)
    raise RuntimeError("本地服务启动超时，请重新启动应用。")


def _port_in_use(port: int) -> bool:
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as client:
        client.settimeout(0.3)
        return client.connect_ex(("127.0.0.1", port)) == 0


def _start_service_process() -> subprocess.Popen[bytes]:
    port = int(os.getenv("PORT", "8765"))
    if _port_in_use(port):
        raise RuntimeError(f"端口 {port} 已被占用，请先关闭已运行的时光印记。")

    if getattr(sys, "frozen", False):
        command = [sys.executable, "--service"]
    else:
        command = [sys.executable, str(__file__), "--service"]
    environment = os.environ.copy()
    environment["KIOSK_OPEN_BROWSER"] = "0"
    creationflags = getattr(subprocess, "CREATE_NO_WINDOW", 0)
    return subprocess.Popen(command, env=environment, creationflags=creationflags)


def _run_service() -> None:
    os.environ["KIOSK_OPEN_BROWSER"] = "0"
    from server import main as run_server

    run_server()


def main() -> None:
    port = int(os.getenv("PORT", "8765"))
    local_url = f"http://127.0.0.1:{port}"
    fullscreen = os.getenv("KIOSK_FULLSCREEN", "1") != "0"

    service = _start_service_process()
    api = DesktopApi()
    try:
        _wait_for_service(local_url)
        api.window = webview.create_window(
            "时光印记",
            local_url,
            js_api=api,
            fullscreen=fullscreen,
            frameless=True,
            easy_drag=False,
            resizable=False,
            text_select=False,
            zoomable=False,
            background_color="#ead5b3",
        )
        webview.start(gui="edgechromium", debug=False)
    finally:
        service.terminate()
        try:
            service.wait(timeout=5)
        except subprocess.TimeoutExpired:
            service.kill()


if __name__ == "__main__":
    if "--service" in sys.argv:
        _run_service()
    else:
        main()
