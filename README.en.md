# Jour Censored — Profanity Censor for TikTok LIVE (Windows)

[Türkçe](README.md) | **English**

While you stream with TikTok LIVE Studio, Jour Censored **beeps out banned words before they reach the stream**. Game video, game audio and your voice stay **in sync** on the stream. **No OBS needed.**

> The program's interface is in **Turkish**. This guide gives the Turkish label first and the English meaning in parentheses, e.g. **Başlat** (Start).

## How it works

To silence a word before it airs, the program has to hear and recognise it first. So audio **and video** go to the stream with a fixed delay (**2 s** recommended with Whisper):

```
Game window ─> capture ─> held 2 s on the GPU ─> "Yayın Görüntüsü" window ─> Live Studio: Window capture
Microphone ──┬─> Speech recognition (Whisper, offline) ─> "banned word!" ─┐
             └─> 2 s delay ───────────────────────────> BEEP ─────────────┤
Game audio ───> 2 s delay ────────────────────────────────────────────────┴─> CABLE Input ─> Live Studio: microphone = CABLE Output
```

- Video frames are held **on the graphics card**; they are never copied to the CPU, so the game's FPS is barely affected.
- Speech recognition uses **Whisper**: its vocabulary is not limited, so it recognises Turkish profanity. It runs **on the GPU** (NVIDIA, AMD, Intel via Vulkan; nothing extra to install), or on the CPU if there is no GPU. Your voice is never sent to the internet.

## Requirements (free)

1. **Windows 10 (2004 or later) or Windows 11**
2. **VB-Audio Virtual Cable**: https://vb-audio.com/Cable/ (restart the PC after installing)

Nothing else (no Python, .NET or OBS install). Keep your graphics driver up to date.

## Installation

1. Download `JourCensored.zip` from **Releases** (or **Actions → Windows exe** → latest successful run → **Artifacts → JourCensored**). Extract the **whole** zip into a folder you create, e.g. `C:\JourCensored`. The `runtimes` folder must stay next to the exe (Whisper uses it).
2. Run `JourCensored.exe`. If Windows warns about an "unknown publisher", click **More info → Run anyway**.
   On first start the **Kurulum sihirbazı** (Setup wizard) opens and walks you through the steps below (VB-Cable, audio, Whisper model, video, words, Live Studio). Reopen it later from **Ana Sayfa → Hazırlık → Kurulum sihirbazı** or the **Ayarlar** (Settings) page. The steps below are for manual setup.
3. **Sansür** (Censor) page (left menu):
   - **Tanıma motoru** (Recognition engine): Whisper.
   - **Whisper modeli** (Whisper model) — from small to large: slower, but more accurate:
     - En hızlı (Fastest, ~31 MB), Hızlı (Fast, ~57 MB): if you have no GPU.
     - Dengeli (Balanced, ~181 MB).
     - İyi (Good, ~514 MB), **Çok iyi (Very good, ~547 MB; recommended with a GPU)**, Çok iyi yüksek hassasiyet (Very good, high precision, ~834 MB).
     - En isabetli (Most accurate, ~1 GB; powerful GPU, slow).
     On a GPU, Whisper also uses full context, a 4 s window and beam search (more accurate).
   - **Ekran kartını kullan** (Use graphics card): on.
   - **Whisper modelini indir** (Download Whisper model) — once.
4. **Ses** (Audio) page (left menu):
   - **Mikrofon**: your microphone.
   - **Oyun sesi** (Game audio): the headphones/speakers you hear the game on.
   - **Çıkış** (Output): **CABLE Input**.
   - **Gecikme** (Delay): start with **2000 ms** with Whisper (3000 without a GPU). When started, the program measures its speed and shows the recommended minimum delay on the **Ana Sayfa** (Home) page's **Tanıma hızı** (Recognition speed) card; it warns if your delay is lower.
