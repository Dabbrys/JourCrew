"""Ses işleme yardımcıları: örnekleme hızı düşürme ve WAV okuma."""
from __future__ import annotations

import wave

import numpy as np


class Decimator:
    """Örnekleme hızını tam sayı katına böler (ör. 48 kHz -> 16 kHz).

    Basit ortalama almak yüksek frekansları konuşma bandına katlar (aliasing)
    ve tanımayı bozar. Burada önce alçak geçiren bir FIR süzgeç uygulanır,
    sonra her ``factor``'üncü örnek alınır. Bloklar arasında durum saklanır;
    akış hangi boyutta bloklara bölünürse bölünsün sonuç aynıdır.
    """

    def __init__(self, factor: int, taps: int | None = None):
        if factor < 1:
            raise ValueError("factor >= 1 olmalı")
        self.factor = factor
        n = taps or 32 * factor + 1
        # Kesim: yeni Nyquist'in %90'ı (16 kHz için ~7,2 kHz)
        cutoff = 0.45 / factor
        m = np.arange(n) - (n - 1) / 2
        h = 2 * cutoff * np.sinc(2 * cutoff * m) * np.blackman(n)
        self.h = (h / h.sum()).astype(np.float32)
        self._hist = np.zeros(n - 1, np.float32)
        self._phase = 0

    def process(self, x: np.ndarray) -> np.ndarray:
        x = np.asarray(x, dtype=np.float32).reshape(-1)
        if self.factor == 1:
            return x.copy()
        buf = np.concatenate([self._hist, x])
        y = np.convolve(buf, self.h, mode="valid")  # len(y) == len(x)
        self._hist = buf[len(buf) - (len(self.h) - 1):]
        out = y[self._phase::self.factor]
        self._phase = (self._phase - len(x)) % self.factor
        return out


def load_wav(path: str, rate: int) -> np.ndarray:
    """WAV dosyasını mono float32 olarak ``rate`` hızında döndür.

    8, 16, 24 ve 32 bit PCM desteklenir.
    """
    with wave.open(path, "rb") as w:
        ch, width, src_rate, n = w.getnchannels(), w.getsampwidth(), w.getframerate(), w.getnframes()
        raw = w.readframes(n)
    if width == 1:
        data = (np.frombuffer(raw, np.uint8).astype(np.float32) - 128) / 128
    elif width == 2:
        data = np.frombuffer(raw, "<i2").astype(np.float32) / 32768
    elif width == 3:
        b = np.frombuffer(raw, np.uint8).reshape(-1, 3).astype(np.int32)
        v = b[:, 0] | (b[:, 1] << 8) | (b[:, 2] << 16)
        v = np.where(v >= 1 << 23, v - (1 << 24), v)
        data = v.astype(np.float32) / (1 << 23)
    elif width == 4:
        data = np.frombuffer(raw, "<i4").astype(np.float32) / 2**31
    else:
        raise ValueError(f"Desteklenmeyen WAV biçimi ({width * 8} bit)")
    data = data.reshape(-1, ch).mean(axis=1)
    if len(data) == 0:
        raise ValueError("WAV dosyası boş")
    if src_rate != rate:
        dur = len(data) / src_rate
        t_new = np.arange(int(dur * rate)) / rate
        data = np.interp(t_new, np.arange(len(data)) / src_rate, data)
    return data.astype(np.float32)
