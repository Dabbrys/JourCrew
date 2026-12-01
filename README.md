# claude — TikTok LIVE Küfür Sansürü (Windows)

TikTok LIVE Studio ile yayın yaparken mikrofonda yasaklı bir kelime söylediğinizde onu **yayına çıkmadan bip sesiyle** kapatır. Oyun görüntüsü, oyun sesi ve sesiniz yayında **senkron** kalır.

## Nasıl çalışır?

Bir kelimeyi yayına çıkmadan kapatmak için program onu önce duyup tanımalı. Bu yüzden her şey yayına sabit bir gecikmeyle (varsayılan **1,5 sn**) gider:

```
Mikrofon ──┬─> Konuşma tanıma (Vosk, internetsiz) ─> "yasaklı kelime!" ─┐
           └─> 1,5 sn bekletme ─────────────────────> BİP ──────────────┤
Oyun sesi ───> 1,5 sn bekletme ─────────────────────────────────────────┼─> CABLE Input ─> TikTok LIVE Studio (mikrofon: CABLE Output)
Oyun görüntüsü ─> OBS (1,5 sn gecikme filtresi) ─> OBS Sanal Kamera ─────────────────────> TikTok LIVE Studio (kamera kaynağı)
```

- **Ses** (mikrofon + oyun sesi) bu programda geciktirilir ve sansürlenir.
- **Görüntü** OBS'te aynı süre geciktirilir.
- Konuşma tanıma **işlemcide (CPU)** çalışır. **AMD ve NVIDIA** kartlarda aynı şekilde çalışır, ekran kartı gerekmez. Ses internete gönderilmez.

## Gerekenler (hepsi ücretsiz)

1. **VB-Audio Virtual Cable**: https://vb-audio.com/Cable/ (kurduktan sonra bilgisayarı yeniden başlatın)
2. **OBS Studio**: https://obsproject.com/
3. OBS eklentisi **Dynamic Delay** (Exeldro): https://obsproject.com/forum/resources/dynamic-delay.1035/

Python gerekmez; program tek bir `.exe` dosyasıdır.

## Kurulum

1. GitHub'da repoda **Actions → Windows exe** → en son başarılı çalışmaya girin. En alttaki **Artifacts** bölümünden **YayinSansuru**'yu indirin. ZIP'in içindeki `YayinSansuru.exe`'yi kendi oluşturacağınız bir klasöre koyun, ör. `C:\YayinSansuru`. (Sürüm yayımlandıysa **Releases** bölümünden de indirebilirsiniz.)
2. `YayinSansuru.exe`'yi açın. Windows "bilinmeyen yayıncı" uyarısı verirse **Ek bilgi → Yine de çalıştır**'a tıklayın.
3. **Ayarlar** sekmesi:
   - **Modeli indir**'e tıklayın (bir kez, ~35 MB).
   - **Mikrofon**: kendi mikrofonunuz.
   - **Oyun sesi**: oyunu duyduğunuz kulaklık/hoparlör.
   - **Çıkış**: **CABLE Input**.
   - **Gecikme**: 1500 ms ile başlayın. OBS'teki görüntü gecikmesiyle aynı olmalı.
4. **Yasaklı Kelimeler** sekmesine kelimelerinizi yazıp **Kaydet**'e basın:
   ```
   kelime      <- yalnızca bu kelime
   kelime*     <- bu kökle başlayan her şey (kelimeler, kelimeyi, kelimeci...)
   ```
   Türkçede kelimeler ek aldığı için kökün sonuna `*` koymanız önerilir. **Model sözlüğünde kontrol et** düğmesi, modelin tanıyamayacağı kelimeleri gösterir.
5. **▶ Başlat**. Algılanan kelimeler **Kayıt** sekmesinde kırmızı `[BİP]` satırları olarak görünür.

Ayarlar `config.json`, kelimeler `yasakli_kelimeler.txt` olarak exe'nin yanına kaydedilir. Model `models` klasörüne iner.

## OBS ayarı (görüntü gecikmesi)

1. OBS → **Kaynaklar → + → Oyun Yakalama**. Oyununuzu seçin.
2. OBS'in kendi ses kaynaklarını kapatın (**Masaüstü Sesi** ve **Mikrofon** → hoparlör simgesine tıklayıp susturun). Ses bu programdan gidecek.
3. Oyun Yakalama → sağ tık → **Filtreler** → **+** → **Dynamic Delay** → gecikmeyi **1,5 sn** yapın (`delay_ms` ile aynı).
4. **Ayarlar → Video**: TikTok dikey ise taban çözünürlüğü **1080x1920**, yatay oynuyorsanız **1920x1080**.
5. Sağ alttaki **Sanal Kamerayı Başlat**'a tıklayın.

## TikTok LIVE Studio ayarı

1. **Kaynak ekle → Kamera** → **OBS Virtual Camera**. Ekranı kaplayacak şekilde büyütün.
2. **Mikrofon** olarak **CABLE Output (VB-Audio Virtual Cable)** seçin.
3. Live Studio'nun **oyun sesi / masaüstü sesi / sistem sesi** yakalamasını **kapatın**. Yoksa oyun sesi iki kez (biri gecikmesiz) gider.
4. Live Studio'da başka bir **oyun yakalama veya gerçek mikrofon** kaynağı **olmamalı**. Olursa sansürsüz ses yayına sızar.

## Yayın sırası

1. OBS'i açın, sanal kamerayı başlatın.
2. `YayinSansuru.exe`'yi açıp **▶ Başlat**'a basın (pencere açık kalsın).
3. TikTok LIVE Studio'da yayını başlatın.

## Senkron testi

Yayından önce Live Studio önizlemesinde (veya OBS'te kayıt alarak) ekrana bakarak elinizi çırpın ya da oyunda ateş edin:
- Ses görüntüden **önce** geliyorsa: OBS gecikmesini azaltın veya `delay_ms`'yi artırın.
- Ses görüntüden **sonra** geliyorsa: tersi.

Sanal kamera ve sanal kablonun kendi küçük gecikmeleri olduğu için 50–150 ms'lik ince ayar gerekebilir.

## Sorun giderme

- **`!! GEÇ KALINDI` uyarısı**: Kelime algılandı ama yayına çıkmıştı. Gecikmeyi (ve OBS gecikmesini) artırın, ör. 2000.
- **Kelime hiç yakalanmıyor**: **Model sözlüğünde kontrol et**'e basın. Modelin sözlüğünde olmayan kelimeler listelenir. Bunların farklı yazılışlarını veya köklerini (`*` ile) ekleyin.
- **Yanlış yere bip**: "Yalnızca listedeki kelimeleri ara" açıkken benzer sesli kelimeler bazen yasaklı sanılabilir. Listeyi daraltın ya da çok kısa kökler (`a*` gibi) kullanmayın.
- **Oyun sesi yok**: **Oyun sesi** ayarını oyunu duyduğunuz cihaza getirin. Program o cihazda çalan **her sesi** (Discord, müzik vb.) yayına alır.

## Geliştirme

Python ile kaynaktan çalıştırmak için: `kurulum.bat`, sonra `python YayinSansuru.py` (arayüz) veya `baslat.bat` (komut satırı). Her `main`'e push'ta GitHub Actions Windows'ta exe derler; `v*` etiketi atılınca Releases'a koyar.


```bash
pip install numpy pytest
python -m pytest
```
