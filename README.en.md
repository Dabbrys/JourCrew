# Jour Censored — Profanity Censor for TikTok LIVE (Windows)

[Türkçe](README.md) | **English**

While you stream with TikTok LIVE Studio, Jour Censored **beeps out banned words before they reach the stream**. Game video, game audio and your voice stay **in sync** on the stream. **No OBS needed.**

> The program's interface is in **Turkish**. This guide gives the Turkish label first and the English meaning in parentheses, e.g. **Başlat** (Start).

## How it works

To silence a word before it airs, the program has to hear and recognise it first. So audio **and video** go to the stream with a fixed delay (**2 s** recommended):

```
Game window ─> capture ─> held 2 s on the GPU ─> "Yayın Görüntüsü" window ─> Live Studio: Window capture
Microphone ──┬─> Speech recognition (Whisper or EVREN) ─> "banned word!" ─┐
             └─> 2 s delay ───────────────────────────> BEEP ─────────────┤
Game audio ───> 2 s delay ────────────────────────────────────────────────┴─> CABLE Input ─> Live Studio: microphone = CABLE Output
```

- Video frames are held **on the graphics card**; they are never copied to the CPU, so the game's FPS is barely affected.
- There are three speech recognition engines (**Sansür → Tanıma motoru**, Censor → Recognition engine):
  - **Whisper** (recommended): runs on your PC and recognises Turkish profanity. It runs **on the GPU** (NVIDIA, AMD, Intel via Vulkan; nothing extra to install) or on the CPU. Your voice is never sent to the internet.
  - **EVREN bulut** (EVREN cloud): audio is sent to the `qwen3-asr-1.7b` model on EVREN. It doesn't use the GPU, so the game's fps is unaffected. It needs an API key and spends credits ([below](#evren-cloud)).
  - **Vosk**: very light, but doesn't know most swear words.

## Requirements (free)

1. **Windows 10 (2004 or later) or Windows 11**
2. **VB-Audio Virtual Cable**: https://vb-audio.com/Cable/ (restart the PC after installing)

Nothing else (no Python, .NET or OBS install). Keep your graphics driver up to date.

## Installation

1. Download `JourCensored.zip` from **Releases** (or **Actions → Windows exe** → latest successful run → **Artifacts → JourCensored**). Extract the **whole** zip into a folder you create, e.g. `C:\JourCensored`. The `runtimes` folder must stay next to the exe (Whisper uses it).
2. Run `JourCensored.exe`. If Windows warns about an "unknown publisher", click **More info → Run anyway**.
   On first start the **Kurulum sihirbazı** (Setup wizard) opens and walks you through the steps below (VB-Cable, audio, Whisper model, video, words, Live Studio). Reopen it later from **Ana Sayfa → Hazırlık → Kurulum sihirbazı** or the **Ayarlar** (Settings) page. The steps below are for manual setup.
3. **Sansür** (Censor) page (left menu):
   - **Tanıma motoru** (Recognition engine): Whisper (or [EVREN cloud](#evren-cloud)).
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
   - **Gecikme** (Delay): start with **2000 ms** (3000 if Whisper runs on the CPU). When started, the program measures recognition speed (Whisper or EVREN). The **Ana Sayfa** (Home) page's **Tanıma hızı** (Recognition speed) card shows the running engine, its ms and the recommended minimum delay; it warns if your delay is lower.
5. **Görüntü** (Video) page (left menu):
   - **Kaynak** (Source):
     - **Pencere: …** (Window) — the game window (works best in borderless windowed mode).
     - **Ekranın tamamı N — tam ekran oyunlar dahil** (Entire screen N — including fullscreen games) — the whole monitor; also captures fullscreen games. It does not inject code into the game (no ban risk in anti-cheat games). **Hide** the "Yayın Görüntüsü" window (see below) or put it on another monitor. (The old "Oyun yakalama" option crashed the app on some GPU drivers and was removed; existing selections switch to this automatically.)
     If it isn't listed, press **Yenile** (Refresh). The source can be changed while streaming; the new source reaches the stream after the delay.
   - **FPS**: 15–60. 30 is usually enough for streaming; 60 is smoother but needs twice the GPU memory. The estimated memory is shown below.
   - **Çözünürlük** (Resolution): 1080p (recommended), 720p or source size.
6. **Yasaklı Kelimeler** (Banned Words) page (left menu): press **Hazır Türkçe küfür listesini ekle** (Add the ready-made Turkish profanity list), then add your own words (saved as you type):
   ```
   word      <- only this word
   word*     <- everything starting with this root (words, wordy, ...)
   ```
   Turkish words take suffixes, so putting `*` after the root is recommended. Beware of roots that start innocent words: `göt*` also catches "götür" (carry), `am*` also catches "ama" (but); the ready-made list writes those forms out one by one for that reason. Or write the innocent word in the **İzin verilen** (Allowed) box on the right (e.g. `götür*`): words there are never beeped, even if the banned list matches them (`izinli_kelimeler.txt`). You can add words in any language.
7. **▶ Başlat** (Start). The **Yayın Görüntüsü** (Stream View) window opens. **Ana Sayfa** (Home) shows live status (mic, beep count, fps, recognition speed), the **Hazırlık** (Setup) checklist (click a missing item to open the page that fixes it) and **Son olaylar** (Recent events). **Hızlı ayarlar** (Quick settings) change the delay, censor sound, recognition engine, Whisper model and video source. Detected words appear as red `[BİP]` lines; full details are on the **Kayıt** (Log) page.

Settings are saved as `config.json` and words as `yasakli_kelimeler.txt` next to the exe. Models are downloaded into the `models` folder. There is no Save button: every setting is saved automatically and, while streaming, applied immediately. Delay, volumes, censor sound, video source/offset, cursor, hotkeys, apps sent to the stream and the word list change without stopping the stream. If a device, the recognition engine/model, GPU, fps, resolution or speaker censoring changes, the program restarts the stream by itself (a few seconds of silence; the log says why). No need to press Stop → Start.

### EVREN cloud

If the game uses the GPU fully or Whisper lowers fps, move recognition to the cloud:

1. **Sansür → Tanıma motoru → EVREN bulut**.
2. Enter your key in **EVREN API anahtarı** (EVREN API key) then press Enter (or leave the box); it is saved automatically. The key is stored encrypted (DPAPI) for this Windows user only and is never shown again. Don't share your key; never paste it into a chat, GitHub or a screenshot.
3. Download the **Yedek Whisper modeli** (backup Whisper model; recommended). If EVREN can't be reached (internet, no credits, invalid key), the mic is muted briefly and the program switches to local Whisper without stopping the stream. The **Tanıma hızı** (Recognition speed) card then shows an orange **Whisper (yedek)**. Speaker censoring falls back to Whisper the same way. Once internet/credits are back, press the **EVREN'e dön** (Back to EVREN) button that appears in the top bar, or its hotkey; the stream keeps running, and if EVREN is still unreachable Whisper stays on. Without a backup model the mic stays muted for safety.

- Audio is sent in 2.5 s chunks once a second. Silence is not sent. A request usually takes 0.5–0.9 s; a 2000 ms delay is enough.
- You pay per audio minute (0.011342 credits/min; double on weekdays 09–18 Istanbul time). An hour of continuous speech costs at most ~1.7 credits. Every 10 minutes the log shows the audio sent, estimated credits and remaining credits.
- The model gives no word timings, so they are estimated from the audio; the beep gets an extra 0.3 s before and after the word.

### Keeping Spotify off the stream

**Ses → Yayına giden uygulamalar** (apps sent to the stream): the list shows apps currently playing on the game audio device (if one is missing, start it and press **Yenile**, Refresh). Checked apps go to the stream; unchecked ones (default: Spotify) are still heard in your headphones but don't go to the stream or to speaker censoring (so TikTok doesn't mute the stream for copyrighted music). The program captures each app playing on the game audio device separately; a newly started app joins the stream within 1 s and the log shows `Yayına eklendi: ...`. Needs Windows 11; on Windows 10, or if it fails, the whole game audio device goes to the stream (noted in the log). Changing a checkbox while streaming applies within 1 s (if the stream started with everything checked, the program restarts the stream by itself). A program that started an excluded app and plays audio itself (e.g. Steam, a launcher) is not captured, since the excluded app would come along with it; the log shows `Not: ... yayına alınmıyor`. With everything checked, the old behaviour (whole device) is used. Windows notification sounds also stay off the stream in this mode.

### Censoring speaker audio

Turn on **Sansür → Hoparlör sesini de sansürle** (also censor speaker audio) to recognise speech coming from your speakers too (friends on Discord, game dialogue, song lyrics) and beep it on the stream; you still hear it normally. **Ses → Oyun sesi** (game audio) must be on. A second recogniser runs with the same engine as the mic: GPU load with Whisper, or credits with EVREN, roughly double. Accuracy drops amid music and effects, so false beeps can happen. With **Hoparlör sansürü kapsamı → Yalnız Discord** (speaker censoring scope: Discord only) the recogniser listens to Discord only and beeps only Discord's audio: game audio isn't cut, music/effects cause no false beeps, and load and credits drop (Windows 11). In the log this recogniser's lines show `[Hoparlör]` and its beeps `[BİP] (hoparlör)`.

### Vosk (old, lightweight engine)

You can choose **Sansür → Tanıma motoru → Vosk** (download it under **Ayarlar → Modeli indir** (Settings → Download model), ~35 MB). It is very light, but the Turkish model's vocabulary **lacks** most common swear words, so it cannot recognise them even when it hears them. Only for PCs that can run neither Whisper nor EVREN.

### Game setting

Borderless window (windowed fullscreen) mode is smoothest. If an exclusive fullscreen game gives no frames as a window, the program captures the game's monitor automatically (noted in the log). When you alt-tab out, the video holds the last frame; the desktop is not streamed. With two monitors, keep the stream view on the monitor without the game.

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
- **`!! GEÇ KALINDI` / `!! KISMEN GEÇ` (too late / partly too late)**: the word (or its start) was detected after it aired. Raise the delay to the recommended value on the **Tanıma hızı** (Recognition speed) card, or choose a faster Whisper model.
- **EVREN stopped / Whisper (yedek) is running**: the log line `UYARI: EVREN durdu (...)` gives the reason (invalid key, no credits, unreachable 3 times in a row). Check your internet and credits, then press **EVREN'e dön**. With EVREN selected, Whisper runs only in this case; apart from a few seconds during the switch, the two never run at the same time.
- **A word is not caught**: turn on **Sansür → Duyulan konuşmayı Kayıt'a yaz** (Write heard speech to the log) and press Start. `Duyulan: ...` lines in the log show what Whisper heard (listed words in `[brackets]`). If the word is spelled differently, add that spelling or its root (with `*`) to the list. Speaking clearly at normal speed improves accuracy.
- **Whisper does not start on the GPU** (log warns it runs on the CPU): the `tanı:` lines below show why (`devices = 1`: no GPU found; `Couldn't load dependency`: a file failed to load). Update your graphics driver. On the CPU use the **Hızlı** (Fast) model and 3000 ms delay.
- **Beeps in the wrong place**: don't use very short roots (like `a*`). With Vosk, "only search for listed words" may mistake similar-sounding words for banned ones.
- **Stream view is black**: if the game window closed, press **Yenile** (Refresh) on the **Görüntü** page and pick the source again. If the game is in exclusive fullscreen, switch to borderless window or use **Ekranın tamamı** (Entire screen).
- **Live Studio shows the stream view black**: the window may be minimised; restore it. If it persists, move the window to a second monitor or in front of the game.
- **No game audio**: set **Oyun sesi** (Game audio) to the device you hear the game on. The program sends **every sound** on that device (Discord, music, ...) to the stream.
- **The game stutters / fps drops**: lower **FPS** to 30 and **Çözünürlük** (Resolution) to 720p; choose a smaller Whisper model or switch to **EVREN bulut** (uses no GPU). On the GPU, Whisper runs at lower priority than the game.
- **Video freezes on an AMD graphics card** (e.g. RX 9070 XT): on AMD cards the program automatically runs Whisper in a "compatibility mode" (noted in the log). If freezing continues, turn off **Sansür → Ekran kartını kullan** (Use graphics card) to run Whisper on the CPU (choose a smaller model), and send the `Görüntü ekran kartı:` and `UYARI` lines from the log. If no video arrives for 2 s, the program restarts the capture by itself; repeated restarts back off (5 → 10 → 20 → 40 → 60 s) so the game doesn't stutter. On a FreeSync monitor, missed frames can't be counted (noted in the log). Most stable: EVREN cloud, or **Ekran kartını kullan** off.
- **Delay**: at most 15000 ms. A long delay needs GPU memory; at start the program warns if it doesn't fit (lower FPS or resolution).
- **Stream video stutters**: the stream view is drawn in step with the monitor refresh; set **FPS** to your stream's frame rate (TikTok is usually 30; for smoother video use 60 here and 60 fps in Live Studio). For fullscreen games try the **Ekranın tamamı** (Entire screen) source. Whisper shares the GPU with the game and the stream view: the largest model can make fps unsteady on a mid-range card; try the **Dengeli** (Balanced) model. The fps card on Home names the cause: *oyun az kare veriyor* (the game itself renders few frames) or *ekran kartı yetişmiyor* (the GPU cannot keep up: use a smaller model or turn off **Ekran kartını kullan**). Keeping the stream view on a second monitor rather than the game's monitor also helps. On the GPU, Whisper paces itself after its first measurement (about once a second with the largest model) and leaves at least half of the card to the game; the log shows a "Whisper 1,0 sn'de bir dinliyor" line.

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
    Whisper/              sliding window, word timing (incl. estimating from text), WAV encoding, speed tracking, Whisper process protocol
    Words/                banned/allowed word lists
  JourCensored/           the Windows app (NAudio, Whisper.net + Vulkan, Vosk, EVREN HTTP, Windows.Graphics.Capture, Direct3D 11, WinForms)
    Audio/                audio capture, Whisper/Vosk/EVREN recognisers, separate Whisper process, key encryption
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
