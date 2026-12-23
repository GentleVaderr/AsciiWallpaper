---
trigger: glob
globs: "**/Win32/*.cs"
description: "Win32 P/Invoke, WorkerW ve Mouse Hook bellek/güvenlik kuralları."
---
# Win32 Entegrasyon Kuralları
- `LibraryImport` veya temiz `DllImport` imzaları kullan; `IntPtr` (veya `nint`) handle'larını uygulama kapanırken (`ApplicationExit`) mutlaka serbest bırak.
- `WH_MOUSE_LL` (Global Mouse Hook) callback fonksiyonu içinde asla ağır işlem yapma; sadece koordinat kontrolü yapıp olayı asenkron kuyruğa at ve `CallNextHookEx` çağır.
- `WorkerW` bulunamazsa uygulama çökmemeli, kullanıcıya log verip güvenli moda geçmeli.

## Windows 11 24H2+ Raised Desktop & Çoklu Monitör Mimarisi (Doğrulanmış)
- **WebView2 DirectComposition & Paylaşımlı Ortam:** Windows 11 24H2+ (`Build 26100+` / `WS_EX_NOREDIRECTIONBITMAP`) altında masaüstü ikonlarının arkasında güvenilir çizim için DirectComposition tabanlı `WebView2` kullanılır. RAM tüketimini minimumda tutmak için tüm monitör formları tek bir paylaşımlı `CoreWebView2Environment` örneğini kullanır.
- **Çoklu Monitör (`Screen.AllScreens`):** Yalnızca birincil ekran yerine `Screen.AllScreens` içindeki her monitör için ayrı bir `AsciiCanvasForm` oluşturulur ve her biri kendi `screen.Bounds` koordinatıyla `WorkerWHelper.Attach(form.Handle, screen.Bounds)` üzerinden bağlanır.
- **`Progman` Bağlantısı & Stil Kuralları:** `Progman` bulunduktan sonra `SendMessageTimeout(..., 0x052C, ...)` ile katmanlar hazırlanır. `Progman` `WS_EX_NOREDIRECTIONBITMAP` taşıyorsa doğrudan `SetParent(windowHandle, progman)` yapılır; `GWL_EXSTYLE` üzerine `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` eklenir (DirectComposition ile çakışmaması için `WS_EX_LAYERED` eklenmez) ve `GWL_STYLE` üzerinden `WS_POPUP` kaldırılıp `WS_CHILD | WS_VISIBLE` eklenir.
- **Çoklu Monitör Koordinat Dönüşümü (`ScreenToClient`):** Sanal ekran sol üst köşesi negatif koordinatlarda başlayabileceği için her monitörün `(screenBounds.X, screenBounds.Y)` noktası mutlaka `ScreenToClient(progman, ref pt)` ile `Progman`/`WorkerW` istemci koordinatına çevrilir.
- **Z-Sırası (`SHELLDLL_DefView` Arkası):** `SHELLDLL_DefView` `HWND_TOP` tutulur ve her monitör penceresi `SetWindowPos(windowHandle, shellDefView, pt.X, pt.Y, width, height, SWP_FRAMECHANGED | SWP_SHOWWINDOW | SWP_NOACTIVATE)` ile masaüstü ikonlarının hemen arkasına yerleştirilir.
- **`ProgmanChildWorkerW` Gizleme ve Çıkış Temizliği:** Bağlantı sırasında `Progman` içindeki child `WorkerW` katmanı `ShowWindow(childWorkerW, SW_HIDE)` ile gizlenir; uygulama kapanırken (`DetachAll()` / `ApplicationExit`) tüm monitör pencereleri ayrılır, `ShowWindow(childWorkerW, SW_SHOW)` ile duvar kağıdı katmanı mutlaka geri açılır ve `SystemParametersInfo` ile masaüstü yenilenir.
