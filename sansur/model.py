"""Vosk Türkçe modelini indirme."""
from __future__ import annotations

import os
import sys
import urllib.request
import zipfile
from typing import Callable

MODEL_NAME = "vosk-model-small-tr-0.3"
URL = f"https://alphacephei.com/vosk/models/{MODEL_NAME}.zip"


def base_dir() -> str:
    """Programın klasörü (.exe ise exe'nin yanı)."""
    if getattr(sys, "frozen", False):
        return os.path.dirname(sys.executable)
    return os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def download_model(dest_dir: str, progress: Callable[[float], None] | None = None) -> str:
    os.makedirs(dest_dir, exist_ok=True)
    target = os.path.join(dest_dir, MODEL_NAME)
    if os.path.isdir(target):
        return target
    zpath = target + ".zip"

    def hook(blocks, bsize, total):
        if progress and total > 0:
            progress(min(1.0, blocks * bsize / total))

    urllib.request.urlretrieve(URL, zpath, hook)
    with zipfile.ZipFile(zpath) as z:
        z.extractall(dest_dir)
    os.remove(zpath)
    return target
