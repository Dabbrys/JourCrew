"""Vosk ile gerçek zamanlı kelime yakalama (tamamen bilgisayarda, internetsiz).

Vosk işlemcide (CPU) çalışır; AMD veya NVIDIA ekran kartından bağımsızdır.
"""
from __future__ import annotations

import json
import queue
import threading
from typing import Callable

from .words import WordList, load_model_vocab

ASR_RATE = 16000

# (kelime, başlangıç_sn, bitiş_sn) -> None
HitCallback = Callable[[str, float, float], None]


class Spotter(threading.Thread):
    def __init__(self, model_path: str, words: WordList, on_hit: HitCallback,
                 grammar_mode: bool = True, log: Callable[[str], None] = print):
        super().__init__(daemon=True, name="asr")
        self.words = words
        self.on_hit = on_hit
        self.log = log
        self._q: queue.Queue[bytes | None] = queue.Queue()
        self._seen: set[tuple[str, int]] = set()

        import vosk  # ağır içe aktarma; yalnızca gerektiğinde

        vosk.SetLogLevel(-1)
        self.model = vosk.Model(model_path)
        grammar = None
        if grammar_mode:
            vocab = load_model_vocab(model_path)
            gwords, missing = words.grammar(vocab)
            if missing:
                self.log("UYARI: Şu kayıtlar modelin sözlüğünde yok, tanınamayabilir: "
                         + ", ".join(missing))
            if not gwords:
                raise SystemExit("Yasaklı listede modelin tanıdığı hiçbir kelime yok.")
            grammar = json.dumps(gwords + ["[unk]"], ensure_ascii=False)
        rec = (vosk.KaldiRecognizer(self.model, ASR_RATE, grammar) if grammar
               else vosk.KaldiRecognizer(self.model, ASR_RATE))
        rec.SetWords(True)
        if hasattr(rec, "SetPartialWords"):
            rec.SetPartialWords(True)
        else:
            self.log("UYARI: Vosk sürümünüz eski (SetPartialWords yok); "
                     "algılama gecikebilir. 'pip install -U vosk' çalıştırın.")
        self.rec = rec

    def feed(self, pcm16: bytes) -> None:
        self._q.put(pcm16)

    def stop(self) -> None:
        self._q.put(None)

    def _handle(self, items: list[dict]) -> None:
        for w in items:
            word = w.get("word", "")
            if word == "[unk]" or "start" not in w:
                continue
            if not self.words.matches(word):
                continue
            # Aynı kelime ara sonuçlarda tekrar tekrar gelir; bir kez bildir.
            key = (word, int(w["start"] * 5))
            if key in self._seen:
                continue
            self._seen.add(key)
            self.on_hit(word, float(w["start"]), float(w["end"]))

    def run(self) -> None:
        while True:
            data = self._q.get()
            if data is None:
                return
            if self.rec.AcceptWaveform(data):
                self._handle(json.loads(self.rec.Result()).get("result", []))
                self._seen.clear()
            else:
                self._handle(json.loads(self.rec.PartialResult()).get("partial_result", []))
