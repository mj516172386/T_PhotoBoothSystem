from __future__ import annotations

import os
import threading
from pathlib import Path

from PIL import Image, ImageFilter


class PortraitMattingError(RuntimeError):
    pass


_session = None
_session_lock = threading.Lock()
_gpu_runtime_ready = False


def _preload_gpu_runtime() -> None:
    """Load pip-installed CUDA and cuDNN DLLs before ONNX Runtime creates a session."""
    global _gpu_runtime_ready
    if _gpu_runtime_ready:
        return
    try:
        import onnxruntime as ort

        ort.preload_dlls()
    except Exception:
        # ONNX Runtime can still fall back to CPU on machines without an NVIDIA GPU.
        pass
    _gpu_runtime_ready = True


def _get_session():
    global _session
    if _session is not None:
        return _session
    with _session_lock:
        if _session is not None:
            return _session
        try:
            from rembg import new_session
        except ImportError as exc:
            raise PortraitMattingError(
                "尚未安装本地抠图库。请运行 install-gpu.ps1 安装 GPU 抠图依赖。"
            ) from exc
        model = os.getenv("MATTING_MODEL", "birefnet-portrait")
        try:
            _preload_gpu_runtime()
            _session = new_session(model)
        except Exception as exc:
            raise PortraitMattingError(
                f"无法加载本地抠图模型 {model}。首次运行会下载模型，请检查网络和安装说明。"
            ) from exc
        return _session


def _refine_alpha(image: Image.Image) -> Image.Image:
    """Keep wispy hair while softening tiny segmentation artifacts."""
    alpha = image.getchannel("A")
    smoothed = alpha.filter(ImageFilter.MedianFilter(3))
    feathered = smoothed.filter(ImageFilter.GaussianBlur(0.65))
    # Retain confident solid regions from the original matte.
    confident = alpha.point(lambda value: 255 if value >= 245 else 0)
    refined = Image.composite(alpha, feathered, confident)
    result = image.copy()
    result.putalpha(refined)
    return result


def remove_portrait_background(source: Path, destination: Path) -> Path:
    try:
        from rembg import remove
    except ImportError as exc:
        raise PortraitMattingError(
            "尚未安装本地抠图库。请运行 install-gpu.ps1 安装 GPU 抠图依赖。"
        ) from exc

    source_image = Image.open(source).convert("RGB")
    max_side = int(os.getenv("MATTING_MAX_SIDE", "2560"))
    if max(source_image.size) > max_side:
        source_image.thumbnail((max_side, max_side), Image.Resampling.LANCZOS)

    try:
        cutout = remove(
            source_image,
            session=_get_session(),
            alpha_matting=True,
            alpha_matting_foreground_threshold=235,
            alpha_matting_background_threshold=12,
            alpha_matting_erode_size=8,
            post_process_mask=True,
        )
    except Exception as exc:
        raise PortraitMattingError(f"本地 GPU 抠图失败: {exc}") from exc

    if not isinstance(cutout, Image.Image):
        cutout = Image.open(cutout)
    cutout = _refine_alpha(cutout.convert("RGBA"))
    bbox = cutout.getchannel("A").getbbox()
    if not bbox:
        raise PortraitMattingError("没有识别到人物，请调整站位和光线后重新拍照。")
    margin = 18
    left = max(0, bbox[0] - margin)
    top = max(0, bbox[1] - margin)
    right = min(cutout.width, bbox[2] + margin)
    bottom = min(cutout.height, bbox[3] + margin)
    cutout.crop((left, top, right, bottom)).save(destination, optimize=True)
    return destination
