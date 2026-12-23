# AsciiWallpaper - Proje Anayasası

## Teknoloji Yığını
- Dil/Framework: C# / .NET 8 (`net8.0-windows10.0.19041.0`)
- Çizim Motoru: SkiaSharp (`SKControl` üzerinden donanım/yazılım hızlandırmalı çizim)
- Arayüz: WinForms (System Tray + hafif ayarlar penceresi)
- Hedef: Minimum RAM (<50 MB) ve tam ekran uygulamalarda %0 CPU tüketimi.

## Mimari Kurallar
1. Tüm widget'lar `Widgets/IWidget.cs` arayüzünü implemente eder ve doğrudan SkiaSharp tuvaline terminal estetiğiyle (`┌─┐`, `│ │`, `└─┘`) çizilir. Ayrı pencere açılmaz.
2. Çizim döngüsü (`OnPaintSurface`) içinde `SKPaint`, `SKFont` veya `string` birleştirme gibi GC (Garbage Collector) yükü oluşturan nesneler **asla** her karede yeniden üretilmez; önceden önbelleğe alınır.
3. Tüm ayarlar `config.json` üzerinden yönetilir.