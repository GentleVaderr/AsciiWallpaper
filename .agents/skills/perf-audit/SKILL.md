---
name: perf-audit
description: Projedeki RAM, CPU, GDI/Skia handle sızıntılarını ve Garbage Collector baskısını denetlemek için kullanılır. Yeni özellik eklerken değil, mevcut kodu optimize ederken veya faz sonlarında kullan.
---
# Performans ve Bellek Denetimi Protokolü

1. **Çizim Döngüsü Taraması:** `Rendering/` ve `Widgets/` altındaki tüm `Draw` / `OnPaintSurface` metotlarını tara. Her karede `new` ile oluşturulan nesneleri, gereksiz string tahsislerini ve LINQ çağrılarını tespit et.
2. **Handle & Dispose Kontrolü:** Tüm `SK*` (SkiaSharp) nesnelerinin ve Win32 `IntPtr`/`nint` handle'larının `Dispose()` veya `ApplicationExit` içinde serbest bırakıldığını doğrula.
3. **CPU & Auto-Pause Kontrolü:**
   - FPS sınırlayıcının 15–24 FPS aralığında kararlı çalıştığını kontrol et.
   - Tam ekran veya maksimize pencere algılandığında çizim timer'ının gerçekten durduğunu (%0 CPU) doğrula.
4. **Hook & Ağ Gecikmesi:** `WH_MOUSE_LL` callback'inin bloklayıcı işlem içermediğini ve Open-Meteo/SMTC güncellemelerinin gereksiz sıklıkta çalışmadığını kontrol et.
5. **Raporlama:** Bulguları **Kritik / Orta / Düşük** öncelik sırasıyla, dosya adı ve kesin çözüm önerisiyle listele. Onay almadan toplu değişiklik yapma.