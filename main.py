"""TikTok LIVE için gecikmeli küfür sansürü.

Kullanım:
    python main.py              # çalıştır
    python main.py --cihazlar   # ses cihazlarını listele
    python main.py --kontrol    # yasaklı kelimeleri modelin sözlüğüyle karşılaştır
"""
from __future__ import annotations

import argparse
import os
import sys

HERE = os.path.dirname(os.path.abspath(sys.argv[0]))


def main() -> None:
    p = argparse.ArgumentParser(description="TikTok LIVE için gecikmeli küfür sansürü")
    p.add_argument("--config", default=os.path.join(HERE, "config.json"))
    p.add_argument("--cihazlar", action="store_true", help="ses cihazlarını listele")
    p.add_argument("--kontrol", action="store_true",
                   help="yasaklı kelimelerin model sözlüğünde olup olmadığını göster")
    args = p.parse_args()

    os.chdir(HERE)
    if args.cihazlar:
        from sansur.app import list_devices
        list_devices()
        return

    from sansur.config import load_config
    cfg = load_config(args.config)

    if args.kontrol:
        from sansur.words import WordList, load_model_vocab
        words = WordList.from_file(cfg.words_file)
        vocab = load_model_vocab(cfg.model_path)
        if vocab is None:
            print("Model sözlüğü (graph/words.txt) bulunamadı; kontrol yapılamıyor.")
            return
        gwords, missing = words.grammar(vocab)
        print(f"Aranacak kelime biçimi sayısı: {len(gwords)}")
        print("Sözlükte OLMAYANLAR:", ", ".join(missing) if missing else "yok")
        return

    if not os.path.isdir(cfg.model_path):
        sys.exit(f"Model bulunamadı: {cfg.model_path}\nÖnce 'python model_indir.py' çalıştırın.")

    from sansur.app import App
    App(cfg).run()


if __name__ == "__main__":
    main()
