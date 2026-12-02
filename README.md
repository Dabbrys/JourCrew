# claude — TikTok LIVE Küfür Sansürü (Windows)

TikTok LIVE Studio ile yayın yaparken mikrofonda yasaklı bir kelime söylediğinizde onu **yayına çıkmadan bip sesiyle** kapatır. Oyun görüntüsü, oyun sesi ve sesiniz yayında **senkron** kalır. **OBS gerekmez.**

## Nasıl çalışır?

Bir kelimeyi yayına çıkmadan kapatmak için program onu önce duyup tanımalı. Bu yüzden ses **ve görüntü** yayına sabit bir gecikmeyle (varsayılan **1,5 sn**) gider:

```
Oyun penceresi ─> yakala ─> ekran kartında 1,5 sn bekletme ─> "Yayın Görüntüsü" penceresi ─> Live Studio: Pencere yakalama
Mikrofon ──┬─> Konuşma tanıma (Vosk, internetsiz) ─> "yasaklı kelime!" ─┐
           └─> 1,5 sn bekletme ─────────────────────> BİP ──────────────┤
Oyun sesi ───> 1,5 sn bekletme ─────────────────────────────────────────┴─> CABLE Input ─> Live Studio: mikrofon = CABLE Output
```

- Görüntü kareleri **ekran kartında** bekletilir; işlemciye kopyalanmaz, oyunun FPS'i neredeyse etkilenmez.
- Konuşma tanıma **işlemcide** çalışır, **AMD ve NVIDIA** kartlarda aynıdır. Ses internete gönderilmez.

## Gerekenler (ücretsiz)

1. **Windows 10 (2004 veya üstü) ya da Windows 11**
2. **VB-Audio Virtual Cable**: https://vb-audio.com/Cable/ (kurduktan sonra bilgisayarı yeniden başlatın)

Başka hiçbir şey gerekmez: program tek bir `.exe` dosyasıdır (Python, .NET veya OBS kurulumu yok).

## Kurulum

1. GitHub'da **Releases** bölümünden (ya da **Actions → Windows exe** → en son başarılı çalışma → **Artifacts**) `YayinSansuru.exe`'yi indirin. Kendi oluşturacağınız bir klasöre koyun, ör. `C:\YayinSansuru`.
2. `YayinSansuru.exe`'yi açın. Windows "bilinmeyen yayıncı" uyarısı verirse **Ek bilgi → Yine de çalıştır**.
3. **Genel** sekmesi → **Modeli indir** (bir kez, ~35 MB).
4. **Ses** sekmesi:
   - **Mikrofon**: kendi mikrofonunuz.
   - **Oyun sesi**: oyunu duyduğunuz kulaklık/hoparlör.
   - **Çıkış**: **CABLE Input**.
   - **Gecikme**: 1500 ms ile başlayın.
5. **Görüntü** sekmesi:
   - **Kaynak**: oyun penceresi (listede yoksa oyunu açıp **Yenile**). Yayın sürerken de değiştirilebilir; yeni kaynak gecikme süresi (1,5 sn) sonra yayına geçer, Durdur → Başlat gerekmez.
   - **FPS**: 15–60 arası. Yayın için 30 genelde yeterli; 60 daha akıcı ama iki kat ekran kartı belleği ister. Tahmini bellek altında yazar.
   - **Çözünürlük**: 1080p (önerilen), 720p veya kaynak boyutu.
6. **Yasaklı Kelimeler** sekmesine kelimelerinizi yazıp **Kaydet**:
   ```
   kelime      <- yalnızca bu kelime
   kelime*     <- bu kökle başlayan her şey (kelimeler, kelimeyi, kelimeci...)
   ```
   Türkçede kelimeler ek aldığı için kökün sonuna `*` koymanız önerilir. **Model sözlüğünde kontrol et**, modelin tanıyamayacağı kelimeleri gösterir.
7. **▶ Başlat**. **Yayın Görüntüsü** penceresi açılır. Algılanan kelimeler **Kayıt** sekmesinde kırmızı `[BİP]` satırları olarak görünür.

Ayarlar `config.json`, kelimeler `yasakli_kelimeler.txt` olarak exe'nin yanına kaydedilir. Model `models` klasörüne iner.

### Oyun ayarı

Oyunu **kenarlıksız pencere** (borderless / windowed fullscreen) modunda çalıştırın. Tam ekran (exclusive fullscreen) oyunlar yakalanamayabilir.

## TikTok LIVE Studio ayarı

