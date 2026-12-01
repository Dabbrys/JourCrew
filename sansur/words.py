"""Yasaklı kelime listesi: okuma, normalleştirme ve eşleştirme."""
from __future__ import annotations

import os
import re

_TR_UPPER = str.maketrans({"I": "ı", "İ": "i"})
_NON_WORD = re.compile(r"[^\wçğıöşüâîû]+", re.UNICODE)


def normalize(word: str) -> str:
    """Türkçe kurallarına göre küçült ve noktalama işaretlerini at."""
    return _NON_WORD.sub("", word.translate(_TR_UPPER).lower())


class WordList:
    """Listede iki tür kayıt olabilir:

    * ``kelime``  -> yalnızca tam eşleşme
    * ``kelime*`` -> bu kökle başlayan her kelime (ek almış halleri de dahil)
    """

    def __init__(self, entries: list[str]):
        self.exact: set[str] = set()
        self.prefixes: list[str] = []
        for raw in entries:
            raw = raw.strip()
            if not raw or raw.startswith("#"):
                continue
            if raw.endswith("*"):
                stem = normalize(raw[:-1])
                if stem:
                    self.prefixes.append(stem)
            else:
                w = normalize(raw)
                if w:
                    self.exact.add(w)

    @classmethod
    def from_file(cls, path: str) -> "WordList":
        with open(path, encoding="utf-8-sig") as f:
            return cls(f.readlines())

    def __len__(self) -> int:
        return len(self.exact) + len(self.prefixes)

    def matches(self, word: str) -> bool:
        w = normalize(word)
        if not w:
            return False
        return w in self.exact or any(w.startswith(p) for p in self.prefixes)

    def grammar(self, vocab: set[str] | None) -> tuple[list[str], list[str]]:
        """Vosk'un yalnızca bu kelimeleri araması için gramer listesi üret.

        ``vocab`` modelin sözlüğüdür (bilinmiyorsa None). Dönüş:
        (gramer kelimeleri, modelin sözlüğünde olmayan kayıtlar).
        """
        words: set[str] = set()
        missing: list[str] = []
        for w in sorted(self.exact):
            if vocab is None or w in vocab:
                words.add(w)
            else:
                missing.append(w)
        for p in self.prefixes:
            if vocab is None:
                words.add(p)
                continue
            found = {v for v in vocab if v.startswith(p)}
            if found:
                words |= found
            else:
                missing.append(p + "*")
        return sorted(words), missing


def load_model_vocab(model_path: str) -> set[str] | None:
    """Modelin sözlüğünü (graph/words.txt) oku; yoksa None."""
    for rel in ("graph/words.txt", "words.txt"):
        path = os.path.join(model_path, rel)
        if os.path.exists(path):
            vocab = set()
            with open(path, encoding="utf-8") as f:
                for line in f:
                    parts = line.split()
                    if parts and not parts[0].startswith(("<", "#")):
                        vocab.add(parts[0])
            return vocab
    return None
