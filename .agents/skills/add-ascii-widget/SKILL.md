---
name: add-ascii-widget
description: AsciiWallpaper projesine yeni bir terminal tarzı widget (Saat, Hava Durumu, Medya, Notlar vb.) eklemek için kullanılır. Sadece yeni widget oluştururken veya mevcut widget mimarisini güncellerken kullan; arka plan motoru değişikliklerinde kullanma.
---
# Yeni ASCII Widget Ekleme Protokolü

1. **Arayüz Kontrolü:** `Widgets/IWidget.cs` dosyasını oku.
2. **Sınıf Oluşturma:** `Widgets/<Ad>Widget.cs` dosyasını oluştur.
3. **Terminal Çizimi:**
   - Çerçeve için yalnızca Unicode box-drawing karakterleri (`┌`, `─`, `┐`, `│`, `└`, `┘`) kullan.
   - `SKPaint` ve `SKTypeface` nesnelerini constructor içinde bir kez oluştur ve `IDisposable` ile temizle.
4. **Veri Güncelleme:** Ağ veya disk okuma işlemlerini (ör. Open-Meteo, SMTC, FileSystemWatcher) asla `Draw()` metodunun içinde yapma; ayrı bir `Update()` veya arka plan timer'ı ile veriyi önbelleğe al.
5. **Kayıt ve Test:** Widget'ı `config.json` şemasına ekle, `dotnet build` çalıştırıp sıfır hata/uyarı olduğunu doğrula.