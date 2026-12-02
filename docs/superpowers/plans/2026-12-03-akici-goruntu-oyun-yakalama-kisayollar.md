# Akıcı görüntü, oyun yakalama, gizlenebilir pencere, kısayollar — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:executing-plans (inline, kullanıcının önceki seçimi). Steps use checkbox (`- [ ]`) syntax.

**Goal:** Yayın görüntüsündeki takılmayı gidermek; DXGI Desktop Duplication ile oyun yakalama; Yayın Görüntüsü'nü ekran dışına gizleme; her eyleme atanabilir, oyundan tuş çalmayan kısayollar.

**Spec:** `docs/superpowers/specs/2026-12-03-akici-goruntu-oyun-yakalama-kisayollar-design.md`

## Global Constraints

- Yeni NuGet paketi yok (Vortice.DXGI/Direct3D11 zaten var).
- Kısayollar `GetAsyncKeyState` yoklamasıyla (10 ms); `RegisterHotKey` kaldırılır.
- Eski `panic_hotkey` → `hotkey_mute`'a okunur (eski ayar dosyaları bozulmaz).
- Kullanıcıya görünen metinler Türkçe.

## Review Focus

1. Kısayol değiştiricileri tam eşleşmeli: `Ctrl+M` atanmışken yalnız `M` tetiklememeli; `M` atanmışken `Ctrl+M` tetiklememeli. Test: `HotkeyMatcher_ModifiersMustMatchExactly`.
2. Basılı tutma: tuşa basılı kalındığında tek "basıldı", bırakınca tek "bırakıldı". Test: `HotkeyMatcher_HoldEmitsPressOnceThenRelease`.
3. Basılı tutunca bip gecikmeden uzun sürerse başı yayına sansürsüz çıkmamalı (basıldığı an açık uçlu aralık). Test: `Censor_OpenIntervalCoversUntilClosed`.
4. Gizlenen pencere tüm monitörlerin dışında olmalı (sol/üst monitör negatif koordinatlı olsa bile). Test: `WindowPlacement_OffScreenIsOutsideVirtualScreen`.
5. Desktop Duplication `ACCESS_LOST` sonrası yeniden kurulur; kayıt yağmuru olmaz (Windows'ta elle denenir).

### Task 1 (Core): HotkeyParser genişlemesi + Format, HotkeyMatcher, Censor açık uçlu aralık, AppConfig kısayolları, WindowPlacement — testlerle.
### Task 2 (Uygulama): HotkeyPoller, AudioEngine (basılı tutunca sustur/bip), MainForm Kısayollar bölümü ve atama.
### Task 3 (Uygulama): DelayedVideo akıcılık (waitable swapchain, Present(1), MMCSS, 3 tampon), gizle/göster, DesktopDuplication kaynağı, Görüntü sekmesi seçenekleri.
### Task 4: README, CI yeşil, son inceleme.
