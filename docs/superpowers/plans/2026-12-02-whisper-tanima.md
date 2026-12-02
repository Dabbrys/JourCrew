# Whisper Tanıma Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Vosk'un yanına, Türkçe küfürleri tanıyabilen Whisper (Vulkan: NVIDIA + AMD, yoksa işlemci) motorunu eklemek ve varsayılan yapmak.

**Architecture:** Core'a test edilebilir kayan pencere, token→kelime birleştirme, bip tekilleştirme ve hazır küfür listesi eklenir. Uygulamada `ISpotter` arayüzü arkasında `VoskSpotter` ve `WhisperSpotter` durur; `AudioEngine` ayara göre birini kurar. Whisper.net 1.9.1 Vulkan + CPU çalışma zamanlarıyla gelir; dağıtım zip olur.

**Tech Stack:** .NET 8, Whisper.net 1.9.1 (+ Runtime, Runtime.Vulkan), mevcut NAudio/Vosk/Vortice.

**Spec:** `docs/superpowers/specs/2026-12-02-whisper-tanima-design.md`

## Global Constraints

- Whisper.net, Whisper.net.Runtime, Whisper.net.Runtime.Vulkan sürüm **1.9.1**. CUDA paketi yok.
- Çalışma zamanı sırası: `RuntimeLibrary.Vulkan`, `RuntimeLibrary.Cpu` (`whisper_gpu=false` ise yalnızca Cpu).
- İşleyici: `WithLanguage("tr")`, `WithTokenTimestamps()`, `WithNoContext()`, `WithSingleSegment()`, `WithAudioContextSize(256)`. **`WithPrompt` kullanılmaz.**
- Pencere 3 sn; adım GPU'da 0,4 sn, işlemcide 1,0 sn; kenar payı 0,1 sn; bip payı 150 ms.
- Modeller: `https://huggingface.co/ggerganov/whisper.cpp/resolve/main/<dosya>`; base = `ggml-base-q5_1.bin`, small = `ggml-small-q5_1.bin`, large-v3-turbo = `ggml-large-v3-turbo-q5_0.bin`; `models/whisper/` altına.
- Yeni ayarlar: `asr_engine` ("whisper"), `whisper_model` ("small"), `whisper_gpu` (true).
- Kullanıcıya görünen metinler Türkçe.

## Review Focus

1. **Sessizlik ve oyun sesi altında uydurma** → enerji kapısı sessiz pencereyi atlar; uydurma küfür değilse zararsız. Test: `SlidingWindow_SkipsSilentWindow`.
2. **Pencere kenarında kesik kelime** ("sik" + sonraki pencerede "siktir") → kenara 0,1 sn'den yakın kelime atılır. Test: `TokenWords_DropsWordsTouchingEdges`.
3. **Aynı küfrün 4–5 pencerede yakalanması** → tek bip sayılır, aralıklar birleşir. Test: `HitDeduper_MergesOverlappingSameWord`.
4. **İşlemci yetişmiyor** → en yeni pencere işlenir, kuyruk birikmez; gerileme uyarısı. Test: `SlidingWindow_TakeReturnsLatestOnly`.
5. **Hazır liste masum kelimeye bip** (götür, sikke, ama, ananas) → listede o köklere yıldız yok. Test: `DefaultProfanity_DoesNotMatchInnocentWords`.

---

### Task 1: SlidingWindow, TokenWords, HitDeduper (Core)

**Files:** Create `src/YayinSansuru.Core/Whisper/SlidingWindow.cs`, `TokenWords.cs`, `HitDeduper.cs`; Test `tests/YayinSansuru.Tests/WhisperCoreTests.cs`

**Interfaces (Produces):**
- `SlidingWindow(int rate, double windowSec, double silenceRms = 0.005)`; `void Push(ReadOnlySpan<float> x)`; `long TotalSamples`; `bool TryTake(long minNewSamples, out float[] window, out long startIndex)` — son pencereyi verir, son alınandan beri en az `minNewSamples` yeni örnek yoksa false; RMS < eşikse pencereyi tüketir ama false döner.
- `record struct TimedToken(string Text, double Start, double End)`; `record struct TimedWord(string Text, double Start, double End)`; `static List<TimedWord> TokenWords.Join(IEnumerable<TimedToken> tokens, double windowSec, double edge = 0.1)` — `[_` ile başlayan özel token'ları atar; boşlukla başlayan token yeni kelime; noktalama kelimeyi bitirir; başı `< edge` ya da sonu `> windowSec - edge` olanları atar.
- `HitDeduper(double mergeGapSec = 0.3)`; `bool IsNew(string normalizedWord, double absStart, double absEnd)`.

- [ ] Testler: `SlidingWindow_TakeReturnsLatestOnly`, `SlidingWindow_SkipsSilentWindow`, `SlidingWindow_NeedsNewSamples`, `TokenWords_JoinsSubwordsAndPunctuation` (" sik","tir"," git"→["siktir","git"]), `TokenWords_DropsWordsTouchingEdges`, `HitDeduper_MergesOverlappingSameWord`, `HitDeduper_DifferentWordsAreNew`.
- [ ] RED → uygula → GREEN → commit `Whisper için kayan pencere ve kelime birleştirme`.

