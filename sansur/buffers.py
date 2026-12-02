"""Gecikme hattı ve bip sansürü (ses cihazından bağımsız, test edilebilir)."""
from __future__ import annotations

import threading
from collections import deque

import numpy as np


class DelayFifo:
    """Bir ses kaynağını sabit süre geciktiren tampon.

    Giriş ve çıkış cihazlarının saatleri birebir aynı değildir; uzun yayında
    tampon yavaşça büyür veya küçülür. Bunu düzeltmek için:

    * Seviye ``target + tolerance`` üstüne çıkarsa fazlalık atılır.
    * Tampon boşalırsa (ör. oyun sustuğunda Windows loopback veri göndermez)
      kaynak, tampon tekrar ``target`` seviyesine dolana kadar sessiz çalınır.
      Böylece ses geri geldiğinde de aynı gecikmeyle gelir.

    Her örneğin yakalama sırası (``head_index``) takip edilir; sansür
    aralıkları bu sıraya göre uygulanır.
    """

    def __init__(self, channels: int, target: int, tolerance: int):
        self.channels = channels
        self.target = target
        self.tolerance = tolerance
        self._chunks: deque[np.ndarray] = deque()
        self._size = 0
        self._lock = threading.Lock()
        self.head_index = 0  # kuyruğun başındaki örneğin yakalama sırası
        self._refilling = True
        self.dropped = 0
        self.underruns = 0

    @property
    def size(self) -> int:
        return self._size

    def push(self, block: np.ndarray) -> None:
        block = np.asarray(block, dtype=np.float32).reshape(-1, self.channels)
        if len(block) == 0:
            return
        with self._lock:
            self._chunks.append(block)
            self._size += len(block)

    def _take(self, n: int) -> np.ndarray:
        out = np.zeros((n, self.channels), dtype=np.float32)
        filled = 0
        while filled < n and self._chunks:
            c = self._chunks[0]
            k = min(n - filled, len(c))
            out[filled:filled + k] = c[:k]
            if k == len(c):
                self._chunks.popleft()
            else:
                self._chunks[0] = c[k:]
            filled += k
        self._size -= filled
        self.head_index += filled
        return out[:filled]

    def pop(self, n: int) -> tuple[np.ndarray, int, int]:
        """n örneklik blok döndür: (blok, ilk örneğin sırası, gerçek örnek sayısı).

        Gerçek örnekler bloğun başındadır; kalanı sessizliktir.
        """
        with self._lock:
            if self._size > self.target + self.tolerance:
                drop = self._size - self.target
                self._take(drop)
                self.dropped += drop
            if self._refilling:
                if self._size < self.target:
                    return np.zeros((n, self.channels), np.float32), self.head_index, 0
                self._refilling = False
            start = self.head_index
            data = self._take(n)
            real = len(data)
            if real < n:
                self.underruns += 1
                self._refilling = True
                data = np.concatenate(
                    [data, np.zeros((n - real, self.channels), np.float32)]
                )
            return data, start, real


class Censor:
    """Algılanan kelimelerin olduğu aralıkları bip, sessizlik veya bir ses dosyasıyla değiştirir.

    Aralıklar mikrofonun yakalama sırasına (örnek indeksine) göre tutulur.
    """

    MODES = ("beep", "silence", "sound")

    def __init__(self, rate: int, pad_ms: float = 80, beep_hz: float = 1000,
                 beep_gain: float = 0.25, fade_ms: float = 5, mode: str = "beep",
                 sound: np.ndarray | None = None):
        """``mode``: "beep" (bip), "silence" (sessizlik) veya "sound" (``sound`` dizisi
        döngüyle çalınır). ``beep_gain`` bip ve ses dosyasının seviyesidir."""
        if mode not in self.MODES:
            raise ValueError(f"Bilinmeyen sansür modu: {mode}")
        if mode == "sound" and (sound is None or len(sound) == 0):
            raise ValueError("Ses dosyası modu için ses verisi gerekli")
        self.rate = rate
        self.pad = int(rate * pad_ms / 1000)
        self.beep_hz = beep_hz
        self.beep_gain = beep_gain
        self.mode = mode
        self.sound = None if sound is None else np.asarray(sound, np.float32).reshape(-1)
        self.fade = max(1, int(rate * fade_ms / 1000))
        self._intervals: list[tuple[int, int]] = []
        self._lock = threading.Lock()

    def add_samples(self, a: int, b: int) -> tuple[int, int]:
        """Yakalama sırasına göre [a, b) aralığını sansürle."""
        with self._lock:
            self._intervals.append((a, b))
        return a, b

    def add_seconds(self, start_s: float, end_s: float) -> tuple[int, int]:
        a = max(0, int(start_s * self.rate) - self.pad)
        b = int(end_s * self.rate) + self.pad
        return self.add_samples(a, b)

    def _replacement(self, idx: np.ndarray) -> np.ndarray:
        if self.mode == "silence":
            return np.zeros(len(idx), np.float32)
        if self.mode == "sound":
            return self.beep_gain * self.sound[idx % len(self.sound)]
        return (self.beep_gain * np.sin(2 * np.pi * self.beep_hz * idx / self.rate)).astype(np.float32)

    def apply(self, block: np.ndarray, start: int, real: int) -> int:
        """``block[:real]`` üzerinde (yerinde) sansür uygula. Bip uygulanan örnek sayısını döndürür."""
        if real <= 0:
            return 0
        end = start + real
        with self._lock:
            # Artık geçmişte kalan aralıkları at.
            self._intervals = [iv for iv in self._intervals if iv[1] > start]
            hits = [iv for iv in self._intervals if iv[0] < end]
        if not hits:
            return 0
        idx = np.arange(start, end)
        mask = np.zeros(real, dtype=np.float32)
        for a, b in hits:
            # Kenarlarda kısa yumuşak geçiş: tık sesi olmasın.
            ramp = np.minimum(idx - a, b - idx) / self.fade
            mask = np.maximum(mask, np.clip(ramp, 0.0, 1.0))
        if not mask.any():
            return 0
        repl = self._replacement(idx)
        seg = block[:real]
        m = mask[:, None]
        seg[:] = seg * (1 - m) + repl[:, None] * m
        return int((mask > 0).sum())
