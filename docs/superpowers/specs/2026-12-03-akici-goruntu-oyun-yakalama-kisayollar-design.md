# Akıcı görüntü, oyun yakalama, gizlenebilir pencere, kısayollar

## Neden (kullanıcı)

- "Oyun görüntüsü yayına bir tık kasmalı gidiyor" → en iyi şekilde optimize.
- "Oyun yakalama da ekle."
- "Yayın Görüntüsü penceresini saklayabilmeliyiz."
- "Panik tuşunu istediğimiz tuşa, istediğimizi atayabilmeliyiz."

## Kullanıcının kararları

- Oyun yakalama: **ekran tabanlı** (DXGI Desktop Duplication). Enjeksiyon yok (hile korumalı oyunlarda ban riski).
- Pencere gizleme: **ekran dışına taşıma** (sanal kamera değil).

## Tasarım

### 1. Takılma (akıcılık)

Neden: "Yayın Görüntüsü" kendi zamanlayıcısıyla (`Thread.Sleep`, `Present(0)`) `fps` hızında çiziliyor; monitör yenilemesiyle ve yakalanan karelerin zamanlarıyla uyumsuz. Kareler düzensiz aralıklarla gösteriliyor (bazısı iki kez, bazısı hiç).

- Çizim monitör yenilemesine bağlanır: swapchain `FrameLatencyWaitableObject` bayrağıyla, en fazla 1 kare gecikme; her turda bekleme nesnesi beklenir (kilit dışında), sonra `Present(1)`.
- Gösterilecek kare her turda `şimdi − gecikme` zamanına göre seçilir (değişmedi); çizim yenileme hızında olduğu için kareler yakalandıkları aralıkla gösterilir.
- Çizim iş parçacığına MMCSS "Games" önceliği; yakalama havuzu 2 yerine 3 tampon.
- `fps` ayarı yakalanan kare hızını ve halka boyutunu belirlemeye devam eder.

### 2. Oyun yakalama (ekran tabanlı)

- Yeni kaynak türü: `game:<aygıt adı>` → arayüzde "Oyun yakalama (tam ekran dahil) — Ekran N".
- DXGI Desktop Duplication: monitöre bağlı ekran kartında D3D cihazı oluşturulur (karma ekran kartlı dizüstülerde zorunlu), `IDXGIOutput5.DuplicateOutput1` ile BGRA8 istenir, ayrı iş parçacığında `AcquireNextFrame`; mevcut ölçekleme/halka yolu (`DrawInto`) kullanılır.
- Zaman damgası `LastPresentTime` (QPC); 0 ise (yalnızca fare hareketi) kare atlanır.
- `ACCESS_LOST` (çözünürlük değişimi, UAC, tam ekrana geçiş) → çoğaltma yeniden kurulur.
- Fare imleci bu modda görüntüye çizilmez (README'de yazılır).
- Sonsuz ayna: Yayın Görüntüsü aynı monitördeyse gizlenmeli (aşağıda) veya başka monitörde olmalı; uyarı metni güncellenir.

### 3. Pencereyi gizleme

- "Gizle/Göster": pencere görünür masaüstünün (tüm monitörlerin) dışına taşınır; açık kalır (küçültülmez) ki Live Studio yakalamaya devam edebilsin. Göster: son görünür konumuna döner.
- Ana pencerede düğme, tepside menü öğesi ve kısayol. Gizli durumu ayarlarda saklanır (`video_window_hidden`), Başlat'ta uygulanır.
- Risk: Live Studio'nun ekran dışındaki pencereyi yakalayıp yakalamadığı kullanıcıda denenir.

### 4. Kısayollar

- `RegisterHotKey` bırakılır: tuşu oyundan çalar (F9 oyunda çalışmaz) ve bırakmayı bildirmez. Yerine 10 ms'de bir `GetAsyncKeyState` yoklaması: oyun tuşu almaya devam eder, basılı tutma desteklenir.
- Atanabilir eylemler (her biri ayrı tuş, boş bırakılabilir):
  - Mikrofonu sustur / aç (varsayılan F9; eski `panic_hotkey` buraya okunur)
  - Basılı tutunca sustur
  - Basılı tutunca bip (elle sansür)
  - Başlat / Durdur
  - Test bip
  - Yayın Görüntüsü gizle / göster
- Tuşlar: harf, rakam, F1–F24, numpad, ok/Insert/Home/... , Ctrl/Shift/Alt kombinasyonları, **fare yan tuşları (Mouse4, Mouse5) ve orta tuş**.
- Atama: "Ata" düğmesine basıp tuşa/kombinasyona basılır (yoklamayla yakalanır, fare tuşları dahil); "Temizle" ile kaldırılır. Aynı tuş iki eyleme atanırsa uyarı.

### Kod yapısı

- Core (test edilir): `HotkeyParser` genişler (fare tuşları, yeni adlar, `Format`); `HotkeyMatcher` (basılı tuş kümesinden basma/bırakma kenarlarını üretir, değiştiriciler tam eşleşir); `AppConfig` yeni alanlar (`hotkey_*`, `video_window_hidden`) ve eski `panic_hotkey` uyumu; `WindowPlacement.OffScreen(virtualScreen, size)`.
- Uygulama: `UI/HotkeyPoller` (iş parçacığı + `GetAsyncKeyState`), `Video/DesktopDuplication`, `DelayedVideo` (waitable swapchain, MMCSS, gizle/göster, oyun yakalama kaynağı), `MainForm` (Kısayollar bölümü, gizle düğmesi).

## Riskler

1. Live Studio ekran dışındaki pencereyi yakalamayabilir → kullanıcı dener; yakalamazsa sanal kamera konuşulur.
2. Bazı hile korumaları `GetAsyncKeyState` yoklamasını engellemez (Discord da kullanır); sorun beklenmez.
3. Desktop Duplication bazı HDR/karma ekran kartı durumlarında hata verebilir → kayda yazılır, pencere yakalamaya dönülebilir.