### Task 2: Hazır liste + ayarlar (Core)

**Files:** Create `src/YayinSansuru.Core/DefaultProfanity.cs`; Modify `AppConfig.cs`; Test `tests/YayinSansuru.Tests/ProfanityTests.cs`

**Interfaces:** `static IReadOnlyList<string> DefaultProfanity.Entries`; `static string DefaultProfanity.MergeInto(string existingText, out int added)`; `AppConfig.AsrEngine`, `WhisperModel`, `WhisperGpu` (+ Clamp: bilinmeyen değerler varsayılana).
- [ ] Testler: `DefaultProfanity_MatchesCommonWords` (orospu, orospuçocuğu, piç, amına, amk, siktir, sikerim, yarrak, ibne, pezevenk, göt, götveren, şerefsiz, kaltak), `DefaultProfanity_DoesNotMatchInnocentWords` (götür, götürdü, sikke, siklet, ama, ameliyat, ananas, piçek? hayır — "pikap", "taşa", "yarar", "kahve", "malatya"), `DefaultProfanity_MergeSkipsExisting`, `Config_WhisperDefaultsAndClamp`.
- [ ] RED → uygula → GREEN → commit `Hazır Türkçe küfür listesi ve Whisper ayarları`.

### Task 3: WhisperSpotter + model indirici + selftest (uygulama)

**Files:** Create `src/YayinSansuru/Audio/ISpotter.cs`, `Audio/WhisperSpotter.cs`, `WhisperModels.cs`, `SelfTest.cs`; Modify `Audio/Spotter.cs` → sınıf adı `VoskSpotter : ISpotter`, `Audio/AudioEngine.cs` (ayara göre spotter), `Program.cs` (`--whisper-selftest`), csproj (paketler).
- `ISpotter : IDisposable { void Feed(float[] mono16k); event Action<string>? Failed; double BacklogSeconds { get; } string Description { get; } }` (Vosk içte PCM16'ya çevirir).
- `WhisperSpotter(string modelPath, WordList words, bool gpu, Action<string,double,double> onHit, Action<string> log)`: iş parçacığı; `SlidingWindow` + `TokenWords` + `HitDeduper`; token zamanı = `t.Start/100.0`; mutlak = pencere başlangıcı/16000 + zaman; ölçülen ortalama işlem süresini 10 sn'de bir değil, ilk 5 pencereden sonra bir kez ve gecikmenin %50'sini aşınca uyarı olarak yazar.
- `WhisperModels { static string FileName(string model); static string PathFor(string baseDir, string model); static Task DownloadAsync(string baseDir, string model, IProgress<double>, CancellationToken) }` (`.part` dosyasına indir, bitince yeniden adlandır).
- `SelfTest.RunWhisper(modelPath, wavPath)`: CPU+Vulkan sırasıyla yükler, dosyayı 3 sn pencerelerle yazıya döker, yüklenen çalışma zamanını ve metni konsola yazar; kütüphane yüklenemezse çıkış kodu 1.
- [ ] `dotnet build` başarılı; Linux'ta `SelfTest` mantığını küçük bir konsol denemesiyle (CPU) gerçek modelle çalıştır, "siktir" görülmeli. Commit `Whisper tanıma motoru`.

### Task 4: Arayüz

**Files:** Modify `UI/MainForm.cs`
- Sansür sekmesi: Motor (Whisper (önerilen) / Vosk (hafif)), Whisper modeli (Hızlı ~60 MB / Dengeli ~190 MB önerilen / En isabetli ~550 MB), "Ekran kartını kullan", "Whisper modelini indir" + ilerleme + durum.
- Yasaklı Kelimeler: "Hazır Türkçe küfür listesini ekle" (`DefaultProfanity.MergeInto`, eklenen sayısı).
- Başlat: seçili motorun modeli yoksa uyar (Whisper → Sansür sekmesi; Vosk → Genel).
- Vosk'a özgü "Model sözlüğünde kontrol et" Whisper seçiliyken "Whisper'ın sözlüğü sınırsız" bilgisini gösterir.
- [ ] `dotnet build` başarılı. Commit `Arayüz: tanıma motoru ve model seçimi, hazır liste`.

### Task 5: Dağıtım, CI, README

- CI: publish çıktısı (exe + runtimes) `YayinSansuru.zip`; artifact ve release zip. Yeni adım: `ggml-base-q5_1.bin` indir, `dist\YayinSansuru.exe --whisper-selftest <model> tests\data\tr-ornek.wav`, çıktıda "siktir" geçmeli.
- `tests/data/tr-ornek.wav`: espeak-ng ile üretilen 16 kHz mono örnek (deneydeki cümle).
- README: Whisper, ekran kartı, model seçimi, önerilen gecikme 2 sn, zip kurulum, hazır liste.
- [ ] CI yeşil. Commit `Zip dağıtım, Whisper self-test, README`.
