# Kurulum sihirbazı, izin verilen kelimeler, otomatik güncelleme — tasarım

Onay: kullanıcı 2026-12-03 ("onaylıyorum başla").

## Amaç
Yeni kullanıcı programı yardımsız kurabilsin; masum kelimeler bip'lenmesin; yeni sürümler elle zip indirmeden gelsin.

## Yaklaşımlar
- İzin listesi: (a) ayrı kutu + `izinli_kelimeler.txt` — **seçildi**, yayıncı için anlaşılır; (b) aynı dosyada `!kelime` — tek dosya ama gizli sözdizimi.
- Güncelleme: (a) çalışan exe'yi yeniden adlandırıp yerine yenisini koy; (b) program kapanınca dosyaları kopyalayan yardımcı betik — **seçildi**: Whisper'ın yüklü yerel dosyaları (runtimes/) da kilitli olabilir; kapandıktan sonra kopyalamak hepsini kapsar.
- Sihirbaz: (a) ayrı pencere, kendi denetimleri, sonuçları ana formdaki ayarlara yazar — **seçildi**; (b) ana pencerede sayfa — denetimler tek ebeveynli olduğu için ikinci kopya gerekirdi, aynı iş.

## Tasarım
### İzin verilen kelimeler (Core)
- `WordList(lines, allowLines)`: izin listesindeki tam kelime veya `kök*` ile eşleşen kelime `Matches` = false. `MatchLength` aynı kurala uyar.
- `AppConfig.AllowFile = "izinli_kelimeler.txt"`. `WordList.FromFiles(words, allow)`; dosya yoksa boş.
- UI: Yasaklı Kelimeler sayfası iki sütun: sol yasaklı, sağ izinli; Kaydet ikisini yazar.

### Otomatik güncelleme
- Core `UpdateCheck`: `IsNewer(current, tag)` (`v1.2.0` > `1.1.0`), GitHub `releases/latest` JSON'undan tag + `JourCensored.zip` adresini ayıklar.
- App `Updater`: açılıştan 5 sn sonra arka planda kontrol (5 sn zaman aşımı, hata sessiz). Yeni sürüm → Ana Sayfa üstünde şerit "Sürüm X hazır — Güncelle". Ayar: "Açılışta güncellemeyi denetle" (varsayılan açık).
- Güncelle (yalnız durmuşken): zip `%TEMP%\JourCensoredUpdate\` içine indirilir ve açılır; `config.json`, `yasakli_kelimeler.txt`, `izinli_kelimeler.txt`, `models/` dokunulmaz (zipte zaten yok). Yardımcı `update.cmd`: PID kapanana kadar bekler, `robocopy` ile dosyaları kopyalar, exe'yi yeniden başlatır. Program kapanır.

### Kurulum sihirbazı
- `SetupWizard : Form`, koyu tema, 6 adım, Geri/İleri/Bitir, adım göstergesi.
- Ana forma bir arayüz üzerinden erişir (cihaz listeleri, model indirme, kaynak listesi, hazır liste ekleme, ayar uygula/kaydet, test bip).
- `config.json` yoksa ilk açılışta açılır; Ana Sayfa (Hazırlık kartı) ve Ayarlar'da "Kurulum sihirbazı" düğmesi.

## Kapsam dışı
İmzalı güncelleme doğrulaması (zip yalnızca bu deponun Releases'inden, HTTPS ile), sürüm notu gösterimi, eski sürüme dönme.

## Kurucuya kalan
Sihirbaz görsel düzeni; güncelleme şeridinin yeri.
