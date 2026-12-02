"""Ses akışı: mikrofon (+ isteğe bağlı oyun sesi) -> gecikme + sansür -> sanal kablo (VB-Cable).

    Mikrofon ──┬─> Vosk (kelime yakalama) ──> sansür aralıkları
               └─> gecikme tamponu ─> bip ─┐
    Oyun sesi ───> gecikme tamponu ────────┼─> karıştır ─> CABLE Input
     (yalnızca tam senkron modunda)        │
    TikTok LIVE Studio mikrofon olarak "CABLE Output" seçer.
"""
from __future__ import annotations

import sys
import threading
from typing import Callable

import numpy as np

from .asr import ASR_RATE, Spotter
from .buffers import Censor, DelayFifo
from .config import Config
from .dsp import Decimator, load_wav
from .words import WordList

Log = Callable[[str], None]


def _com_init() -> None:
    """Windows ses API'si her iş parçacığında COM ister."""
    if sys.platform == "win32":
        import ctypes
        ctypes.windll.ole32.CoInitializeEx(None, 0)  # COINIT_MULTITHREADED


class DeviceError(RuntimeError):
    pass


def _find_speaker(sc, name: str | None):
    if not name:
        return sc.default_speaker()
    for s in sc.all_speakers():
        if name.lower() in s.name.lower():
            return s
    raise DeviceError(f"Çıkış cihazı bulunamadı: {name!r}")


def _find_mic(sc, name: str | None):
    if not name:
        return sc.default_microphone()
    for m in sc.all_microphones():
        if name.lower() in m.name.lower():
            return m
    raise DeviceError(f"Mikrofon bulunamadı: {name!r}")


def _find_loopback(sc, name: str | None):
    """Oyun sesini almak için hoparlörün/kulaklığın loopback'i."""
    spk = _find_speaker(sc, name)
    return sc.get_microphone(id=str(spk.name), include_loopback=True)


def device_names() -> tuple[list[str], list[str]]:
    """(mikrofonlar, çıkış cihazları)"""
    import soundcard as sc
    return [m.name for m in sc.all_microphones()], [s.name for s in sc.all_speakers()]


def list_devices() -> None:
    import soundcard as sc
    mics, spks = device_names()
    print("== Mikrofonlar (mic_device) ==")
    for m in mics:
        print("  ", m)
    print("== Çıkış cihazları (output_device / game_device) ==")
    for s in spks:
        print("  ", s)
    print(f"\nVarsayılan mikrofon: {sc.default_microphone().name}")
    print(f"Varsayılan hoparlör: {sc.default_speaker().name}")


