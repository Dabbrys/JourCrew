"""config.json ayarları."""
from __future__ import annotations

import json
import os
from dataclasses import asdict, dataclass, fields


@dataclass
class Config:
    # Gecikme: OBS'teki görüntü gecikmesiyle AYNI olmalı.
    delay_ms: int = 1500
    # Cihaz adlarının bir parçası yeterli. Boş = Windows varsayılanı.
    mic_device: str = ""
    game_device: str = ""          # oyun sesinin çaldığı kulaklık/hoparlör
    output_device: str = "CABLE Input"
    game_audio: bool = True        # oyun sesini de geciktirip karıştır
    mic_volume: float = 1.0
    game_volume: float = 0.8
    # Bip
    beep_hz: float = 1000
    beep_volume: float = 0.25
    pad_ms: float = 80             # kelimenin öncesine/sonrasına eklenen pay
    # Tanıma
    model_path: str = "models/vosk-model-small-tr-0.3"
    words_file: str = "yasakli_kelimeler.txt"
    grammar_mode: bool = True      # yalnızca listedeki kelimeleri ara (daha isabetli)
    # Teknik
    sample_rate: int = 48000
    block_ms: int = 20
    drift_tolerance_ms: int = 120


def load_config(path: str) -> Config:
    if not os.path.exists(path):
        cfg = Config()
        save_config(cfg, path)
        print(f"{path} oluşturuldu (varsayılan ayarlar).")
        return cfg
    with open(path, encoding="utf-8-sig") as f:
        data = json.load(f)
    known = {f.name for f in fields(Config)}
    unknown = set(data) - known
    if unknown:
        print("UYARI: config.json'da bilinmeyen ayarlar yok sayıldı:", ", ".join(sorted(unknown)))
    return Config(**{k: v for k, v in data.items() if k in known})


def save_config(cfg: Config, path: str) -> None:
    with open(path, "w", encoding="utf-8") as f:
        json.dump(asdict(cfg), f, ensure_ascii=False, indent=2)
