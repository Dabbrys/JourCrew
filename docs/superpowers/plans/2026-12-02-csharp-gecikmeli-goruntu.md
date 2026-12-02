# Yayın Sansürü 2.0 (C#) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Python sürümünü, OBS'siz senkron gecikmeli görüntü veren tek dosyalık bir C# Windows uygulamasıyla değiştirmek.

**Architecture:** Platformdan bağımsız `YayinSansuru.Core` kütüphanesi tüm hesap mantığını taşır ve Linux'ta xUnit ile test edilir. `YayinSansuru` WinForms uygulaması bunu NAudio (WASAPI), Vosk, Windows.Graphics.Capture ve Direct3D 11 (Vortice) ile Windows'a bağlar. Görüntü kareleri GPU dokularından oluşan bir halkada bekletilir ve "Yayın Görüntüsü" penceresine çizilir.

**Tech Stack:** .NET 8, C# 12, WinForms, NAudio.Wasapi 2.2.1, Vosk 0.3.38, Vortice.Direct3D11 3.6.2, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-02-csharp-gecikmeli-goruntu-design.md`

## Global Constraints

- Hedef: `net8.0` (Core, Tests), `net8.0-windows10.0.19041.0` (uygulama). `EnableWindowsTargeting=true` (Linux'ta derlenebilsin).
- Bağımlılık yalnızca: NAudio.Wasapi, Vosk, Vortice.Direct3D11 (+ Vortice.DXGI, bağımlılık olarak gelir), test için xUnit. Başka paket yok.
- Kullanıcıya görünen bütün metinler Türkçe.
- `config.json` anahtarları Python sürümüyle aynı snake_case adlar; eski dosyalar okunabilmeli, bilinmeyen anahtarlar yok sayılıp uyarılmalı.
- `yasakli_kelimeler.txt` biçimi aynı (`kelime`, `kelime*`, `#` yorum, UTF-8 BOM'lu/BOM'suz).
- Varsayılanlar: `delay_ms` 1500, `fps` 30 (aralık 15–60), `video_resolution` "1080p", `panic_hotkey` "F9", `output_device` "CABLE Input", model `vosk-model-small-tr-0.3`.
- Sürücü, yönetici izni, OBS gerektiren hiçbir şey yok.
- Exe: self-contained, single-file, win-x64.
- Bu container'da derlemek için: `export PATH=/root/.dotnet:$PATH DOTNET_ROOT=/root/.dotnet`.

## Review Focus

1. **Kelime listesi CRLF, BOM, boşluklu satırlar ve Türkçe büyük harf (İ/I) içerir** → Python'la aynı eşleşme. Test: Task 1 `WordList_HandlesCrlfBomAndTurkishCase`.
2. **Eski `config.json` (Python sürümü, `game_audio: true`, bilinmeyen anahtar) veya bozuk JSON** → eski ayarlar korunur; bozuk dosyada varsayılanlar + uyarı, program çökmez. Test: Task 4 `Config_LoadsLegacyPythonFile`, `Config_CorruptFileFallsBackToDefaults`.
3. **FPS 15–60 dışı veya gecikme değiştiğinde halka kapasitesi** → değer aralığa sıkıştırılır; gösterilen kare hiçbir zaman yazılmakta olan dokuyla aynı olmaz. Test: Task 5 `Schedule_NeverShowsSlotBeingWritten`, `Config_ClampsFps`.
4. **Ses dosyası modu için bozuk/boş/desteklenmeyen WAV** → uyarı + bip'e dönüş. Test: Task 3 `Wav_RejectsUnsupported`, Task 6 `AudioEngine` içinde `MakeCensor` testi (Core'da `CensorFactory`).
5. **Yakalanan pencere kapanır / boyutu değişir** → "Yayın Görüntüsü" siyah kalır, program çökmez, kayıtta uyarı. Task 7'nin elle doğrulama listesinde.

---

## File Structure

