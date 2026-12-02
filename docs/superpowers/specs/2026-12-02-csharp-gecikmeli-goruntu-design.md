# Yayın Sansürü 2.0: C#, OBS'siz gecikmeli görüntü

## Neden

Kullanıcının asıl derdi kurulum zorluğu. Bugünkü kurulum: VB-Cable + OBS + Dynamic Delay eklentisi + OBS Sanal Kamera + iki programda ayar. Hedef: **exe + VB-Cable**, başka hiçbir şey. Ses sansür için 1,5 sn geciktiği için görüntü de aynı süre geciktirilmeli; bunu artık program kendisi yapacak.

## Hedefler

- OBS olmadan ses ve görüntü senkron, küfürler bip'li olarak TikTok LIVE Studio'ya gitsin.
- Kurulum: tek exe (Python yok) + VB-Cable. Yönetici izni ve sürücü gerekmesin.
- Oyunun FPS'ine etkisi en az olsun (kareler ekran kartında kalsın).
- Önceden konuşulan iyileştirmeler:
  1. 48→16 kHz dönüşümü süzgeçle (tanıma isabeti).
  2. Panik tuşu: mikrofonu anında sustur/aç (varsayılan F9). Ses geciktiği için basmadan önceki 1,5 sn de yayına çıkmaz.
  3. Arayüz: mikrofon seviyesi, bip sayacı, "Test bip" düğmesi.
  4. Sansür sesi: bip / sessizlik / WAV dosyası.
  5. Sistem tepsisi, Windows açılınca çalıştırma, açılınca sansürü otomatik başlatma.
  6. Kullanıcı kendi bilgisayarında denedikten sonra `v1.0.0` sürümü (Releases).

## Hedef dışı

- Yüz kamerası (kullanıcıda şu an yok). Mimari ileride eklemeye izin vermeli; şimdi yapılmayacak.
- Sanal kamera sürücüsü ve doğrudan RTMP yayını.
- Windows dışı sistemler.

## Başarısızlık sayılır (çalışsa bile)