class App:
    def __init__(self, cfg: Config, log: Log = print):
        self.cfg = cfg
        self.log = log
        self.rate = cfg.sample_rate
        if self.rate % ASR_RATE:
            raise ValueError("sample_rate 16000'in katı olmalı (ör. 48000).")
        self.decim = self.rate // ASR_RATE
        self.block = int(self.rate * cfg.block_ms / 1000)
        target = int(self.rate * cfg.delay_ms / 1000)
        tol = int(self.rate * cfg.drift_tolerance_ms / 1000)
        self.mic_fifo = DelayFifo(1, target, tol)
        self.game_fifo = DelayFifo(2, target, tol)
        self.censor = self._make_censor(cfg, log)
        self.decimator = Decimator(self.decim)
        self.words = WordList.from_file(cfg.words_file)
        if not len(self.words):
            raise ValueError("Yasaklı kelime listesi boş.")
        self.running = threading.Event()
        self.beeps = 0
        self.mic_level = 0.0
        # Panik tuşu: mikrofon çıkışını tamamen kapatır. Ses geciktiği için
        # basıldığı anda son ``delay_ms`` içinde söylenenler de yayına çıkmaz.
        self.muted = False
        self.on_stopped: Callable[[], None] | None = None
        self._threads: list[threading.Thread] = []
        self.spotter: Spotter | None = None

    @staticmethod
    def _make_censor(cfg: Config, log: Log) -> Censor:
        mode, sound = cfg.censor_mode, None
        if mode == "sound":
            try:
                sound = load_wav(cfg.censor_sound, cfg.sample_rate)
            except Exception as e:
                log(f"UYARI: Sansür ses dosyası okunamadı ({e}). Bip kullanılacak.")
                mode = "beep"
        elif mode not in Censor.MODES:
            log(f"UYARI: Bilinmeyen sansür modu {mode!r}. Bip kullanılacak.")
            mode = "beep"
        return Censor(cfg.sample_rate, cfg.pad_ms, cfg.beep_hz, cfg.beep_volume,
                      mode=mode, sound=sound)

    def toggle_mute(self) -> bool:
        self.muted = not self.muted
        self.log("Mikrofon SUSTURULDU (panik tuşu)" if self.muted else "Mikrofon açıldı")
        return self.muted

    def test_beep(self, seconds: float = 0.5) -> None:
        """Şu an söylenen sesi sansürle: gecikme sonunda yayında sansür sesi duyulmalı."""
        now = self.mic_fifo.head_index + self.mic_fifo.size
        self.censor.add_samples(now, now + int(self.rate * seconds))
        self.log(f"Test: {self.cfg.delay_ms} ms sonra yayında sansür sesi duyulmalı.")

    # --- Kelime algılandığında -------------------------------------------
    def _on_hit(self, word: str, start_s: float, end_s: float) -> None:
        a, b = self.censor.add_seconds(start_s, end_s)
        self.beeps += 1
        msg = f"[BİP] {word}  ({start_s:.2f}-{end_s:.2f} sn)"
        if b <= self.mic_fifo.head_index:
            msg += "  !! GEÇ KALINDI: kelime yayına çıktı, gecikmeyi artırın"
        self.log(msg)

    # --- İş parçacıkları --------------------------------------------------
    def _mic_loop(self, sc) -> None:
        _com_init()
        mic = _find_mic(sc, self.cfg.mic_device)
        self.log(f"Mikrofon : {mic.name}")
        with mic.recorder(samplerate=self.rate, channels=1, blocksize=self.block) as rec:
            while self.running.is_set():
                data = rec.record(numframes=self.block)  # (n, 1) float32
                mono = data[:, 0] if data.ndim == 2 else data
                if len(mono):
                    self.mic_level = float(np.abs(mono).max())
                self.mic_fifo.push(mono)
                # 48 kHz -> 16 kHz (alçak geçiren süzgeçle) -> Vosk
                small = self.decimator.process(mono)
                pcm = (np.clip(small, -1, 1) * 32767).astype("<i2").tobytes()
                self.spotter.feed(pcm)

    def _game_loop(self, sc) -> None:
        _com_init()
        lb = _find_loopback(sc, self.cfg.game_device)
        self.log(f"Oyun sesi: {lb.name} (loopback)")
        with lb.recorder(samplerate=self.rate, channels=2, blocksize=self.block) as rec:
            while self.running.is_set():
                data = rec.record(numframes=self.block)
                if data.ndim == 1:
                    data = np.stack([data, data], axis=1)
                self.game_fifo.push(data[:, :2])

    def _out_loop(self, sc) -> None:
        _com_init()
        spk = _find_speaker(sc, self.cfg.output_device)
        self.log(f"Çıkış    : {spk.name}")
        if "cable" not in spk.name.lower():
            self.log("UYARI: Çıkış cihazı VB-Cable değil gibi görünüyor. "
                     "Çıkış olarak 'CABLE Input' seçilmeli.")
        mic_gain = self.cfg.mic_volume
        game_gain = self.cfg.game_volume
        with spk.player(samplerate=self.rate, channels=2, blocksize=self.block) as player:
            while self.running.is_set():
                mic, start, real = self.mic_fifo.pop(self.block)
                self.censor.apply(mic, start, real)
                if self.muted:
                    mic[:] = 0
                out = np.repeat(mic, 2, axis=1) * mic_gain
                if self.cfg.game_audio:
                    game, _, _ = self.game_fifo.pop(self.block)
                    out += game * game_gain
                player.play(np.clip(out, -1.0, 1.0))

    def _thread(self, target, sc) -> None:
        def wrapped():
            try:
                target(sc)
            except Exception as e:
                self.log(f"HATA: {e}")
                self.stop()
        t = threading.Thread(target=wrapped, daemon=True, name=target.__name__)
        t.start()
        self._threads.append(t)

    def start(self) -> None:
        """Arka planda başlatır (bloklamaz)."""
        import soundcard as sc

        self.log(f"Yasaklı kayıt sayısı: {len(self.words)}")
        self.log("Konuşma tanıma modeli yükleniyor...")
        self.spotter = Spotter(self.cfg.model_path, self.words, self._on_hit,
                               grammar_mode=self.cfg.grammar_mode, log=self.log)
        self.spotter.start()
        self.running.set()
        self._thread(self._mic_loop, sc)
        self._thread(self._out_loop, sc)
        if self.cfg.game_audio:
            self._thread(self._game_loop, sc)
        mode = "tam senkron (oyun sesi de gecikmeli)" if self.cfg.game_audio else "basit (yalnızca mikrofon)"
        self.log(f"Çalışıyor. Gecikme: {self.cfg.delay_ms} ms, mod: {mode}.")

    def stop(self) -> None:
        if not self.running.is_set():
            return
        self.running.clear()
        if self.spotter:
            self.spotter.stop()
        self.log(f"Durduruldu. Toplam bip: {self.beeps}")
        if self.on_stopped:
            self.on_stopped()

    def run(self) -> None:
        """Komut satırı: Ctrl+C'ye kadar çalış."""
        import time
        self.start()
        try:
            while self.running.is_set():
                time.sleep(0.5)
        except KeyboardInterrupt:
            pass
        finally:
            self.stop()