```
YayinSansuru.sln
src/YayinSansuru.Core/            (net8.0)
  WordList.cs        normalize + eşleştirme + gramer listesi + model sözlüğü okuma
  DelayFifo.cs       ses gecikme tamponu (çok kanallı, float, kayma düzeltme)
  Censor.cs          sansür aralıkları, bip/sessizlik/ses dosyası, CensorFactory
  Decimator.cs       FIR süzgeçli örnekleme düşürme
  WavReader.cs       WAV -> mono float, yeniden örnekleme
  AppConfig.cs       config.json okuma/yazma, aralık sıkıştırma
  HotkeyParser.cs    "Ctrl+Shift+M" / "F9" -> (mods, vk)
  FrameSchedule.cs   kare halkası zamanlama mantığı + VRAM tahmini
src/YayinSansuru/                 (net8.0-windows10.0.19041.0, WinForms)
  Program.cs         giriş; --tray argümanı
  Audio/AudioEngine.cs   mikrofon/oyun yakalama, gecikme, sansür, CABLE çıkışı
  Audio/Spotter.cs       Vosk kelime yakalama iş parçacığı
  Audio/Devices.cs       WASAPI cihaz listeleme ve bulma
  Video/CaptureSource.cs Windows.Graphics.Capture (pencere/monitör)
  Video/D3D.cs           D3D11 cihazı, WinRT IDirect3DDevice köprüsü
  Video/DelayedVideo.cs  GPU halkası + çizim döngüsü + Yayın Görüntüsü penceresi
  UI/MainForm.cs         sekmeler, üst çubuk, tepsi
  UI/GlobalHotkey.cs     RegisterHotKey
  UI/AutoStart.cs        HKCU\...\Run
  ModelDownloader.cs     Vosk modelini indir/aç
tests/YayinSansuru.Tests/         (net8.0, xUnit)
.github/workflows/build-exe.yml   (değişir)
README.md                          (yeniden yazılır)
```

Silinecek: `main.py`, `YayinSansuru.py`, `model_indir.py`, `sansur/`, `tests/*.py`, `*.bat`, `requirements.txt`.

---

### Task 1: Çözüm iskeleti + WordList

**Files:**
- Create: `YayinSansuru.sln`, `src/YayinSansuru.Core/YayinSansuru.Core.csproj`, `src/YayinSansuru.Core/WordList.cs`, `src/YayinSansuru/YayinSansuru.csproj`, `src/YayinSansuru/Program.cs` (boş form gösterir), `tests/YayinSansuru.Tests/YayinSansuru.Tests.csproj`, `tests/YayinSansuru.Tests/WordListTests.cs`, `Directory.Build.props` (Nullable, LangVersion, TreatWarningsAsErrors=false)
- Modify: `.gitignore` (`bin/`, `obj/`, `*.user`)

**Interfaces:**
- Produces: `static string WordList.Normalize(string)`; `WordList(IEnumerable<string> lines)`; `static WordList FromFile(string path)`; `int Count`; `bool Matches(string word)`; `(List<string> Words, List<string> Missing) Grammar(ISet<string>? vocab)`; `static HashSet<string>? LoadModelVocab(string modelPath)`.

- [ ] **Step 1:** `tests/.../WordListTests.cs` — Python `tests/test_words.py`'ın dört testinin birebir karşılığı (`Normalize("IŞIK")=="ışık"`, `Normalize("İstanbul!")=="istanbul"`, tam/kök eşleşme, gramer genişletme `["armut","armutlar","elma"]` + missing `["yok"]`, vocab null) ve ek olarak:
  ```csharp
  [Fact] public void WordList_HandlesCrlfBomAndTurkishCase() {
      var path = Path.GetTempFileName();
      File.WriteAllText(path, "﻿# yorum\r\n  ELMA  \r\nIŞIK*\r\n\r\n", new UTF8Encoding(false));
      var w = WordList.FromFile(path);
      Assert.Equal(2, w.Count);
      Assert.True(w.Matches("elma")); Assert.True(w.Matches("ışıklar")); Assert.False(w.Matches("isik"));
  }
  ```
- [ ] **Step 2:** `dotnet test` → derleme hatası (WordList yok).
- [ ] **Step 3:** WordList'i yaz. Normalize: `I`→`ı`, `İ`→`i` dönüşümünden sonra `ToLowerInvariant`, sonra `[^\p{L}\p{Nd}_]` sil. `Grammar` sonuç listeleri ordinal sıralı. `LoadModelVocab` `graph/words.txt`, sonra `words.txt` dener; `<` veya `#` ile başlayanları atlar.
- [ ] **Step 4:** `dotnet test` → 5 test geçer. `dotnet build src/YayinSansuru` başarılı.
- [ ] **Step 5:** Commit `C# iskeleti ve WordList`.

