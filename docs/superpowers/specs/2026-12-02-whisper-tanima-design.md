# Whisper ile konuşma tanıma

## Neden

Vosk Türkçe modelinin (vosk-model-small-tr-0.3, haber metinleriyle eğitilmiş) sözlüğünde en yaygın küfürler yok: orospu, piç, amına, sikerim, yarrak, ibne, pezevenk, kaltak, puşt, oç. Sözlükte olmayan kelime tanınamaz ve modele kelime eklenemez (lexicon/phones modelle gelmiyor). Kullanıcı "küfürlerin hepsini yakalamıyor" dedi ve Whisper'ı (A seçeneği) seçti.

## Hedefler

- Açık sözlüklü tanıma: Türkçe küfürler (yukarıdakiler dahil) yakalanabilsin.
- İnternetsiz, bilgisayarda çalışsın.
- Ekran kartında: **NVIDIA ve AMD** (kullanıcıda RTX 3060; AMD desteği açıkça istendi). Ekran kartı yoksa işlemcide.
- Oyunla birlikte çalışırken FPS'e etkisi kabul edilebilir olsun.

## Hedef dışı

- Bulut tanıma.
- Vosk'un kaldırılması (zayıf bilgisayarlar için seçenek olarak kalır).

## Başarısızlık sayılır

- Masum konuşmaya sık sık bip (uydurma küfür).
- Kelimeler gecikme dolmadan yakalanamıyorsa (sansürsüz yayına çıkar).
- Oyun takılırsa.

## Yaklaşımlar (motor seçimi)

| | Artı | Eksi |
|---|---|---|
| **Whisper, Vulkan (seçildi)** | Tek motor NVIDIA + AMD + Intel; sürücüyle gelir, ek kurulum yok | Paket ~60 MB |
| Whisper, CUDA | NVIDIA'da biraz daha hızlı | AMD'de çalışmaz; CUDA kütüphaneleri büyük |
| Vosk'ta kalmak | Hafif | Küfürlerin çoğunu bilmiyor |
| Bulut | İsabetli | İnternet, ücret, ses dışarı gider |

## Deney sonuçları (bu sunucu, 4 çekirdek işlemci, espeak robot sesi)

- small modeli: "siktir", "amk", "koyayım", "piç", "yarak" kayan pencerelerde yakalandı. Gerçek insan sesinde isabet daha yüksek beklenir.
- **Küfür listesini Whisper'a ipucu (prompt) olarak vermek söylenmemiş küfürleri uydurdu** ("ibne", "göt"), hem de pencerenin sonunda. İpucu kullanılmayacak.
- 3 sn pencere, işlemci: base ~0,5 sn, small ~1,4 sn (`audio_ctx=256` ile; olmadan 4 kat yavaş). Ekran kartında çok daha hızlı beklenir.
- Whisper sessizlikte "(Müzik - Jenerik)", "İzlediğin için" gibi uydurmalar yapar; küfür değilse zararsız.

## Tasarım

### Kayan pencere

