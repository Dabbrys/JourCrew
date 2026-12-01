"""Vosk Türkçe konuşma tanıma modelini indirir (~35 MB)."""
import os
import urllib.request
import zipfile

URL = "https://alphacephei.com/vosk/models/vosk-model-small-tr-0.3.zip"
DEST = os.path.join(os.path.dirname(os.path.abspath(__file__)), "models")


def main() -> None:
    os.makedirs(DEST, exist_ok=True)
    target = os.path.join(DEST, "vosk-model-small-tr-0.3")
    if os.path.isdir(target):
        print("Model zaten var:", target)
        return
    zpath = target + ".zip"
    print("İndiriliyor:", URL)
    urllib.request.urlretrieve(URL, zpath)
    with zipfile.ZipFile(zpath) as z:
        z.extractall(DEST)
    os.remove(zpath)
    print("Hazır:", target)


if __name__ == "__main__":
    main()