- Oyun FPS'i fark edilir düşerse.
- Ses ile görüntü arasında gözle görülür kayma kalırsa ve ayarla düzeltilemiyorsa.
- Sansürsüz ses yayına sızabiliyorsa (ör. kurulum talimatı Live Studio'nun masaüstü sesini açık bırakıyorsa).
- Kurulum bugünkünden zor olursa.

## Yaklaşımlar

| Yaklaşım | Artı | Eksi |
|---|---|---|
| **Gecikmeli pencere (seçildi)**: program oyunu yakalar, 1,5 sn bekletip kendi penceresinde gösterir; Live Studio "Pencere yakalama" ile bu pencereyi alır | Sürücü yok, yönetici izni yok | Pencere açık kalmalı (simge durumunda olamaz) |
| Sanal kamera | Live Studio'da kamera olarak görünür | Bir kez yönetici izniyle sürücü kaydı; antivirüs riski |
| Doğrudan RTMP | Live Studio da gerekmez | Yayın anahtarı her hesapta yok; görüntü kodlama büyük iş |

**Dil: C# (.NET 8).** Kareler ekran kartında (Direct3D 11 dokuları) tutulur, işlemciye kopyalanmaz. Windows ekran yakalama API'si doğrudan kullanılır. Tek dosya exe, Python yok. Python sürümü kareleri işlemcide kopyalamak zorunda kalacağı için elendi. Rust/C++ daha yavaş geliştirilir.

## Mimari

```
Oyun penceresi ─> Windows.Graphics.Capture ─> GPU kare halkası (zaman damgalı) ─> "Yayın Görüntüsü" penceresi ─> Live Studio: Pencere yakalama
Mikrofon ──┬─> süzgeç 48→16 kHz ─> Vosk ─> sansür aralıkları
           └─> gecikme tamponu ─> sansür ─┐
Oyun sesi ───> gecikme tamponu ───────────┼─> karıştır ─> CABLE Input ─> Live Studio: mikrofon = CABLE Output
```

Ses ve görüntü aynı `delay_ms` ile gecikir. Küçük farklar için ayrıca **görüntü ince ayarı** (±300 ms) olacak.

### Projeler

- `src/YayinSansuru.Core` (net8.0, platformdan bağımsız, Linux'ta test edilir): `DelayFifo`, `Censor`, `Decimator`, `WavReader`, `WordList`, `HotkeyParser`, `Config` (JSON), `FrameSchedule` (hangi karenin gösterileceğini seçen saf mantık).
- `src/YayinSansuru` (net8.0-windows10.0.19041.0, WinForms): ses (NAudio WASAPI), tanıma (Vosk NuGet), yakalama (Windows.Graphics.Capture), çizim (Vortice.Direct3D11), arayüz, tepsi, kısayol, otomatik başlatma.
- `tests/YayinSansuru.Tests` (xUnit): Python testlerinin karşılıkları + yeni modüllerin testleri.

Python kodu silinir (git geçmişinde kalır). `config.json` ve `yasakli_kelimeler.txt` biçimleri korunur, mevcut kullanıcı dosyaları okunabilir.

### Görüntü

- Kaynak: seçilen **oyun penceresi** (varsayılan) veya **ekranın tamamı**. Ekran seçilirse, sonsuz ayna oluşmaması için "Yayın Görüntüsü" penceresi başka bir monitörde olmalı. Arayüz bunu uyarır.
- Gelen her kare GPU'da bir halkadaki dokuya kopyalanır (çözünürlük gerekirse GPU'da küçültülür). Çizim döngüsü `şimdi − gecikme`den önceki en yeni kareyi gösterir.
- Ayarlar: **FPS kullanıcı tarafından ayarlanabilir** (15–60 arası, varsayılan 30; kullanıcı isteği), çözünürlük kaynak/1080p/720p (varsayılan 1080p), imleç göster/gizle. FPS ve çözünürlük değişince arayüz tahmini ekran kartı belleğini hemen günceller.
- Bellek: 1080p, 30 fps, 1,5 sn ≈ 45 doku ≈ 370 MB ekran kartı belleği. 60 fps'te iki katı. Arayüz tahmini gösterir.
- Tam ekran (exclusive) oyunlar yakalanamayabilir. README "kenarlıksız pencere" önerir.

### Ses

Python sürümüyle aynı davranış. Oyun sesi artık her zaman programdan geçer (görüntüyle senkron kalması için). Live Studio'nun masaüstü/oyun sesi kapatılmalı.

## Kullanıcının kararları

- C# ile yeniden yazım, gecikmeli pencere yaklaşımı.
- Yüz kamerası şimdilik yok.
- Önceden konuşulan iyileştirmelerin hepsi dahil.
- FPS ayarlanabilir olmalı.
- Tasarım 2026-12-02'de onaylandı.

## Benim kararlarım (düzeltilebilir)

- Arayüz WinForms (tepsi ve kısayol hazır geliyor, ek kütüphane yok).
- Kütüphaneler: NAudio, Vosk, Vortice.Windows (hepsi MIT/Apache).
- Varsayılanlar: 30 fps (aralık 15–60), 1080p, gecikme 1500 ms, panik tuşu F9.
- Exe, .NET dahil tek dosya (~70–90 MB). Kullanıcı ayrıca .NET kurmaz.
- Sürüm etiketi kullanıcı kendi bilgisayarında denedikten sonra atılır.

## Riskler

1. **En büyük risk:** Live Studio'nun Pencere yakalaması, arkada kalan bir pencereyi yakalıyor mu? Kullanıcı ilk derlemeyle bunu dener. Yakalamıyorsa sanal kamera yaklaşımına dönülür.
2. Ses/görüntü yakalamanın gerçek testi yalnızca kullanıcının bilgisayarında yapılabilir. GitHub Actions yalnızca derleme, birim testleri ve "exe açılıyor mu" kontrolü yapar.
3. Vosk'un C# paketi eski (0.3.38). `SetPartialWords` var mı, ilk derlemede kontrol edilecek.

## Builder'a kalanlar

Sınıf ayrıntıları, çizim döngüsünün zamanlaması, arayüz yerleşimi.