5. **Görüntü** (Video) page (left menu):
   - **Kaynak** (Source):
     - **Pencere: …** (Window) — the game window (works best in borderless windowed mode).
     - **Ekranın tamamı N — tam ekran oyunlar dahil** (Entire screen N — including fullscreen games) — the whole monitor; also captures fullscreen games. It does not inject code into the game (no ban risk in anti-cheat games). **Hide** the "Yayın Görüntüsü" window (see below) or put it on another monitor. (The old "Oyun yakalama" option crashed the app on some GPU drivers and was removed; existing selections switch to this automatically.)
     If it isn't listed, press **Yenile** (Refresh). The source can be changed while streaming; the new source reaches the stream after the delay.
   - **FPS**: 15–60. 30 is usually enough for streaming; 60 is smoother but needs twice the GPU memory. The estimated memory is shown below.
   - **Çözünürlük** (Resolution): 1080p (recommended), 720p or source size.
6. **Yasaklı Kelimeler** (Banned Words) page (left menu): press **Hazır Türkçe küfür listesini ekle** (Add the ready-made Turkish profanity list), then add your own words and press **Kaydet** (Save):
   ```
   word      <- only this word
   word*     <- everything starting with this root (words, wordy, ...)
   ```
   Turkish words take suffixes, so putting `*` after the root is recommended. Beware of roots that start innocent words: `göt*` also catches "götür" (carry), `am*` also catches "ama" (but); the ready-made list writes those forms out one by one for that reason. Or write the innocent word in the **İzin verilen** (Allowed) box on the right (e.g. `götür*`): words there are never beeped, even if the banned list matches them (`izinli_kelimeler.txt`). You can add words in any language.
7. **▶ Başlat** (Start). The **Yayın Görüntüsü** (Stream View) window opens. **Ana Sayfa** (Home) shows live status (mic, beep count, fps, recognition speed), the **Hazırlık** (Setup) checklist (click a missing item to open the page that fixes it) and **Son olaylar** (Recent events). Detected words appear as red `[BİP]` lines; full details are on the **Kayıt** (Log) page.

Settings are saved as `config.json` and words as `yasakli_kelimeler.txt` next to the exe. Models are downloaded into the `models` folder.

### Vosk (old, lightweight engine)

You can choose **Sansür → Tanıma motoru → Vosk** (download it under **Ayarlar → Modeli indir** (Settings → Download model), ~35 MB). It is very light, but the Turkish model's vocabulary **lacks** most common swear words, so it cannot recognise them even when it hears them. Only for PCs that cannot run Whisper.

### Game setting

Run the game in **borderless window** (windowed fullscreen) mode. Exclusive fullscreen games may not be capturable with window capture; use **Ekranın tamamı** (Entire screen) instead.

## TikTok LIVE Studio setup

1. **Add source → Window capture** → **Yayın Görüntüsü**. Resize it to fill the screen.
2. Choose **CABLE Output (VB-Audio Virtual Cable)** as the **microphone**.
3. **Turn off** Live Studio's own **game / desktop / system audio** capture. Otherwise game audio goes out twice (once without delay).
4. Live Studio must have **no other game capture, screen capture or real microphone** source. Otherwise uncensored audio or undelayed video leaks onto the stream.

The **Yayın Görüntüsü** window must stay open: it can sit behind the game but **must not be minimised** (the program restores it if it is). If you don't want to see it, the **Görüntüyü gizle** (Hide view) button in the top bar (or its hotkey) pushes the window to the right edge of the rightmost monitor and behind all windows (only 1 pixel stays on screen; fully off-screen, Windows drew it slowly and the stream fps dropped); it stays open and Live Studio should keep capturing it. **Görüntüyü göster** (Show view) brings it back. If you have a second monitor, putting the window there is easiest. The window position is remembered.

The window opens sized to fit your screen. Live Studio captures the window at its visible size, so the bigger the window, the sharper the stream; on a second monitor you can make it full size.

## Streaming order

1. Start the game.
2. `JourCensored.exe` → **▶ Başlat** (Start).
3. Start the stream in TikTok LIVE Studio.

