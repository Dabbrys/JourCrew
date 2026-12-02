"""Sistem genelinde kısayol tuşu (Windows). Program arka plandayken de çalışır."""
from __future__ import annotations

import sys
import threading
from typing import Callable

MOD_ALT, MOD_CONTROL, MOD_SHIFT, MOD_NOREPEAT = 0x1, 0x2, 0x4, 0x4000
WM_HOTKEY, WM_QUIT = 0x0312, 0x0012

_NAMED = {
    "PAUSE": 0x13, "SCROLLLOCK": 0x91, "INSERT": 0x2D, "HOME": 0x24, "END": 0x23,
    "PAGEUP": 0x21, "PAGEDOWN": 0x22, "SPACE": 0x20,
    **{f"NUM{i}": 0x60 + i for i in range(10)},
    **{f"F{i}": 0x6F + i for i in range(1, 25)},
}
_MODS = {"CTRL": MOD_CONTROL, "CONTROL": MOD_CONTROL, "SHIFT": MOD_SHIFT, "ALT": MOD_ALT}


def parse_hotkey(text: str) -> tuple[int, int]:
    """'Ctrl+Shift+M' veya 'F9' -> (modifier bayrakları, sanal tuş kodu)."""
    parts = [p.strip().upper() for p in text.replace("-", "+").split("+") if p.strip()]
    if not parts:
        raise ValueError("Kısayol boş")
    mods = 0
    for p in parts[:-1]:
        if p not in _MODS:
            raise ValueError(f"Bilinmeyen değiştirici tuş: {p}")
        mods |= _MODS[p]
    key = parts[-1]
    if key in _NAMED:
        vk = _NAMED[key]
    elif len(key) == 1 and (key.isascii() and key.isalnum()):
        vk = ord(key)
    else:
        raise ValueError(f"Bilinmeyen tuş: {key}")
    return mods, vk


class GlobalHotkey(threading.Thread):
    """Tuşa basılınca ``callback``'i (bu iş parçacığında) çağırır."""

    def __init__(self, text: str, callback: Callable[[], None],
                 on_error: Callable[[str], None] = print):
        super().__init__(daemon=True, name="hotkey")
        self.mods, self.vk = parse_hotkey(text)
        self.text = text
        self.callback = callback
        self.on_error = on_error
        self._tid: int | None = None

    def run(self) -> None:
        if sys.platform != "win32":
            return
        import ctypes
        from ctypes import wintypes

        user32 = ctypes.windll.user32
        kernel32 = ctypes.windll.kernel32
        self._tid = kernel32.GetCurrentThreadId()
        if not user32.RegisterHotKey(None, 1, self.mods | MOD_NOREPEAT, self.vk):
            self.on_error(f"UYARI: '{self.text}' kısayolu alınamadı "
                          "(başka bir program kullanıyor olabilir).")
            return
        try:
            msg = wintypes.MSG()
            while user32.GetMessageW(ctypes.byref(msg), None, 0, 0) > 0:
                if msg.message == WM_HOTKEY:
                    try:
                        self.callback()
                    except Exception as e:  # kısayol iş parçacığı ölmesin
                        self.on_error(f"HATA: {e}")
        finally:
            user32.UnregisterHotKey(None, 1)

    def stop(self) -> None:
        if sys.platform == "win32" and self._tid:
            import ctypes
            ctypes.windll.user32.PostThreadMessageW(self._tid, WM_QUIT, 0, 0)
