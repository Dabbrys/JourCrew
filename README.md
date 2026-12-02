# claude — TikTok LIVE Küfür Sansürü (Windows)

TikTok LIVE Studio ile yayın yaparken mikrofonda yasaklı bir kelime söylediğinizde onu **yayına çıkmadan bip sesiyle** kapatır. Oyun görüntüsü, oyun sesi ve sesiniz yayında **senkron** kalır. **OBS gerekmez.**

## Nasıl çalışır?

Bir kelimeyi yayına çıkmadan kapatmak için program onu önce duyup tanımalı. Bu yüzden ses **ve görüntü** yayına sabit bir gecikmeyle (Whisper ile önerilen **2 sn**) gider:

```
Oyun penceresi ─> yakala ─> ekran kartında 2 sn bekletme ─> "Yayın Görüntüsü" penceresi ─> Live Studio: Pencere yakalama
Mikrofon ──┬─> Konuşma tanıma (Whisper, internetsiz) ─> "yasaklı kelime!" ─┐
           └─> 2 sn bekletme ─────────────────────────> BİP ───────────────┤
Oyun sesi ───> 2 sn bekletme ──────────────────────────────────────────────┴─> CABLE Input ─> Live Studio: mikrofon = CABLE Output
```

- Görüntü kareleri **ekran kartında** bekletilir; işlemciye kopyalanmaz, oyunun FPS'i neredeyse etkilenmez.
- Konuşma tanıma **Whisper** ile yapılır: sözlüğü sınırlı değildir, Türkçe küfürleri tanır. **Ekran kartında** (NVIDIA, AMD, Intel; Vulkan ile, ek kurulum gerekmez) çalışır; ekran kartı yoksa işlemcide. Ses internete gönderilmez.

## Gerekenler (ücretsiz)

1. **Windows 10 (2004 veya üstü) ya da Windows 11**
2. **VB-Audio Virtual Cable**: https://vb-audio.com/Cable/ (kurduktan sonra bilgisayarı yeniden başlatın)

Başka hiçbir şey gerekmez (Python, .NET veya OBS kurulumu yok). Ekran kartı sürücünüz güncel olsun.

## Kurulum

1. GitHub'da **Releases** bölümünden `YayinSansuru.zip`'i (ya da **Actions → Windows exe** → en son başarılı çalışma → **Artifacts → YayinSansuru**) indirin. Zip'in **tamamını** kendi oluşturacağınız bir klasöre açın, ör. `C:\YayinSansuru`. `runtimes` klasörü exe'nin yanında kalmalı (Whisper onu kullanır).
2. `YayinSansuru.exe`'yi açın. Windows "bilinmeyen yayıncı" uyarısı verirse **Ek bilgi → Yine de çalıştır**.
3. **Sansür** sekmesi:
   - **Tanıma motoru**: Whisper.
   - **Whisper modeli** (küçükten büyüğe: hız azalır, isabet artar):
     - En hızlı (~31 MB), Hızlı (~57 MB): ekran kartı yoksa.
     - Dengeli (~181 MB).
     - İyi (~514 MB), **Çok iyi (~547 MB; ekran kartıyla önerilen)**, Çok iyi yüksek hassasiyet (~834 MB).
     - En isabetli (~1 GB; güçlü ekran kartı, yavaş).
     Ekran kartında Whisper ayrıca tam bağlam, 4 sn pencere ve beam search kullanır (daha isabetli).
   - **Ekran kartını kullan** açık.
   - **Whisper modelini indir** (bir kez).
4. **Ses** sekmesi:
   - **Mikrofon**: kendi mikrofonunuz.
   - **Oyun sesi**: oyunu duyduğunuz kulaklık/hoparlör.
   - **Çıkış**: **CABLE Input**.
   - **Gecikme**: Whisper ile **2000 ms** ile başlayın (ekran kartı yoksa 3000). Program başlayınca ölçtüğü hıza göre önerilen gecikmeyi **Kayıt** sekmesine yazar; daha azsa uyarır.
5. **Görüntü** sekmesi:
   - **Kaynak**: oyun penceresi (listede yoksa oyunu açıp **Yenile**). Yayın sürerken de değiştirilebilir; yeni kaynak gecikme süresi kadar sonra yayına geçer, Durdur → Başlat gerekmez.
   - **FPS**: 15–60 arası. Yayın için 30 genelde yeterli; 60 daha akıcı ama iki kat ekran kartı belleği ister. Tahmini bellek altında yazar.
   - **Çözünürlük**: 1080p (önerilen), 720p veya kaynak boyutu.