### Task 2: DelayFifo + Censor

**Files:**
- Create: `src/YayinSansuru.Core/DelayFifo.cs`, `src/YayinSansuru.Core/Censor.cs`, `tests/YayinSansuru.Tests/BufferTests.cs`

**Interfaces:**
- Produces:
  - `DelayFifo(int channels, int target, int tolerance)`; `void Push(ReadOnlySpan<float> interleaved)`; `int Pop(Span<float> dest, out long start)` (dest uzunluğu = frames×channels; dönüş = gerçek kare sayısı, kalan sıfırlanır); `long HeadIndex`; `int Size` (kare); `long Dropped`; `int Underruns`.
  - `enum CensorMode { Beep, Silence, Sound }`; `Censor(int rate, double padMs = 80, double beepHz = 1000, float gain = 0.25f, double fadeMs = 5, CensorMode mode = CensorMode.Beep, float[]? sound = null)`; `(long A, long B) AddSamples(long a, long b)`; `(long A, long B) AddSeconds(double s, double e)`; `int Apply(Span<float> mono, long start, int real)`.

- [ ] **Step 1:** `BufferTests.cs`: Python `tests/test_buffers.py`'ın beş testinin karşılığı (aynı sabitler: RATE 1000, BLOCK 10; ilk sıfır olmayan çıkış `target - BLOCK`'ta; bip bölgesi `|x-0.1|max > 0.2`, öncesi/sonrası 0.1). Ek:
  - `Censor_SilenceModeZeroesInterval` (aralık içi tam 0, fade dışı).
  - `Censor_SoundModeLoopsSample` (sound = [0.5f, -0.5f], aralık içinde değerler ±0.5×gain).
  - `Censor_SoundModeWithoutDataThrows` (`ArgumentException`).
- [ ] **Step 2:** `dotnet test` → derleme hatası.
- [ ] **Step 3:** Python `sansur/buffers.py` davranışını birebir taşı (yeniden dolma durumu, `target+tolerance` aşımında fazlalığı atma, fade rampası `min(idx-a, b-idx)/fade`). Kilit: `lock`. Bellek: parça kuyruğu yerine `float[]` dairesel tampon (kapasite `target + tolerance + 1 sn`, taşarsa büyüt).
- [ ] **Step 4:** `dotnet test` → hepsi geçer.
- [ ] **Step 5:** Commit `Ses gecikme tamponu ve sansür`.

### Task 3: Decimator + WavReader

**Files:**
- Create: `src/YayinSansuru.Core/Decimator.cs`, `src/YayinSansuru.Core/WavReader.cs`, `tests/YayinSansuru.Tests/DspTests.cs`

**Interfaces:**
- Produces: `Decimator(int factor, int? taps = null)`; `float[] Process(ReadOnlySpan<float> x)`. `static float[] WavReader.Load(string path, int rate)` (`InvalidDataException` desteklenmeyen/boş dosyada).

- [ ] **Step 1:** `DspTests.cs`:
  - `Decimator_PassesSpeechBand`: 48 kHz'de 1 kHz sinüs (1 sn), factor 3; ilk 200 çıkış atıldıktan sonra RMS 0.707±0.02.
  - `Decimator_RejectsAboveNyquist`: 10 kHz sinüs → RMS < 0.01.
  - `Decimator_BlockSizeIndependent`: aynı sinyal tek parça ve 37'lik parçalarla → çıkışlar 1e-5 içinde eşit.
  - `Wav_Reads16BitStereoAndResamples`: 8 kHz, 16 bit, stereo, 0.5 sn sabit 0.5 → `Load(path, 16000)` uzunluk 8000, değerler 0.5±0.01.
  - `Wav_Reads24Bit`; `Wav_RejectsUnsupported` (boş veri ve "RIFF" olmayan dosya → `InvalidDataException`).
