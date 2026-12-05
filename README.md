# Jour Censored — TikTok LIVE Küfür Sansürü (Windows)

**Türkçe** | [English](README.en.md)

TikTok LIVE Studio ile yayın yaparken mikrofonda yasaklı bir kelime söylediğinizde onu **yayına çıkmadan bip sesiyle** kapatır. Oyun görüntüsü, oyun sesi ve sesiniz yayında **senkron** kalır. **OBS gerekmez.**

## Nasıl çalışır?

Bir kelimeyi yayına çıkmadan kapatmak için program onu önce duyup tanımalı. Bu yüzden ses **ve görüntü** yayına sabit bir gecikmeyle (önerilen **2 sn**) gider:

```
Oyun penceresi ─> yakala ─> ekran kartında 2 sn bekletme ─> "Yayın Görüntüsü" penceresi ─> Live Studio: Pencere yakalama
Mikrofon ──┬─> Konuşma tanıma (Whisper ya da EVREN) ──> "yasaklı kelime!" ─┐
           └─> 2 sn bekletme ─────────────────────────> BİP ───────────────┤
Oyun sesi ───> 2 sn bekletme ──────────────────────────────────────────────┴─> CABLE Input ─> Live Studio: mikrofon = CABLE Output
```

- Görüntü kareleri **ekran kartında** bekletilir; işlemciye kopyalanmaz, oyunun FPS'i neredeyse etkilenmez.
- Konuşma tanıma için üç motor var (**Sansür → Tanıma motoru**):
  - **Whisper** (önerilen): bilgisayarda çalışır, Türkçe küfürleri tanır. **Ekran kartında** (NVIDIA, AMD, Intel; Vulkan ile, ek kurulum gerekmez) ya da işlemcide çalışır. Ses internete gönderilmez.
  - **EVREN bulut**: ses EVREN'deki `qwen3-asr-1.7b` modeline gönderilir. Ekran kartını kullanmaz, oyunun fps'i etkilenmez. API anahtarı ister ve kredi harcar ([aşağıda](#evren-bulut)).
  - **Vosk**: çok hafif ama küfürlerin çoğunu bilmez.

## Gerekenler (ücretsiz)

1. **Windows 10 (2004 veya üstü) ya da Windows 11**
2. **VB-Audio Virtual Cable**: https://vb-audio.com/Cable/ (kurduktan sonra bilgisayarı yeniden başlatın)

Başka hiçbir şey gerekmez (Python, .NET veya OBS kurulumu yok). Ekran kartı sürücünüz güncel olsun.

## Kurulum

1. GitHub'da **Releases** bölümünden `JourCensored.zip`'i (ya da **Actions → Windows exe** → en son başarılı çalışma → **Artifacts → JourCensored**) indirin. Zip'in **tamamını** kendi oluşturacağınız bir klasöre açın, ör. `C:\JourCensored`. `runtimes` klasörü exe'nin yanında kalmalı (Whisper onu kullanır).
2. `JourCensored.exe`'yi açın. Windows "bilinmeyen yayıncı" uyarısı verirse **Ek bilgi → Yine de çalıştır**.
   İlk açılışta **Kurulum sihirbazı** açılır ve aşağıdaki adımları sırayla yaptırır (VB-Cable, ses, Whisper modeli, görüntü, kelimeler, Live Studio). Sonradan **Ana Sayfa → Hazırlık → Kurulum sihirbazı** ya da **Ayarlar** sayfasından yeniden açabilirsiniz. Aşağıdaki adımlar elle ayar içindir.
3. **Sansür** sayfası (sol menü):
   - **Tanıma motoru**: Whisper (ya da [EVREN bulut](#evren-bulut)).
   - **Whisper modeli** (küçükten büyüğe: hız azalır, isabet artar):
     - En hızlı (~31 MB), Hızlı (~57 MB): ekran kartı yoksa.
     - Dengeli (~181 MB).
     - İyi (~514 MB), **Çok iyi (~547 MB; ekran kartıyla önerilen)**, Çok iyi yüksek hassasiyet (~834 MB).
     - En isabetli (~1 GB; güçlü ekran kartı, yavaş).
     Ekran kartında Whisper ayrıca tam bağlam, 4 sn pencere ve beam search kullanır (daha isabetli).
   - **Ekran kartını kullan** açık.
   - **Whisper modelini indir** (bir kez).
4. **Ses** sayfası:
   - **Mikrofon**: kendi mikrofonunuz.
   - **Oyun sesi**: oyunu duyduğunuz kulaklık/hoparlör.
   - **Çıkış**: **CABLE Input**.
   - **Gecikme**: **2000 ms** ile başlayın (Whisper işlemcideyse 3000). Program başlayınca tanıma hızını (Whisper ya da EVREN) ölçer. **Ana Sayfa**'daki **Tanıma hızı** kartı çalışan motoru, ms değerini ve önerilen en düşük gecikmeyi gösterir; gecikme daha azsa uyarır.
5. **Görüntü** sayfası:
   - **Kaynak**:
     - **Pencere: …** — oyun penceresi (kenarlıksız pencere modunda en iyisi).
     - **Ekranın tamamı N — tam ekran oyunlar dahil** — monitörün tamamı; tam ekran oyunları da yakalar. Oyuna kod enjekte etmez (hile korumalı oyunlarda ban riski yok). Yayın Görüntüsü'nü **gizleyin** (aşağıda) ya da başka monitöre koyun. (Eski "Oyun yakalama" seçeneği bazı ekran kartı sürücülerinde programı çökerttiği için kaldırıldı; seçili olanlar otomatik buna geçer.)
     Listede yoksa **Yenile**. Yayın sürerken de değiştirilebilir; yeni kaynak gecikme süresi kadar sonra yayına geçer.
   - **FPS**: 15–60 arası. Yayın için 30 genelde yeterli; 60 daha akıcı ama iki kat ekran kartı belleği ister. Tahmini bellek altında yazar.
   - **Çözünürlük**: 1080p (önerilen), 720p veya kaynak boyutu.
6. **Yasaklı Kelimeler** sayfası: **Hazır Türkçe küfür listesini ekle**'ye basın, sonra kendi kelimelerinizi ekleyin (yazdıkça kaydedilir):
   ```
   kelime      <- yalnızca bu kelime
   kelime*     <- bu kökle başlayan her şey (kelimeler, kelimeyi, kelimeci...)
   ```
   Türkçede kelimeler ek aldığı için kökün sonuna `*` koymanız önerilir. Masum kelimelerle başlayan köklere dikkat: `göt*` "götür"ü, `am*` "ama"yı da yakalar; hazır liste bu yüzden onları tek tek yazar. Ya da masum kelimeyi sağdaki **İzin verilen** kutusuna yazın (ör. `götür*`): oraya yazılan kelime yasaklı listeye takılsa da bip'lenmez (`izinli_kelimeler.txt`).
7. **▶ Başlat**. **Yayın Görüntüsü** penceresi açılır. **Ana Sayfa** canlı durumu (mikrofon, bip sayısı, fps, tanıma hızı), **Hazırlık** listesini (eksik bir şey varsa tıklayınca ilgili sayfa açılır) ve **Son olaylar**ı gösterir. **Hızlı ayarlar**'dan gecikme, sansür sesi, tanıma motoru, Whisper modeli ve görüntü kaynağı değiştirilebilir. Algılanan kelimeler kırmızı `[BİP]` satırları olarak görünür; tüm ayrıntı **Kayıt** sayfasındadır.

Ayarlar `config.json`, kelimeler `yasakli_kelimeler.txt` olarak exe'nin yanına kaydedilir. Modeller `models` klasörüne iner. Kaydet düğmesi yoktur: her ayar değişince otomatik kaydedilir ve yayın sürüyorsa hemen uygulanır. Gecikme, ses seviyeleri, sansür sesi, görüntü kaynağı/kayması, imleç, kısayollar, yayına giden uygulamalar ve kelime listesi yayın durmadan değişir. Cihaz, tanıma motoru/modeli, ekran kartı, fps, çözünürlük ya da hoparlör sansürü değişirse program yayını kendisi yeniden başlatır (birkaç saniye sessizlik; Kayıt'ta nedeni yazar). Durdur → Başlat yapmanız gerekmez.

### EVREN bulut

Oyun ekran kartını sonuna kadar kullanıyorsa ya da Whisper fps düşürüyorsa tanımayı buluta verin:

1. **Sansür → Tanıma motoru → EVREN bulut**.
2. **EVREN API anahtarı** kutusuna anahtarınızı yapıştırıp Enter'a basın (ya da kutudan çıkın); otomatik kaydedilir. Anahtar yalnız bu Windows kullanıcısı için şifreli (DPAPI) saklanır ve bir daha gösterilmez. Anahtarınızı kimseyle paylaşmayın; sohbete, GitHub'a veya ekran görüntüsüne koymayın.
3. **Yedek Whisper modeli**ni indirin (önerilir). EVREN'e ulaşılamazsa (internet, kredi bitti, anahtar geçersiz) mikrofon kısa süre susturulur ve yayın durmadan yerel Whisper'a geçilir. **Tanıma hızı** kartında turuncu **Whisper (yedek)** yazar. Hoparlör sansürü de aynı şekilde Whisper'a geçer. İnternet/kredi düzelince üst çubukta beliren **EVREN'e dön** düğmesine (ya da Ayarlar'da atanan kısayola) basın; yayın durmaz, EVREN'e ulaşılamazsa Whisper'la devam edilir. Yedek model yoksa mikrofon güvenlik için susturulur.

- Ses 2,5 sn'lik parçalar halinde saniyede bir gönderilir. Sessiz anlar gönderilmez. Bir istek genelde 0,5–0,9 sn sürer; 2000 ms gecikme yeterlidir.
- Ücret ses dakikası başınadır (0,011342 kredi/dk; hafta içi 09–18 arası 2 katı). Sürekli konuşulan bir yayın saati en fazla ~1,7 kredi tutar. Kayıt'ta 10 dakikada bir gönderilen süre, tahmini kredi ve kalan kredi yazar.
- Model kelime zamanı vermediği için zaman sesten tahmin edilir; bip'e kelimenin önüne ve arkasına 0,3 sn ek pay eklenir.

### Spotify'ı yayından çıkarma

**Ses → Yayına giden uygulamalar**: listede oyun sesi cihazında o an ses çalan uygulamalar görünür (yoksa uygulamayı açıp **Yenile**). İşaretli olanların sesi yayına gider; işareti kaldırılanlar (varsayılan: Spotify) kulaklıkta duyulur ama yayına ve hoparlör sansürüne gitmez (telifli müzik yüzünden TikTok yayını susturmasın). Program oyun sesi cihazında ses çalan uygulamaları tek tek yakalar; yeni açılan uygulama 1 sn içinde yayına eklenir, Kayıt'ta `Yayına eklendi: ...` yazar. Windows 11 gerekir; Windows 10'da ya da çalışmazsa oyun sesi cihazının tamamı yayına gider (Kayıt'ta yazar). Yayın sürerken işaret değiştirilirse 1 sn içinde uygulanır (yayın bütün işaretler açıkken başladıysa program yayını kendisi yeniden başlatır). Hariç tutulan uygulamayı başlatan ve kendisi de ses çalan program (ör. Steam, başlatıcı) onunla birlikte yakalanacağı için yayına alınmaz; Kayıt'ta `Not: ... yayına alınmıyor` yazar. Bütün işaretler açıkken eski davranış (cihazın tamamı) kullanılır. Windows bildirim sesleri de bu modda yayına gitmez.

### Hoparlör sesini sansürleme

**Sansür → Hoparlör sesini de sansürle** açılınca hoparlörden gelen konuşmalar (Discord'daki arkadaşlar, oyun diyalogları, şarkı sözleri) da tanınır ve yayında bip'lenir; siz normal duyarsınız. **Ses → Oyun sesi** açık olmalı. Mikrofonla aynı motorla ikinci bir tanıyıcı çalışır: Whisper'da ekran kartı yükü, EVREN'de kredi yaklaşık iki katına çıkar. Müzik ve efektlerin arasında isabet düşer, yanlış bip olabilir. **Hoparlör sansürü kapsamı → Yalnız Discord** seçilirse tanıyıcı yalnız Discord'u dinler ve bip yalnız Discord sesine uygulanır: oyun sesi kesilmez, müzik/efektte yanlış bip olmaz, yük ve kredi düşer (Windows 11). Kayıt'ta bu tanıyıcının satırları `[Hoparlör]`, bip'leri `[BİP] (hoparlör)` diye görünür.

### Vosk (eski, hafif motor)

**Sansür → Tanıma motoru → Vosk** seçilebilir (**Ayarlar → Modeli indir**, ~35 MB). Çok hafiftir ama Türkçe modelinin sözlüğünde yaygın küfürlerin çoğu (orospu, piç, amına, sikerim, yarrak, ibne...) **yoktur**; bunları duysa da tanıyamaz. Yalnızca Whisper'ı kaldıramayan ve EVREN kullanmayan bilgisayarlar için.

### Oyun ayarı

En akıcısı oyunu **kenarlıksız pencere** (borderless / windowed fullscreen) modunda çalıştırmaktır. Tam ekran (exclusive fullscreen) oyun pencere olarak görüntü vermezse program oyunun monitörünü otomatik yakalar (Kayıt'ta yazar). Oyundan alt-tab ile çıkınca görüntü son karede durur; masaüstü yayına gitmez. Çift monitörde Yayın Görüntüsü'nü oyunun olmadığı monitörde tutun.

## TikTok LIVE Studio ayarı

1. **Kaynak ekle → Pencere yakalama** → **Yayın Görüntüsü**. Ekranı kaplayacak şekilde büyütün.
2. **Mikrofon** olarak **CABLE Output (VB-Audio Virtual Cable)** seçin.
3. Live Studio'nun **oyun sesi / masaüstü sesi / sistem sesi** yakalamasını **kapatın**. Yoksa oyun sesi iki kez (biri gecikmesiz) gider.
4. Live Studio'da başka bir **oyun yakalama, ekran yakalama veya gerçek mikrofon** kaynağı **olmamalı**. Olursa sansürsüz ses ya da gecikmesiz görüntü yayına sızar.

**Yayın Görüntüsü** penceresi açık kalmalıdır: oyunun arkasında kalabilir ama **simge durumuna küçültülemez** (küçültülürse program onu geri açar). Ekranda görmek istemiyorsanız üst çubuktaki **Görüntüyü gizle** düğmesi (ya da kısayolu) pencereyi en sağdaki monitörün kenarına itip bütün pencerelerin arkasına gönderir (yalnızca 1 piksel ekranda kalır; tamamen dışarıda kalınca Windows onu yavaş çizip yayında fps düşüyordu); pencere açık kalır ve Live Studio yakalamaya devam etmelidir. **Görüntüyü göster** geri getirir. İkinci monitörünüz varsa pencereyi oraya koymak en rahatıdır. Pencerenin yeri bir sonraki açılışta hatırlanır.

Pencere ekrana sığacak boyutta açılır. Live Studio pencereyi göründüğü boyutta yakalar; pencere ne kadar büyükse yayın o kadar net olur, ikinci monitörde tam boyuta büyütebilirsiniz.

## Yayın sırası

1. Oyunu açın.
2. `JourCensored.exe` → **▶ Başlat**.
3. TikTok LIVE Studio'da yayını başlatın.

## Güncelleme

Program açılışta GitHub'da yeni sürüm olup olmadığına bakar (**Ayarlar**'dan kapatılabilir). Varsa **Ana Sayfa**'da şerit çıkar; sansür dururken **Güncelle**'ye basın: yeni sürüm indirilir, program kapanıp yeniden açılır. Ayarlarınız, kelime listeleriniz ve indirilmiş modeller korunur.

## Yayın sırasında

- **Kısayollar** (**Kısayollar** sayfası → **Ata**'ya basıp tuşa basın; Ctrl/Alt/Shift kombinasyonları, **fare yan tuşları (Mouse4/Mouse5)** ve Ş/Ğ/Ü/Ö/Ç/İ gibi tuşlar olabilir). Oyun açıkken de çalışır, tuşu oyundan almaz; Shift/Ctrl basılıyken (koşarken/eğilirken) de çalışır, Win tuşu basılıyken çalışmaz. Tek harf/rakam atarsanız yazı yazarken de tetiklenir (program uyarır):
  - **Mikrofonu sustur / aç** (varsayılan F9): ses gecikmeyle gittiği için, ağzınızdan bir şey kaçtıktan sonra gecikme süresi içinde basarsanız o da yayına çıkmaz.
  - **Basılı tutunca sustur**: tuş basılıyken söyledikleriniz yayına çıkmaz.
  - **Basılı tutunca bip**: tuş basılıyken söyledikleriniz bip'lenir (elle sansür).
  - **Başlat / Durdur**, **Test bip**, **Yayın Görüntüsü gizle / göster**.
- **Test bip**: o an söylediğinizi sansürler; 1,5 sn sonra yayında bip duyulmalıdır. Zinciri yayından önce denemek için kullanın.
- **Sansür sesi** (**Sansür** sayfası): bip, sessizlik veya kendi WAV dosyanız.
- Pencereyi kapatınca program **sistem tepsisinde** çalışmaya devam eder (**Ayarlar** sayfasından kapatılabilir). **Windows açılınca çalıştır** ve **açılınca sansürü otomatik başlat** seçenekleri de oradadır.

## Senkron testi

Yayından önce Live Studio önizlemesinde ekrana bakarak elinizi çırpın ya da oyunda ateş edin:
- Ses görüntüden **önce** geliyorsa: **Görüntü → Görüntü ince ayarı**'nı azaltın.
- Ses görüntüden **sonra** geliyorsa: artırın.

Sanal kablonun ve Live Studio'nun kendi küçük gecikmeleri yüzünden 50–150 ms'lik ince ayar gerekebilir.

## Sorun giderme

- **Görüntü yalnız fare oynayınca akıcı**: Oyun ekranı kaplayınca Windows ekranı çizmeyi bırakır (özellikle yüksek Hz monitörlerde). **Görüntü → Akıcı yakalama** açık olmalı (varsayılan açık): her monitörün köşesine görünmez 1 piksel koyup Windows'u çizmeye zorlar.
- **Program kapandı / çöktü**: Whisper ayrı bir işlemde çalışır; ekran kartı sürücüsü veya Whisper çökerse program kapanmaz. Mikrofon güvenlik için kısa süre susturulur, Whisper yeniden başlar (ekran kartında üst üste çökerse işlemciye geçer) ve Kayıt'ta `Whisper işlemi beklenmedik şekilde kapandı` yazar. Program yine de kapanırsa bir sonraki açılışta nedenini (Windows'un kaydıyla birlikte) Kayıt sayfasında gösterir. **Kayıt → Kayıt klasörünü aç**'taki `jourcensored.log` ve `cokme-*.txt` dosyalarını gönderin.
- **`!! GEÇ KALINDI` / `!! KISMEN GEÇ` uyarısı**: Kelime (ya da başı) yayına çıktıktan sonra yakalandı. Gecikmeyi **Tanıma hızı** kartında yazan önerilen değere çıkarın veya daha hızlı Whisper modeli seçin.
- **EVREN durdu / Whisper (yedek) çalışıyor**: Kayıt'taki `UYARI: EVREN durdu (...)` satırı nedenini yazar (anahtar geçersiz, kredi bitti, art arda 3 kez ulaşılamadı). İnterneti ve kredinizi kontrol edip **EVREN'e dön** düğmesine basın. EVREN seçiliyken Whisper yalnız bu durumda çalışır; geçişteki birkaç saniye dışında ikisi aynı anda çalışmaz.
- **Kelime yakalanmıyor**: **Sansür → Duyulan konuşmayı Kayıt'a yaz**'ı açıp Başlat'a basın. Kayıt'ta `Duyulan: ...` satırları Whisper'ın ne duyduğunu gösterir (listede olanlar `[köşeli]`). Kelime farklı yazılıyorsa o yazılışı ya da kökünü (`*` ile) listeye ekleyin. Net ve normal hızda konuşmak isabeti artırır.
- **Whisper ekran kartında başlamıyor** (Kayıt'ta "işlemcide çalışıyor" uyarısı): Altındaki `tanı:` satırları nedenini gösterir (`devices = 1`: ekran kartı bulunamadı; `Couldn't load dependency`: dosya yüklenemedi). Ekran kartı sürücüsünü güncelleyin. İşlemcide çalışırken **Hızlı** model ve 3000 ms gecikme kullanın.
- **Yanlış yere bip**: Çok kısa kökler (`a*` gibi) kullanmayın. Vosk'ta "Yalnızca listedeki kelimeleri ara" açıkken benzer sesli kelimeler yasaklı sanılabilir.
- **Yayın Görüntüsü siyah**: Oyun penceresi kapandıysa **Görüntü** sayfasında **Yenile**'ye basıp kaynağı yeniden seçin. Oyun tam ekran (exclusive) modundaysa kenarlıksız pencereye geçin.
- **Live Studio Yayın Görüntüsü'nü siyah gösteriyor**: Pencere simge durumunda olabilir; geri açın. Sorun sürerse pencereyi ikinci monitöre ya da oyunun önüne alın.
- **Oyun sesi yok**: **Oyun sesi** ayarını oyunu duyduğunuz cihaza getirin. Program o cihazda çalan **her sesi** (Discord, müzik vb.) yayına alır.
- **Oyun takılıyor / fps düşüyor**: **FPS**'i 30'a, **Çözünürlük**'ü 720p'ye düşürün; Whisper modelini küçültün ya da **EVREN bulut**'a geçin (ekran kartını hiç kullanmaz). Whisper ekran kartında oyundan düşük öncelikle çalışır.
- **AMD ekran kartında görüntü donuyor** (ör. RX 9070 XT): program AMD kartta Whisper'ı otomatik "uyumluluk modunda" çalıştırır (Kayıt'ta yazar). Donma sürerse **Sansür → Ekran kartını kullan**'ı kapatıp deneyin (Whisper işlemcide çalışır; daha küçük model seçin) ve Kayıt'taki `Görüntü ekran kartı:` ile `UYARI` satırlarını gönderin. Görüntü 2 sn gelmezse program yakalamayı kendiliğinden yeniden başlatır; üst üste olursa denemeler seyrekleşir (5 → 10 → 20 → 40 → 60 sn) ki oyun takılmasın. FreeSync açık monitörde kaçan kare sayısı ölçülemez (Kayıt'ta yazar). En stabili: EVREN bulut ya da **Ekran kartını kullan** kapalı.
- **Gecikme**: en fazla 15000 ms. Uzun gecikme ekran kartı belleği ister; program başlarken kartın belleğine sığmıyorsa uyarır (FPS'i veya çözünürlüğü düşürün).
- **Yayın görüntüsü takılıyor**: Yayın Görüntüsü monitör yenilemesiyle çizilir; **FPS**'i yayın hızınızla aynı yapın (TikTok genelde 30; akıcı istiyorsanız 60 ve Live Studio'da 60 fps). Tam ekran oyunda **Ekranın tamamı** kaynağını deneyin. Whisper ekran kartını oyun ve Yayın Görüntüsü ile paylaşır: en büyük model orta seviye kartta fps'i oynatabilir, **Dengeli** modeli deneyin. Ana Sayfa'daki fps kartı sebebi yazar: *oyun az kare veriyor* (oyunun kendi fps'i düşük) ya da *ekran kartı yetişmiyor* (modeli küçültün veya **Ekran kartını kullan**'ı kapatın). Yayın Görüntüsü penceresini oyunla aynı monitörde değil, ikinci monitörde tutmak da yardımcı olur. Whisper ekran kartında ilk ölçümden sonra kendi hızına göre seyrek dinler (büyük modelde ~1 sn'de bir) ve kartın en az yarısını oyuna bırakır; Kayıt'ta "Whisper 1,0 sn'de bir dinliyor" satırı görünür.

## Geliştirme

.NET 8 SDK gerekir.

```bash
dotnet test tests/JourCensored.Tests
dotnet publish src/JourCensored -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
```

`dist` klasörü exe'yle birlikte `runtimes/` (Whisper'ın yerel dosyaları) içerir; ikisi birlikte dağıtılır.

Klasör yapısı:

```
JourCensored.sln
src/
  JourCensored.Core/      platformdan bağımsız mantık; Linux'ta da test edilir
    Audio/                gecikme tamponu, sansür, süzgeç, PCM dönüşümü, WAV okuma, panik tuşu
    Config/               ayarlar (config.json)
    Hotkeys/              kısayol çözümleme ve eşleme
    Update/               sürüm denetimi
    Video/                kare zamanlaması, ekran kartı belleği, monitör/pencere seçimi
    Vosk/                 Vosk modeli ve gramer yardımcıları
    Whisper/              kayan pencere, kelime zamanları (metinden tahmin dahil), WAV kodlama, hız ölçümü, Whisper işlemi protokolü
    Words/                yasaklı/izinli kelime listesi
  JourCensored/           Windows uygulaması (NAudio, Whisper.net + Vulkan, Vosk, EVREN HTTP, Windows.Graphics.Capture, Direct3D 11, WinForms)
    Audio/                ses yakalama, Whisper/Vosk/EVREN tanıyıcıları, ayrı Whisper işlemi, anahtar şifreleme
    Video/                yakalama, gecikmeli görüntü ve Yayın Görüntüsü penceresi
    UI/                   ana pencere (MainForm.*.cs bölümleri), sihirbaz, tema
      Controls/           özel arayüz kontrolleri
tests/
  JourCensored.Tests/     çekirdek testleri (aynı klasör düzeni)
  data/                   Whisper deneme sesi
assets/logo/              logo kaynakları
docs/                     tasarım ve plan belgeleri
```
- `JourCensored.exe --whisper-selftest <model.bin> <ses.wav>`: Whisper'ın yüklendiğini ve sesi yazıya döktüğünü sınar (sonuç `selftest.txt`).

Her `main` ve `ccr-*` push'unda GitHub Actions Windows'ta testleri çalıştırır, exe'yi derler, Whisper'ı `tests/data/tr-ornek.wav` ile sınar ve zip'i yükler; `v*` etiketi atılınca Releases'a koyar.
