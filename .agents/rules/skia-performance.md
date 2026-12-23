---
trigger: glob
globs: "**/Rendering/*.cs, **/Widgets/*.cs, **/AsciiEngine/**/*.cs"
description: "SkiaSharp çizim döngüsü, bellek yönetimi (GC) ve FPS optimizasyon kuralları."
---
# SkiaSharp & Çizim Performans Kuralları

- **Sıfır Tahsis (Zero-Allocation):** `OnPaintSurface` ve `IWidget.Draw()` metotları içinde asla `new SKPaint()`, `new SKFont()`, `new SKTypeface()` oluşturma. Bunları sınıf seviyesinde önbelleğe al.
- **String & LINQ Yasağı:** Çizim döngüsü içinde `string` birleştirme (`+`, `$""`) veya LINQ (`Select`, `Where`, `ToList`) kullanma; metinleri sadece veri değiştiğinde (`Update()` içinde) hazırla.
- **Kaynak Temizliği:** `SKPaint`, `SKFont`, `SKBitmap` veya `SKSurface` tutan her sınıf mutlaka `IDisposable` implemente etmelidir.
- **UI Thread Koruması:** Dosya okuma, GIF dönüştürme veya HTTP istekleri (Open-Meteo) kesinlikle çizim döngüsünde yapılmaz; `Task.Run` veya arka plan timer'ı ile yürütülür.