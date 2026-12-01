"""Vosk Türkçe konuşma tanıma modelini indirir (~35 MB)."""
import os

from sansur.model import URL, base_dir, download_model

if __name__ == "__main__":
    print("İndiriliyor:", URL)
    path = download_model(os.path.join(base_dir(), "models"),
                          lambda p: print(f"\r%{p * 100:.0f}", end=""))
    print("\nHazır:", path)
