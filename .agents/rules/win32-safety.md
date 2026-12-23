---
trigger: glob
globs: "**/Win32/*.cs"
description: "Win32 P/Invoke, WorkerW ve Mouse Hook bellek/güvenlik kuralları."
---
# Win32 Entegrasyon Kuralları
- `LibraryImport` veya temiz `DllImport` imzaları kullan; `IntPtr` (veya `nint`) handle'larını uygulama kapanırken (`ApplicationExit`) mutlaka serbest bırak.
- `WH_MOUSE_LL` (Global Mouse Hook) callback fonksiyonu içinde asla ağır işlem yapma; sadece koordinat kontrolü yapıp olayı asenkron kuyruğa at ve `CallNextHookEx` çağır.
- `WorkerW` bulunamazsa uygulama çökmemeli, kullanıcıya log verip güvenli moda geçmeli.