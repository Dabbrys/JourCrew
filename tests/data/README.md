# Test verisi

`tr-ornek.wav`: espeak-ng ile üretilmiş Türkçe örnek (16 kHz mono). "merhaba arkadaşlar bugün güzel bir oyun oynuyoruz", 0,6 sn sessizlik, "siktir" (4,51–5,10 sn), 0,6 sn sessizlik, "bu oyun çok zor ama devam ediyoruz".

GitHub Actions'ta `JourCensored.exe --whisper-selftest <model> tests/data/tr-ornek.wav` ile Whisper'ın Windows'ta yüklendiğini doğrulamak için kullanılır. Robot sesi olduğu için isabet gerçek sesten düşüktür.
