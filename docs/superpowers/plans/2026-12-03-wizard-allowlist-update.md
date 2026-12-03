# Sihirbaz, izinli kelimeler, otomatik güncelleme — Uygulama Planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Kurulum sihirbazı, izin verilen kelime listesi ve GitHub Releases'ten otomatik güncelleme.

**Architecture:** Saf mantık `YayinSansuru.Core`'da (Linux'ta test edilir): WordList izin listesi, UpdateCheck sürüm/JSON. WinForms tarafı `src/YayinSansuru/UI` (SetupWizard, MainForm) ve `src/YayinSansuru/Updater.cs`.

**Tech Stack:** .NET 8, WinForms, System.Text.Json, HttpClient, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-03-wizard-allowlist-update-design.md`

## Global Constraints
- Arayüz metinleri Türkçe; koyu tema (`Theme`).
- Dosya adı: `izinli_kelimeler.txt` (exe yanında). Güncellemede `config.json`, `yasakli_kelimeler.txt`, `izinli_kelimeler.txt`, `models/` korunur.
- Güncelleme kaynağı: `https://api.github.com/repos/Dabbrys/JourCrew/releases/latest`, varlık adı `JourCensored.zip`.
- Güncelleme yalnızca sansür durmuşken.

## Review Focus
- İzin listesi kökü (`götür*`) yasak kökünü (`göt*`) yalnızca izinli kelimeler için ezmeli; `göt` hâlâ bip. (Task 1 testi)
- Bozuk/eksik release JSON'u (varlık yok, tag yok) → güncelleme yok, istisna yok. (Task 2 testi)
- `v1.10.0` > `v1.9.0` sayısal karşılaştırma; ön ek `v` ve 3/4 parçalı sürüm. (Task 2 testi)
- İnternet yok / zaman aşımı → sessiz, arayüz donmaz (arka plan görevi, 5 sn zaman aşımı).
- Sihirbaz iptal edilirse ayarlar değişmez (yalnızca Bitir uygular).

---

### Task 1: İzin verilen kelimeler (Core + UI)

**Files:** Modify `src/YayinSansuru.Core/WordList.cs`, `src/YayinSansuru.Core/AppConfig.cs`, `src/YayinSansuru/Audio/AudioEngine.cs`, `src/YayinSansuru/UI/MainForm.cs`; Test `tests/YayinSansuru.Tests/AllowListTests.cs`

**Interfaces — Produces:** `WordList(IEnumerable<string> lines, IEnumerable<string>? allow = null)`; `static WordList FromFiles(string wordsPath, string allowPath)`; `AppConfig.AllowFile` (varsayılan `"izinli_kelimeler.txt"`).

- [ ] Test: `new WordList(["göt*"], ["götür*"])`: `Matches("göt")` true, `Matches("götürdü")` false, `Matches("götten")` true; `new WordList(["ama"], ["ama"]).Matches("ama")` false; izin listesi yokken davranış aynı.
- [ ] Çalıştır, derleme hatası/başarısız gör.
- [ ] Uygula: izin listesi aynı sözdizimiyle (tam / `kök*`) ayrıştırılır; `Matches` önce izin kontrolü; `MatchLength` izinli kelimede 0.
- [ ] AudioEngine `WordList.FromFiles(cfg.WordsFile, cfg.AllowFile)`; MainForm: Yasaklı Kelimeler sayfasında sağda ikinci kutu "İzin verilen (bip yapılmaz)", Kaydet ikisini yazar.
- [ ] Testler geçer; commit.

### Task 2: Güncelleme denetimi (Core)

**Files:** Create `src/YayinSansuru.Core/UpdateCheck.cs`; Test `tests/YayinSansuru.Tests/UpdateCheckTests.cs`

**Interfaces — Produces:** `static bool UpdateCheck.IsNewer(Version current, string tag)`; `static UpdateCheck.Release? UpdateCheck.Parse(string json)`; `record Release(string Tag, Version Version, string ZipUrl)`.

- [ ] Test: `IsNewer(new(1,0,0), "v1.1.0")` true; `("v1.0.0")` false; `new(1,9,0)` vs `"v1.10.0"` true; `"bozuk"` false. `Parse` örnek JSON (tag_name `v1.2.0`, assets içinde `JourCensored.zip` browser_download_url) → değerler; varlık yoksa null; geçersiz JSON null.
- [ ] Uygula (System.Text.Json, istisna yutulur).
- [ ] Testler geçer; commit.

### Task 3: Updater + şerit (App)

**Files:** Create `src/YayinSansuru/Updater.cs`; Modify `MainForm.cs`, `AppConfig.cs` (`CheckUpdates` bool, varsayılan true, `check_updates`)

**Interfaces — Consumes:** Task 2. **Produces:** `static Task<UpdateCheck.Release?> Updater.CheckAsync(Version current)`; `static Task Updater.InstallAsync(Release r, IProgress<double> p)` (indirir, açar, `update.cmd` yazar ve başlatır; çağıran program kapanır).

- [ ] `update.cmd`: PID bekle (`tasklist` döngüsü), `robocopy <yeni> <exe klasörü> /E /XF config.json yasakli_kelimeler.txt izinli_kelimeler.txt /XD models`, exe'yi başlat.
- [ ] MainForm: açılıştan 5 sn sonra denetle (ayar açıksa); Ana Sayfa üstünde şerit "Yeni sürüm X hazır" + "Güncelle"; çalışırken "Önce Durdur" uyarısı; indirme ilerlemesi şeritte. Ayarlar'da "Açılışta güncellemeleri denetle" onay kutusu.
- [ ] Windows derlemesi geçer; commit.

### Task 4: Kurulum sihirbazı

**Files:** Create `src/YayinSansuru/UI/SetupWizard.cs`; Modify `MainForm.cs`

**Interfaces — Consumes:** MainForm'un sunduğu `IWizardHost` (cihaz listeleri, CABLE var mı, model indir, kaynak listesi, hazır liste ekle, ayarları uygula+kaydet, test bip, başlat).

- [ ] 6 adım (VB-Cable, Ses, Whisper, Görüntü, Kelimeler, Live Studio+deneme); Geri/İleri/Bitir; İptal ayarları değiştirmez.
- [ ] İlk açılış (`config.json` yoktu) → sihirbaz; Hazırlık kartı başlığı ve Ayarlar'da "Kurulum sihirbazı" düğmesi.
- [ ] CI ekran görüntüsüne sihirbaz sayfası (JC_PAGE=Sihirbaz) eklenir; derleme geçer; commit.

### Task 5: README + CI doğrulaması
- [ ] README (TR/EN): sihirbaz, izin listesi, güncelleme.
- [ ] CI geçer, ekran görüntüleri kontrol edilir.
