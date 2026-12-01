"""Ses akışı: mikrofon + oyun sesi -> gecikme + sansür -> sanal kablo (VB-Cable).

    Mikrofon ──┬─> Vosk (kelime yakalama) ──> sansür aralıkları
               └─> gecikme tamponu ─> bip ─┐
    Oyun sesi ───> gecikme tamponu ────────┼─> karıştır ─> CABLE Input
                                           │
    TikTok LIVE Studio mikrofon olarak "CABLE Output" seçer.
"""
from __future__ import annotations

import sys
import threading
import time

import numpy as np

from .asr import ASR_RATE, Spotter
from .buffers import Censor, DelayFifo
from .config import Config
from .words import WordList


def _com_init() -> None:
    """Windows ses API'si her iş parçacığında COM ister."""
    if sys.platform == "win32":
        import ctypes
        ctypes.windll.ole32.CoInitializeEx(None, 0)  # COINIT_MULTITHREADED


def _find_speaker(sc, name: str | None):
    if not name:
        return sc.default_speaker()
    for s in sc.all_speakers():
        if name.lower() in s.name.lower():
            return s
    raise SystemExit(f"Çıkış cihazı bulunamadı: {name!r}. 'python main.py --cihazlar' ile listeleyin.")


def _find_mic(sc, name: str | None):
    if not name:
        return sc.default_microphone()
    for m in sc.all_microphones():
        if name.lower() in m.name.lower():
            return m
    raise SystemExit(f"Mikrofon bulunamadı: {name!r}. 'python main.py --cihazlar' ile listeleyin.")


def _find_loopback(sc, name: str | None):
    """Oyun sesini almak için hoparlörün/kulaklığın loopback'i."""
    spk = _find_speaker(sc, name)
    return sc.get_microphone(id=str(spk.name), include_loopback=True)


def list_devices() -> None:
    import soundcard as sc
    print("== Mikrofonlar (mic_device) ==")
    for m in sc.all_microphones():
        print("  ", m.name)
    print("== Çıkış cihazları (output_device / game_device) ==")
    for s in sc.all_speakers():
        print("  ", s.name)
    print(f"\nVarsayılan mikrofon: {sc.default_microphone().name}")
    print(f"Varsayılan hoparlör: {sc.default_speaker().name}")


class App:
    def __init__(self, cfg: Config):
        self.cfg = cfg
        self.rate = cfg.sample_rate
        if self.rate % ASR_RATE:
            raise SystemExit("sample_rate 16000'in katı olmalı (ör. 48000).")
        self.decim = self.rate // ASR_RATE
        self.block = int(self.rate * cfg.block_ms / 1000)
        target = int(self.rate * cfg.delay_ms / 1000)
        tol = int(self.rate * cfg.drift_tolerance_ms / 1000)
        self.mic_fifo = DelayFifo(1, target, tol)
        self.game_fifo = DelayFifo(2, target, tol)
        self.censor = Censor(self.rate, cfg.pad_ms, cfg.beep_hz, cfg.beep_volume)
        self.words = WordList.from_file(cfg.words_file)
        if not len(self.words):
            raise SystemExit(f"{cfg.words_file} boş. Yasaklı kelimeleri her satıra bir tane yazın.")
        self.running = threading.Event()
        self.beeps = 0

    # --- Kelime algılandığında -------------------------------------------
    def _on_hit(self, word: str, start_s: float, end_s: float) -> None:
        a, b = self.censor.add_seconds(start_s, end_s)
        self.beeps += 1
        late = b <= self.mic_fifo.head_index
        msg = f"[BİP] {word!r}  ({start_s:.2f}-{end_s:.2f} sn)"
        if late:
            msg += "  !! GEÇ KALINDI: kelime yayına çıktı, delay_ms değerini artırın"
        print(msg, flush=True)

    # --- İş parçacıkları --------------------------------------------------
    def _mic_loop(self, sc) -> None:
        _com_init()
        mic = _find_mic(sc, self.cfg.mic_device)
        print(f"Mikrofon : {mic.name}")
        with mic.recorder(samplerate=self.rate, channels=1, blocksize=self.block) as rec:
            while self.running.is_set():
                data = rec.record(numframes=self.block)  # (n, 1) float32
                mono = data[:, 0] if data.ndim == 2 else data
                self.mic_fifo.push(mono)
                # 48 kHz -> 16 kHz (ortalama alarak) -> Vosk
                n = len(mono) - len(mono) % self.decim
                small = mono[:n].reshape(-1, self.decim).mean(axis=1)
                pcm = (np.clip(small, -1, 1) * 32767).astype("<i2").tobytes()
                self.spotter.feed(pcm)

    def _game_loop(self, sc) -> None:
        _com_init()
        lb = _find_loopback(sc, self.cfg.game_device)
        print(f"Oyun sesi: {lb.name} (loopback)")
        with lb.recorder(samplerate=self.rate, channels=2, blocksize=self.block) as rec:
            while self.running.is_set():
                data = rec.record(numframes=self.block)
                if data.ndim == 1:
                    data = np.stack([data, data], axis=1)
                self.game_fifo.push(data[:, :2])

    def _out_loop(self, sc) -> None:
        _com_init()
        spk = _find_speaker(sc, self.cfg.output_device)
        print(f"Çıkış    : {spk.name}")
        if "cable" not in spk.name.lower():
            print("UYARI: Çıkış cihazı VB-Cable değil gibi görünüyor. "
                  "config.json'da output_device = \"CABLE Input\" olmalı.")
        mic_gain = self.cfg.mic_volume
        game_gain = self.cfg.game_volume if self.cfg.game_audio else 0.0
        with spk.player(samplerate=self.rate, channels=2, blocksize=self.block) as player:
            while self.running.is_set():
                mic, start, real = self.mic_fifo.pop(self.block)
                self.censor.apply(mic, start, real)
                out = np.repeat(mic, 2, axis=1) * mic_gain
                if self.cfg.game_audio:
                    game, _, _ = self.game_fifo.pop(self.block)
                    out += game * game_gain
                player.play(np.clip(out, -1.0, 1.0))

    def _thread(self, target, sc) -> threading.Thread:
        def wrapped():
            try:
                target(sc)
            except BaseException as e:  # hatayı ana döngüye bildir
                print(f"HATA ({target.__name__}): {e}", flush=True)
                self.running.clear()
        t = threading.Thread(target=wrapped, daemon=True, name=target.__name__)
        t.start()
        return t

    def run(self) -> None:
        import soundcard as sc

        print(f"Yasaklı kayıt sayısı: {len(self.words)}")
        print("Konuşma tanıma modeli yükleniyor...")
        self.spotter = Spotter(self.cfg.model_path, self.words, self._on_hit,
                               grammar_mode=self.cfg.grammar_mode)
        self.spotter.start()
        self.running.set()
        threads = [self._thread(self._mic_loop, sc), self._thread(self._out_loop, sc)]
        if self.cfg.game_audio:
            threads.append(self._thread(self._game_loop, sc))
        print(f"\nÇalışıyor. Gecikme: {self.cfg.delay_ms} ms. Durdurmak için Ctrl+C.\n")
        try:
            while self.running.is_set():
                time.sleep(0.5)
        except KeyboardInterrupt:
            print("\nDurduruluyor...")
        finally:
            self.running.clear()
            self.spotter.stop()
            for t in threads:
                t.join(timeout=2)
            print(f"Toplam bip: {self.beeps}")