- [ ] **Step 2:** `dotnet test` → derleme hatası.
- [ ] **Step 3:** Decimator: Python `sansur/dsp.py` ile aynı (taps `32*factor+1`, kesim `0.45/factor`, Blackman pencereli sinc, toplam 1'e normalize, geçmiş + faz takibi). WavReader: RIFF/`fmt `/`data` parçalarını kendin oku (8/16/24/32 bit PCM, format kodu 1 veya 0xFFFE), kanalları ortala, doğrusal ara değerlemeyle yeniden örnekle.
- [ ] **Step 4:** `dotnet test` → geçer.
- [ ] **Step 5:** Commit `Süzgeçli örnekleme düşürme ve WAV okuma`.

### Task 4: AppConfig + HotkeyParser + CensorFactory

**Files:**
- Create: `src/YayinSansuru.Core/AppConfig.cs`, `src/YayinSansuru.Core/HotkeyParser.cs`, `tests/YayinSansuru.Tests/ConfigTests.cs`, `tests/YayinSansuru.Tests/HotkeyTests.cs`
- Modify: `src/YayinSansuru.Core/Censor.cs` (factory ekle)

**Interfaces:**
- Produces:
  - `class AppConfig` — özellikler (JSON adı = snake_case, `JsonPropertyName` ile): Python `sansur/config.py`'daki bütün alanlar (`game_audio` varsayılanı **true**) + `fps` (30), `video_resolution` ("1080p"; "source"|"1080p"|"720p"), `capture_target` ("" = seçilmedi; "window:<başlık parçası>" veya "monitor:<index>"), `video_offset_ms` (0; −300..300), `show_cursor` (true), `video_window_x`, `video_window_y` (int?, pencere konumu).
  - `static (AppConfig Config, List<string> Warnings) AppConfig.Load(string path)` — dosya yoksa varsayılanları yazar; bozuk JSON'da varsayılan + uyarı (dosyanın üstüne yazmaz); bilinmeyen anahtarlar uyarı.
  - `void Save(string path)`; `void Clamp()` (fps 15–60, delay_ms 300–5000, video_offset_ms −300..300, sesler 0–2, beep_volume 0–1).
  - `static (uint Mods, uint Vk) HotkeyParser.Parse(string text)` — Python `sansur/hotkey.py` ile aynı tablo; `FormatException`.
  - `static Censor CensorFactory.Create(AppConfig cfg, Action<string> log)` — `censor_mode` "beep"|"silence"|"sound"; ses dosyası okunamazsa log + Beep.
- [ ] **Step 1:** Testler: `Config_RoundTrip`, `Config_LoadsLegacyPythonFile` (Python'un ürettiği JSON + `"eski": 1` → değerler okunur, uyarı "eski" içerir), `Config_CorruptFileFallsBackToDefaults`, `Config_ClampsFps` (fps 120 → 60, 5 → 15), `Hotkey_ParsesF9AndCombos` (`F9`→(0,0x78), `ctrl+shift+m`→(6,0x4D)), `Hotkey_RejectsUnknown`, `CensorFactory_FallsBackToBeepOnBadWav`.
- [ ] **Step 2:** `dotnet test` → derleme hatası.
- [ ] **Step 3:** Uygula (`System.Text.Json`, `WriteIndented`, `UnsafeRelaxedJsonEscaping` ki Türkçe karakterler kaçmasın).
- [ ] **Step 4:** `dotnet test` → geçer.
- [ ] **Step 5:** Commit `Ayarlar, kısayol ayrıştırma ve sansür fabrikası`.

### Task 5: FrameSchedule

**Files:**
- Create: `src/YayinSansuru.Core/FrameSchedule.cs`, `tests/YayinSansuru.Tests/FrameScheduleTests.cs`

**Interfaces:**
- Produces:
  - `static int FrameSchedule.Capacity(int fps, int delayMs, int maxOffsetMs = 300)` = `ceil((delayMs + maxOffsetMs) * fps / 1000.0) + 4`.
  - `static long FrameSchedule.VramBytes(int width, int height, int fps, int delayMs)` = `width*height*4*Capacity(...)`.
  - `FrameSchedule(int capacity, int fps)`; `int? BeginWrite(long nowTicks)` (fps aralığından erken gelen kareyi reddeder → null; yoksa en eski yuvayı döndürür, o an gösterilen yuvayı asla döndürmez); `void EndWrite(int slot, long captureTicks)`; `int? SlotToShow(long nowTicks, long delayTicks)` (zamanı `<= now - delay` olan en yeni yazılmış yuva; yoksa null); `void Reset()`. Zaman birimi `Stopwatch` tick'i (`Stopwatch.Frequency` ile ölçeklenir, testlerde sabit Frequency yerine kurucuya `long ticksPerSecond` parametresi ver: `FrameSchedule(int capacity, int fps, long ticksPerSecond)`).
- [ ] **Step 1:** Testler (ticksPerSecond = 1000):
  - `Schedule_ShowsFrameFromDelayAgo`: 30 fps, kareler t=0,33,66,…; now=2000, delay=1500 → gösterilen yuvanın zamanı 495 (≤500 olan en yeni).
  - `Schedule_NullBeforeBufferFills`: now=1000, delay=1500 → null.
  - `Schedule_DropsFramesFasterThanFps`: 30 fps hedef, 144 Hz gelen kareler → 1 saniyede kabul edilen 29–31.
  - `Schedule_NeverShowsSlotBeingWritten`: rastgele (sabit seed) 10 000 adım yazma/gösterme; `BeginWrite` sonucu hiçbir zaman son `SlotToShow` sonucu değil.
  - `Capacity_And_Vram`: `Capacity(30,1500)`=58, `VramBytes(1920,1080,30,1500)`=1920·1080·4·58.
- [ ] **Step 2:** `dotnet test` → derleme hatası.
- [ ] **Step 3:** Uygula (`lock`, yuva zamanları dizisi, `-1` = boş).
- [ ] **Step 4:** `dotnet test` → geçer.
- [ ] **Step 5:** Commit `Görüntü gecikmesi zamanlaması`.

### Task 6: Ses motoru + Vosk (Windows)

**Files:**
- Create: `src/YayinSansuru/Audio/Devices.cs`, `src/YayinSansuru/Audio/Spotter.cs`, `src/YayinSansuru/Audio/AudioEngine.cs`, `src/YayinSansuru/ModelDownloader.cs`

**Interfaces:**
- Consumes: Task 1–4 türleri.
- Produces:
  - `static class Devices { List<string> Microphones(); List<string> Speakers(); MMDevice FindMic(string? name); MMDevice FindSpeaker(string? name); }` (boş/null = varsayılan, ad parçası büyük/küçük harf duyarsız; bulunamazsa `InvalidOperationException` Türkçe mesajla).
  - `sealed class Spotter : IDisposable { Spotter(string modelPath, WordList words, bool grammarMode, Action<string,double,double> onHit, Action<string> log); void Feed(byte[] pcm16); }` — Python `sansur/asr.py` davranışı (kısmi sonuçlar, `(word, (int)(start*5))` tekrar engeli, `[unk]` atla).
  - `sealed class AudioEngine : IDisposable { AudioEngine(AppConfig cfg, Action<string> log); void Start(); void Stop(); bool Running; bool Muted; bool ToggleMute(); void TestBeep(double seconds = 0.5); int Beeps; float MicLevel; event Action? Stopped; }` — Python `sansur/app.py` davranışı: 48 kHz, mikrofon mono, oyun loopback stereo, 20 ms blok, `Decimator(3)` → Vosk, geç kalınan kelimede "!! GEÇ KALINDI" uyarısı, çıkış VB-Cable değilse uyarı. Biçim dönüşümü: WASAPI paylaşımlı mod cihaz biçimindedir; `WasapiCapture`/`WasapiLoopbackCapture` gelen IEEE float veriyi gerekirse kanal ortalaması ve `Decimator` benzeri olmayan basit doğrusal yeniden örneklemeyle 48 kHz'e getir (cihazların çoğu zaten 48 kHz). Çıkış: `WasapiOut` + kendi `IWaveProvider`'ı (48 kHz stereo float), `Read` içinde FIFO'lardan çek.
  - `static class ModelDownloader { const string ModelName = "vosk-model-small-tr-0.3"; Task<string> DownloadAsync(string modelsDir, IProgress<double> p, CancellationToken ct); }` — URL `https://alphacephei.com/vosk/models/{ModelName}.zip`, `ZipFile.ExtractToDirectory`.
- [ ] **Step 1:** `dotnet build src/YayinSansuru` → başarılı (birim testi yok; Windows'a bağlı). Mantık Core'da test edildi.
- [ ] **Step 2:** Commit `Ses motoru ve Vosk kelime yakalama`.

### Task 7: Gecikmeli görüntü (Windows)

**Files:**
- Create: `src/YayinSansuru/Video/D3D.cs`, `src/YayinSansuru/Video/CaptureSource.cs`, `src/YayinSansuru/Video/DelayedVideo.cs`

**Interfaces:**
- Consumes: `FrameSchedule`, `AppConfig`.
- Produces:
  - `static class CaptureTargets { List<(string Title, IntPtr Hwnd)> Windows(); int MonitorCount(); }` (görünür, başlığı olan, araç penceresi olmayan pencereler; kendi pencerelerimiz hariç).
  - `sealed class DelayedVideo : IDisposable { DelayedVideo(AppConfig cfg, Action<string> log); void Start(); void Stop(); bool Running; double CapturedFps; }` — Start: D3D11 cihazı (BGRA desteği), `CaptureSource` (`IGraphicsCaptureItemInterop.CreateForWindow/CreateForMonitor`, `Direct3D11CaptureFramePool.CreateFreeThreaded`, `IsCursorCaptureEnabled = show_cursor`, Win11'de `IsBorderRequired = false` dene, hata olursa yut), `Capacity` kadar hedef çözünürlükte doku (1080p = 1920×1080'e sığdır, en-boy korunur; "source" = ilk kare boyutu), "Yayın Görüntüsü" penceresi (başlık tam olarak `Yayın Görüntüsü`, yeniden boyutlandırılabilir, konumu `video_window_x/y`'ye kaydedilir) + swapchain (flip-discard). Kare geldiğinde `BeginWrite` → kaynak dokudan hedef yuvaya `CopySubresourceRegion` (boyut aynıysa) veya küçültme için tam ekran üçgen + lineer örnekleyici shader. Çizim iş parçacığı fps aralığıyla `SlotToShow(now, delay_ms + video_offset_ms)` → yuvayı arka tampona çiz → `Present(1)`. Yuva yoksa siyah.
  - Hata durumları: yakalanan pencere kapanırsa (`GraphicsCaptureItem.Closed`) log "Yakalanan pencere kapandı", siyah göster, çökme yok. Boyut değişirse frame pool `Recreate`.
- [ ] **Step 1:** `dotnet build src/YayinSansuru` → başarılı.
- [ ] **Step 2:** Commit `Gecikmeli görüntü penceresi`.
- **Elle doğrulama (kullanıcı, Windows):** oyun penceresi seç → Yayın Görüntüsü 1,5 sn geriden gelir; fps 15/30/60 değişince akıcılık değişir; oyun kapatılınca siyah + uyarı; Live Studio Pencere yakalama arkada kalan Yayın Görüntüsü'nü yakalar mı.

### Task 8: Arayüz, tepsi, kısayol, otomatik başlatma

**Files:**
- Create: `src/YayinSansuru/UI/MainForm.cs`, `src/YayinSansuru/UI/GlobalHotkey.cs`, `src/YayinSansuru/UI/AutoStart.cs`
- Modify: `src/YayinSansuru/Program.cs`

**Interfaces:**
- Consumes: `AudioEngine`, `DelayedVideo`, `AppConfig`, `WordList`, `ModelDownloader`, `HotkeyParser`, `CaptureTargets`, `FrameSchedule.VramBytes`.
- Produces:
  - `GlobalHotkey : NativeWindow, IDisposable { GlobalHotkey(string text, Action onPress); }` (`RegisterHotKey` + `MOD_NOREPEAT`; alınamazsa `InvalidOperationException`).
  - `static class AutoStart { bool IsEnabled(); void Set(bool on); }` — `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, değer adı `YayinSansuru`, değer `"<exe yolu>" --tray`.
- Arayüz (Python `sansur/gui.py` yerleşimi temel):
  - Üst çubuk: `▶ Başlat`/`■ Durdur`, durum, `🔇 Sustur (F9)` (susturulunca kırmızı "SUSTURULDU"), `Test bip`, `Bip: N`, mikrofon seviye çubuğu.
  - **Ayarlar**: cihazlar (mikrofon, oyun sesi, çıkış), gecikme, mikrofon/oyun seviyeleri, oyun sesi aç/kapa.
  - **Görüntü** (yeni): kaynak (pencere listesi + "Ekranın tamamı N" + Yenile), **FPS (15–60, NumericUpDown, kullanıcı isteği)**, çözünürlük (Kaynak/1080p/720p), görüntü ince ayarı (−300..300 ms), imleç; altında "Tahmini ekran kartı belleği: ~X MB" (`VramBytes`, FPS/çözünürlük/gecikme değişince güncellenir); monitör seçiliyse uyarı "Yayın Görüntüsü penceresini başka bir monitöre koyun".
  - **Sansür**: mod (Bip / Sessizlik / Ses dosyası + Gözat… WAV), bip tonu, seviye, pay, "Yalnızca listedeki kelimeleri ara".
  - **Yasaklı Kelimeler**: Python'daki gibi (Kaydet, Model sözlüğünde kontrol et).
  - **Kayıt**: `[BİP]` kırmızı, `UYARI`/`HATA` turuncu.
  - **Genel**: panik tuşu (metin kutusu, Kaydet'te `HotkeyParser` ile doğrulanır), "Windows açılınca çalıştır" (`AutoStart`), "Açılınca sansürü otomatik başlat", "Kapatınca sistem tepsisinde çalış", model durumu + "Modeli indir (~35 MB)", VB-Cable yoksa uyarı + "VB-Cable indir" bağlantısı (`https://vb-audio.com/Cable/`).
  - Başlat: ayarları kaydet → `AudioEngine.Start()` + `DelayedVideo.Start()`; biri hata verirse ikisi de durur. Kaynak seçilmemişse uyarı ve başlatma yok.
  - Tepsi: `NotifyIcon` (menü: Göster, Sustur/Aç, Başlat/Durdur, Çıkış). `--tray` ile gizli açılır.
- [ ] **Step 1:** `dotnet build src/YayinSansuru` → başarılı.
- [ ] **Step 2:** Commit `Arayüz, tepsi, panik tuşu ve otomatik başlatma`.

### Task 9: CI, README, Python'un kaldırılması

**Files:**
- Modify: `.github/workflows/build-exe.yml`, `README.md`, `.gitignore`
- Delete: Python dosyaları (File Structure'daki liste)

- [ ] **Step 1:** Workflow: tetikleyiciler aynı + `ccr-*` dallarına push; adımlar `actions/setup-dotnet@v4` (8.0.x) → `dotnet test -c Release` → `dotnet publish src/YayinSansuru -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist` → mevcut "Exe başlıyor mu?" adımı (15 sn) → artifact `YayinSansuru` → `v*` etiketinde release.
- [ ] **Step 2:** README: kurulum = exe + VB-Cable; Live Studio ayarı (Pencere yakalama → `Yayın Görüntüsü`, mikrofon = CABLE Output, oyun/masaüstü sesi ve başka oyun yakalama kaynakları kapalı); oyunu kenarlıksız pencerede çalıştırma önerisi; FPS/VRAM açıklaması; panik tuşu; sorun giderme (GEÇ KALINDI, ses/görüntü kayması → görüntü ince ayarı, siyah pencere, Live Studio arkadaki pencereyi yakalamıyorsa pencereyi ikinci monitöre/öne alma). Geliştirme bölümü: `dotnet test`, `dotnet publish` komutu.
- [ ] **Step 3:** Python dosyalarını sil; `dotnet test` geçer, `dotnet build` başarılı.
- [ ] **Step 4:** Commit + push; Actions çalışmasını bekle, yeşil olmalı (`gh api repos/Dabbrys/Claude/actions/runs?branch=<dal>`).
- [ ] **Step 5:** Ortam kurulum betiğine .NET SDK kurulumunu ekle (kullanıcı onayıyla).
