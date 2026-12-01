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

1. **Python 3.12**: https://www.python.org/downloads/ (kurulumda **"Add python.exe to PATH"** işaretleyin)
2. **VB-Audio Virtual Cable**: https://vb-audio.com/Cable/ (kurduktan sonra bilgisayarı yeniden başlatın)
3. **OBS Studio**: https://obsproject.com/
4. OBS eklentisi **Dynamic Delay** (Exeldro): https://obsproject.com/forum/resources/dynamic-delay.1035/

## Kurulum

1. Repoyu indirin (GitHub'da **Code → Download ZIP**) ve bir klasöre çıkarın.
2. **`kurulum.bat`** dosyasına çift tıklayın. Gerekli paketleri ve Türkçe modeli (~35 MB) indirir.
3. **`yasakli_kelimeler.txt`** dosyasını açıp kelimelerinizi yazın:
   ```
   kelime      <- yalnızca bu kelime
   kelime*     <- bu kökle başlayan her şey (kelimeler, kelimeyi, kelimeci...)
   ```
   Türkçede kelimeler ek aldığı için kökün sonuna `*` koymanız önerilir.
4. **`cihazlar.bat`** ile ses cihazlarınızın adlarını görün.
5. **`baslat.bat`**'ı bir kez çalıştırıp kapatın. `config.json` oluşur. Gerekirse düzenleyin:

| Ayar | Anlamı |
|---|---|
| `delay_ms` | Gecikme (ms). **OBS'teki görüntü gecikmesiyle aynı olmalı.** |
| `mic_device` | Mikrofonunuzun adının bir parçası. Boş = Windows varsayılanı |
| `game_device` | Oyun sesini duyduğunuz kulaklık/hoparlör. Boş = varsayılan |
| `output_device` | `CABLE Input` (değiştirmeyin) |
| `game_audio` | Oyun sesini de geciktir (`true`) |
| `mic_volume`, `game_volume` | Ses seviyeleri (1.0 = olduğu gibi) |
| `beep_hz`, `beep_volume` | Bip sesinin tonu ve yüksekliği |
| `pad_ms` | Kelimenin öncesine/sonrasına eklenen bip payı |
| `grammar_mode` | `true`: yalnızca listedeki kelimeleri arar (daha isabetli, önerilen) |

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
2. `baslat.bat`'ı çalıştırın (pencere açık kalsın). Algılanan kelimeler ekranda `[BİP]` olarak görünür.
3. TikTok LIVE Studio'da yayını başlatın.

## Senkron testi

Yayından önce Live Studio önizlemesinde (veya OBS'te kayıt alarak) ekrana bakarak elinizi çırpın ya da oyunda ateş edin:
- Ses görüntüden **önce** geliyorsa: OBS gecikmesini azaltın veya `delay_ms`'yi artırın.
- Ses görüntüden **sonra** geliyorsa: tersi.

Sanal kamera ve sanal kablonun kendi küçük gecikmeleri olduğu için 50–150 ms'lik ince ayar gerekebilir.

## Sorun giderme

- **`!! GEÇ KALINDI` uyarısı**: Kelime algılandı ama yayına çıkmıştı. `delay_ms`'yi (ve OBS gecikmesini) artırın, ör. 2000.
- **Kelime hiç yakalanmıyor**: `baslat.bat --kontrol` çalıştırın. Modelin sözlüğünde olmayan kelimeler listelenir. Bunların farklı yazılışlarını veya köklerini (`*` ile) ekleyin.
- **Yanlış yere bip**: `grammar_mode` açıkken benzer sesli kelimeler bazen yasaklı sanılabilir. Listeyi daraltın ya da çok kısa kökler (`a*` gibi) kullanmayın.
- **Oyun sesi yok**: `game_device`'ı oyun sesini duyduğunuz cihaza ayarlayın. Program o cihazda çalan **her sesi** (Discord, müzik vb.) yayına alır.

## Geliştirme

```bash
pip install numpy pytest
python -m pytest
```