## Updates

On start the program checks GitHub for a new release (can be turned off in **Ayarlar**). If there is one, a bar appears on **Ana Sayfa**; while censoring is stopped, press **Güncelle** (Update): the new version is downloaded and the program restarts. Your settings, word lists and downloaded models are kept.

## While streaming

- **Hotkeys** (**Kısayollar** (Hotkeys) page → press **Ata** (Assign), then press a key; Ctrl/Alt/Shift combinations, **mouse side buttons (Mouse4/Mouse5)** and keys like Ş/Ğ/Ü/Ö/Ç/İ all work). They work while the game is focused and do not take the key away from the game; they also work while Shift/Ctrl is held (sprinting/crouching), but not while the Win key is held. If you assign a single letter/digit it also fires while typing (the program warns you):
  - **Mikrofonu sustur / aç** (Mute / unmute microphone, default F9): because audio is delayed, pressing it within the delay after something slips out stops that too from airing.
  - **Basılı tutunca sustur** (Hold to mute): what you say while the key is held does not air.
  - **Basılı tutunca bip** (Hold to beep): what you say while the key is held is beeped (manual censor).
  - **Başlat / Durdur** (Start / Stop), **Test bip** (Test beep), **Yayın Görüntüsü gizle / göster** (Hide / show stream view).
- **Test bip** (Test beep): censors what you are saying right now; you should hear a beep on the stream after the delay. Use it to test the chain before going live.
- **Sansür sesi** (Censor sound, **Sansür** page): beep, silence or your own WAV file.
- Closing the window keeps the program running in the **system tray** (can be turned off on the **Ayarlar** (Settings) page). **Run when Windows starts** and **start censoring automatically** options are there too.

## Sync test

Before going live, watch the Live Studio preview and clap or fire in the game:
- If sound comes **before** the picture: lower **Görüntü → Görüntü ince ayarı** (Video fine-tune).
- If sound comes **after** the picture: raise it.

The virtual cable and Live Studio add small delays of their own, so a 50–150 ms adjustment may be needed.

## Troubleshooting