1. **Kaynak ekle → Pencere yakalama** → **Yayın Görüntüsü**. Ekranı kaplayacak şekilde büyütün.
2. **Mikrofon** olarak **CABLE Output (VB-Audio Virtual Cable)** seçin.
3. Live Studio'nun **oyun sesi / masaüstü sesi / sistem sesi** yakalamasını **kapatın**. Yoksa oyun sesi iki kez (biri gecikmesiz) gider.
4. Live Studio'da başka bir **oyun yakalama, ekran yakalama veya gerçek mikrofon** kaynağı **olmamalı**. Olursa sansürsüz ses ya da gecikmesiz görüntü yayına sızar.

**Yayın Görüntüsü** penceresi açık kalmalıdır: oyunun arkasında kalabilir ama **simge durumuna küçültülemez** (küçültülürse program onu geri açar). İkinci monitörünüz varsa pencereyi oraya koymak en rahatıdır. Pencerenin yeri bir sonraki açılışta hatırlanır.

Pencere ekrana sığacak boyutta açılır. Live Studio pencereyi göründüğü boyutta yakalar; pencere ne kadar büyükse yayın o kadar net olur, ikinci monitörde tam boyuta büyütebilirsiniz.

## Yayın sırası

1. Oyunu açın.
2. `YayinSansuru.exe` → **▶ Başlat**.
3. TikTok LIVE Studio'da yayını başlatın.

## Yayın sırasında

- **Panik tuşu (varsayılan F9)**: mikrofonu anında susturur/açar; oyun açıkken de çalışır. Ses 1,5 sn geride gittiği için, ağzınızdan bir şey kaçtıktan sonra **1,5 sn içinde** basarsanız o da yayına çıkmaz. Tuşu **Genel** sekmesinden değiştirebilirsiniz (ör. `Ctrl+Shift+M`).
- **Test bip**: o an söylediğinizi sansürler; 1,5 sn sonra yayında bip duyulmalıdır. Zinciri yayından önce denemek için kullanın.
- **Sansür sesi** (**Sansür** sekmesi): bip, sessizlik veya kendi WAV dosyanız.
- Pencereyi kapatınca program **sistem tepsisinde** çalışmaya devam eder (Genel sekmesinden kapatılabilir). **Windows açılınca çalıştır** ve **açılınca sansürü otomatik başlat** seçenekleri de oradadır.

## Senkron testi

Yayından önce Live Studio önizlemesinde ekrana bakarak elinizi çırpın ya da oyunda ateş edin:
- Ses görüntüden **önce** geliyorsa: **Görüntü → Görüntü ince ayarı**'nı azaltın.
- Ses görüntüden **sonra** geliyorsa: artırın.

Sanal kablonun ve Live Studio'nun kendi küçük gecikmeleri yüzünden 50–150 ms'lik ince ayar gerekebilir.

## Sorun giderme

- **`!! GEÇ KALINDI` uyarısı**: Kelime algılandı ama yayına çıkmıştı. Gecikmeyi artırın, ör. 2000.
- **Kelime hiç yakalanmıyor**: **Model sözlüğünde kontrol et**'e basın; sözlükte olmayan kelimelerin farklı yazılışlarını veya köklerini (`*` ile) ekleyin.
- **Yanlış yere bip**: "Yalnızca listedeki kelimeleri ara" açıkken benzer sesli kelimeler bazen yasaklı sanılabilir. Çok kısa kökler (`a*` gibi) kullanmayın.
- **Yayın Görüntüsü siyah**: Oyun penceresi kapandıysa **Görüntü** sekmesinde **Yenile**'ye basıp kaynağı yeniden seçin. Oyun tam ekran (exclusive) modundaysa kenarlıksız pencereye geçin.
- **Live Studio Yayın Görüntüsü'nü siyah gösteriyor**: Pencere simge durumunda olabilir; geri açın. Sorun sürerse pencereyi ikinci monitöre ya da oyunun önüne alın.
- **Oyun sesi yok**: **Oyun sesi** ayarını oyunu duyduğunuz cihaza getirin. Program o cihazda çalan **her sesi** (Discord, müzik vb.) yayına alır.
- **Oyun takılıyor**: **FPS**'i 30'a, **Çözünürlük**'ü 720p'ye düşürün.

## Geliştirme

.NET 8 SDK gerekir.

```bash
dotnet test tests/YayinSansuru.Tests
dotnet publish src/YayinSansuru -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
```

- `src/YayinSansuru.Core`: platformdan bağımsız mantık (gecikme tamponu, sansür, süzgeç, kelime listesi, ayarlar, kare zamanlaması). Linux'ta da test edilir.
- `src/YayinSansuru`: Windows uygulaması (NAudio, Vosk, Windows.Graphics.Capture, Direct3D 11, WinForms).

Her `main` ve `ccr-*` push'unda GitHub Actions Windows'ta testleri çalıştırıp exe derler; `v*` etiketi atılınca Releases'a koyar.