6. **Yasaklı Kelimeler** sekmesi: **Hazır Türkçe küfür listesini ekle**'ye basın, sonra kendi kelimelerinizi ekleyip **Kaydet**:
   ```
   kelime      <- yalnızca bu kelime
   kelime*     <- bu kökle başlayan her şey (kelimeler, kelimeyi, kelimeci...)
   ```
   Türkçede kelimeler ek aldığı için kökün sonuna `*` koymanız önerilir. Masum kelimelerle başlayan köklere dikkat: `göt*` "götür"ü, `am*` "ama"yı da yakalar; hazır liste bu yüzden onları tek tek yazar.
7. **▶ Başlat**. **Yayın Görüntüsü** penceresi açılır. Algılanan kelimeler **Kayıt** sekmesinde kırmızı `[BİP]` satırları olarak görünür.

Ayarlar `config.json`, kelimeler `yasakli_kelimeler.txt` olarak exe'nin yanına kaydedilir. Modeller `models` klasörüne iner.

### Vosk (eski, hafif motor)

**Sansür → Tanıma motoru → Vosk** seçilebilir (**Genel → Modeli indir**, ~35 MB). Çok hafiftir ama Türkçe modelinin sözlüğünde yaygın küfürlerin çoğu (orospu, piç, amına, sikerim, yarrak, ibne...) **yoktur**; bunları duysa da tanıyamaz. Yalnızca Whisper'ı kaldıramayan bilgisayarlar için.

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

- **`!! GEÇ KALINDI` / `!! KISMEN GEÇ` uyarısı**: Kelime (ya da başı) yayına çıktıktan sonra yakalandı. Gecikmeyi **Kayıt**'ta yazan önerilen değere çıkarın veya daha hızlı Whisper modeli seçin.
- **Kelime yakalanmıyor**: **Sansür → Duyulan konuşmayı Kayıt'a yaz**'ı açıp Başlat'a basın. Kayıt'ta `Duyulan: ...` satırları Whisper'ın ne duyduğunu gösterir (listede olanlar `[köşeli]`). Kelime farklı yazılıyorsa o yazılışı ya da kökünü (`*` ile) listeye ekleyin. Net ve normal hızda konuşmak isabeti artırır.
- **Whisper ekran kartında başlamıyor** (Kayıt'ta "işlemcide çalışıyor" uyarısı): Altındaki `tanı:` satırları nedenini gösterir (`devices = 1`: ekran kartı bulunamadı; `Couldn't load dependency`: dosya yüklenemedi). Ekran kartı sürücüsünü güncelleyin. İşlemcide çalışırken **Hızlı** model ve 3000 ms gecikme kullanın.
- **Yanlış yere bip**: Çok kısa kökler (`a*` gibi) kullanmayın. Vosk'ta "Yalnızca listedeki kelimeleri ara" açıkken benzer sesli kelimeler yasaklı sanılabilir.
- **Yayın Görüntüsü siyah**: Oyun penceresi kapandıysa **Görüntü** sekmesinde **Yenile**'ye basıp kaynağı yeniden seçin. Oyun tam ekran (exclusive) modundaysa kenarlıksız pencereye geçin.
- **Live Studio Yayın Görüntüsü'nü siyah gösteriyor**: Pencere simge durumunda olabilir; geri açın. Sorun sürerse pencereyi ikinci monitöre ya da oyunun önüne alın.
- **Oyun sesi yok**: **Oyun sesi** ayarını oyunu duyduğunuz cihaza getirin. Program o cihazda çalan **her sesi** (Discord, müzik vb.) yayına alır.
- **Oyun takılıyor**: **FPS**'i 30'a, **Çözünürlük**'ü 720p'ye düşürün; Whisper modelini **Hızlı** yapın.

## Geliştirme

.NET 8 SDK gerekir.

```bash
dotnet test tests/YayinSansuru.Tests
dotnet publish src/YayinSansuru -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
```

`dist` klasörü exe'yle birlikte `runtimes/` (Whisper'ın yerel dosyaları) içerir; ikisi birlikte dağıtılır.

- `src/YayinSansuru.Core`: platformdan bağımsız mantık (gecikme tamponu, sansür, süzgeç, kelime listesi, ayarlar, kare zamanlaması, Whisper kayan penceresi). Linux'ta da test edilir.
- `src/YayinSansuru`: Windows uygulaması (NAudio, Whisper.net + Vulkan, Vosk, Windows.Graphics.Capture, Direct3D 11, WinForms).
- `YayinSansuru.exe --whisper-selftest <model.bin> <ses.wav>`: Whisper'ın yüklendiğini ve sesi yazıya döktüğünü sınar (sonuç `selftest.txt`).

Her `main` ve `ccr-*` push'unda GitHub Actions Windows'ta testleri çalıştırır, exe'yi derler, Whisper'ı `tests/data/tr-ornek.wav` ile sınar ve zip'i yükler; `v*` etiketi atılınca Releases'a koyar.