- **Video is smooth only while the mouse moves**: when a game covers the screen, Windows stops redrawing it (especially on high refresh rate monitors). Keep **Görüntü → Akıcı yakalama** (Smooth capture) on (default): it puts an invisible 1-pixel window in each monitor's corner that keeps Windows drawing.
- **The app closed / crashed**: Whisper runs in a separate process; if the GPU driver or Whisper crashes, the app stays open. The mic is muted for a moment for safety, Whisper restarts (after repeated GPU crashes it moves to the CPU) and the Log says `Whisper işlemi beklenmedik şekilde kapandı`. If the app itself still closes, the next launch shows why (including the Windows crash record) on the Log page. Send `jourcensored.log` and `cokme-*.txt` from **Log → Kayıt klasörünü aç**.
- **`!! GEÇ KALINDI` / `!! KISMEN GEÇ` (too late / partly too late)**: the word (or its start) was detected after it aired. Raise the delay to the recommended value shown in **Kayıt** (Log), or choose a faster Whisper model.
- **A word is not caught**: turn on **Sansür → Duyulan konuşmayı Kayıt'a yaz** (Write heard speech to the log) and press Start. `Duyulan: ...` lines in the log show what Whisper heard (listed words in `[brackets]`). If the word is spelled differently, add that spelling or its root (with `*`) to the list. Speaking clearly at normal speed improves accuracy.
- **Whisper does not start on the GPU** (log warns it runs on the CPU): the `tanı:` lines below show why (`devices = 1`: no GPU found; `Couldn't load dependency`: a file failed to load). Update your graphics driver. On the CPU use the **Hızlı** (Fast) model and 3000 ms delay.
- **Beeps in the wrong place**: don't use very short roots (like `a*`). With Vosk, "only search for listed words" may mistake similar-sounding words for banned ones.
- **Stream view is black**: if the game window closed, press **Yenile** (Refresh) on the **Görüntü** page and pick the source again. If the game is in exclusive fullscreen, switch to borderless window or use **Ekranın tamamı** (Entire screen).
- **Live Studio shows the stream view black**: the window may be minimised; restore it. If it persists, move the window to a second monitor or in front of the game.
- **No game audio**: set **Oyun sesi** (Game audio) to the device you hear the game on. The program sends **every sound** on that device (Discord, music, ...) to the stream.
- **The game stutters**: lower **FPS** to 30 and **Çözünürlük** (Resolution) to 720p; choose the **Hızlı** (Fast) Whisper model.
- **Video freezes on an AMD graphics card** (e.g. RX 9070 XT): on AMD cards the program automatically runs Whisper in a "compatibility mode" (noted in the log). If freezing continues, turn off **Sansür → Ekran kartını kullan** (Use graphics card) to run Whisper on the CPU (choose a smaller model), and send the `Görüntü ekran kartı:` and `UYARI` lines from the log. If no video arrives for 2 s, the program restarts the capture by itself.
- **Delay**: at most 15000 ms. A long delay needs GPU memory; at start the program warns if it doesn't fit (lower FPS or resolution).
- **Stream video stutters**: the stream view is drawn in step with the monitor refresh; set **FPS** to your stream's frame rate (TikTok is usually 30; for smoother video use 60 here and 60 fps in Live Studio). For fullscreen games try the **Ekranın tamamı** (Entire screen) source. Whisper shares the GPU with the game and the stream view: the largest model can make fps unsteady on a mid-range card; try the **Dengeli** (Balanced) model. The fps card on Home names the cause: *oyun az kare veriyor* (the game itself renders few frames) or *ekran kartı yetişmiyor* (the GPU cannot keep up: use a smaller model or turn off **Ekran kartını kullan**). Keeping the stream view on a second monitor rather than the game's monitor also helps. On the GPU, Whisper paces itself after its first measurement (about once a second with the largest model) and leaves ~40% of the card to the game; the log shows a "Whisper 1,0 sn'de bir dinliyor" line.

## Development

Requires the .NET 8 SDK.

```bash
dotnet test tests/JourCensored.Tests
dotnet publish src/JourCensored -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
```

The `dist` folder contains `runtimes/` (Whisper's native files) next to the exe; distribute them together.

Layout:

```
JourCensored.sln
src/
  JourCensored.Core/      platform-independent logic; also tested on Linux
    Audio/                delay buffer, censor, filter, PCM conversion, WAV reading, panic mute
    Config/               settings (config.json)
    Hotkeys/              hotkey parsing and matching
    Update/               version check
    Video/                frame scheduling, GPU memory, monitor/window selection
    Vosk/                 Vosk model and grammar helpers
    Whisper/              sliding window, word timing, Whisper process protocol
    Words/                banned/allowed word lists
  JourCensored/           the Windows app (NAudio, Whisper.net + Vulkan, Vosk, Windows.Graphics.Capture, Direct3D 11, WinForms)
    Audio/                audio capture, Whisper/Vosk recognisers, separate Whisper process
    Video/                capture, delayed video and the stream view window
    UI/                   main window (MainForm.*.cs parts), wizard, theme
      Controls/           custom controls
tests/
  JourCensored.Tests/     core tests (same folder layout)
  data/                   Whisper sample audio
assets/logo/              logo sources
docs/                     design and plan documents
```
- `JourCensored.exe --whisper-selftest <model.bin> <audio.wav>`: checks that Whisper loads and transcribes the audio (result in `selftest.txt`). `--shader-selftest` checks that the video shader compiles.

On every push to `main` and `ccr-*`, GitHub Actions runs the tests on Windows, builds the exe, compiles the shader, tests Whisper with `tests/data/tr-ornek.wav` and uploads the zip; pushing a `v*` tag publishes it to Releases.

## License

MIT