- Mikrofon sesi 16 kHz'de bir halka tamponda tutulur.
- Her **adımda** (ekran kartında 0,4 sn, işlemcide 1,0 sn) son **3 sn** Whisper'a verilir (`language=tr`, token zaman damgaları, `no_context`, `single_segment`, `audio_ctx=256`).
- İşleme adımdan uzun sürerse bekleyen eski pencereler atlanır, her zaman en yeni pencere işlenir (kuyruk birikmez).
- Sessiz pencereler (enerji eşiğinin altında) işlenmez: GPU boşa çalışmaz, uydurma azalır.
- Token'lar kelimelere birleştirilir (boşlukla başlayan token yeni kelime). Pencerenin kenarına 0,1 sn'den yakın kesik kelimeler atılır; bir sonraki pencerede tamamı görülür.
- Eşleşen kelime için mutlak aralık = pencere başlangıcı + token zamanları; **pay 150 ms** (Whisper zamanları Vosk'tan kabadır). Üst üste binen pencerelerden gelen aynı kelime tek bip sayılır.

### Donanım ve model

- Çalışma zamanı sırası: **Vulkan → işlemci**. Kayda hangisinin yüklendiği yazılır.
- Modeller (Hugging Face ggerganov/whisper.cpp, kullanıcı seçer, program indirir):
  - Hızlı: `ggml-base-q5_1.bin` (60 MB). İşlemci için varsayılan.
  - **Dengeli: `ggml-small-q5_1.bin` (190 MB). Ekran kartı için varsayılan, önerilen.**
  - En isabetli: `ggml-large-v3-turbo-q5_0.bin` (~550 MB). Güçlü ekran kartı.
- Ölçülen işlem süresi kayıtta gösterilir. Gecikme yetmiyorsa uyarı verilir; mevcut "GEÇ KALINDI" ve gerileme uyarıları geçerli.
- Whisper için önerilen gecikme **2000 ms** (işlemcide 3000 ms). Gecikme ayarını program otomatik değiştirmez; uyarır.

### Seçenekler (Sansür sekmesi)

- Tanıma motoru: **Whisper (önerilen)** / Vosk (hafif, küfürlerin çoğunu bilmez).
- Whisper modeli: Hızlı / Dengeli / En isabetli + "Modeli indir".
- "Ekran kartını kullan" (açık; kapatılırsa işlemci).

### Hazır küfür listesi

Yasaklı Kelimeler sekmesine **"Hazır Türkçe küfür listesini ekle"** düğmesi. Mevcut listeye eklenir (tekrarlar atlanır). Masum kelimelerle çakışan kökler (ör. `göt*` → götür, `sik*` → sikke, `am*` → ama) kök olarak değil tek tek biçimleriyle yazılır.

### Kod yapısı

- Core (test edilir):
  - `SlidingWindow`: 16 kHz halka; `TakeWindow()` → (örnekler, başlangıç indeksi); enerji kapısı.
  - `TokenWords`: token'ları (metin, başlangıç, bitiş) kelimelere birleştirme, kenar kesiklerini atma.
  - `HitDeduper`: aynı kelimenin üst üste binen bildirimlerini birleştirme.
  - `DefaultProfanity`: hazır liste ve birleştirme.
  - `AppConfig`: `asr_engine` ("whisper"|"vosk"), `whisper_model` ("base"|"small"|"large-v3-turbo"), `whisper_gpu` (true).
- Uygulama:
  - `ISpotter` (Feed, Failed, BacklogSeconds, Dispose); `Spotter` → `VoskSpotter`; yeni `WhisperSpotter`.
  - `WhisperModels` indirici (ilerlemeli).
  - `--whisper-selftest <model> <wav>` komut satırı: CI'da Windows'ta çalışma zamanının yüklendiğini ve ses dosyasının yazıya döküldüğünü doğrular.
- Dağıtım: Whisper'ın yerel dosyaları (`runtimes/`) tek exe'ye girmez; dağıtım **zip** (exe + runtimes klasörü) olur.

## Kullanıcının kararları

- Whisper (A).
- NVIDIA (RTX 3060) ve AMD desteği.

## Benim kararlarım (düzeltilebilir)

- Vulkan (CUDA değil), small varsayılan, ipucu (prompt) yok, adım 0,4/1,0 sn, pencere 3 sn, pay 150 ms, Vosk seçenek olarak kalır, hazır liste düğmesi, zip dağıtım.

## Riskler

1. Gerçek insan sesindeki isabet burada ölçülemedi; kullanıcı dener.
2. Vulkan'ın kullanıcının ekran kartında yüklenip yüklenmediği yalnızca kullanıcıda görülür (kayıtta yazar). CI'da ekran kartı yok; orada işlemciye düşüşü doğrular.
3. Oyun ekran kartını doyurursa tanıma yavaşlar; uyarılar bunu gösterir.
