<div align="center">

# >_ AsciiWallpaper

**Masaüstü ikonlarınızın arkasında yaşayan, canlı bir ASCII duvar kağıdı.**<br>
12 animasyonlu efekt, 13 tema ve terminal görünümlü saat, hava durumu, medya ve not widget'ları.

[![Sürüm](https://img.shields.io/github/v/release/GentleVaderr/AsciiWallpaper?style=flat-square&label=s%C3%BCr%C3%BCm&color=cba6f7&labelColor=181825)](https://github.com/GentleVaderr/AsciiWallpaper/releases/latest)
![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-89b4fa?style=flat-square&labelColor=181825)
![.NET 8](https://img.shields.io/badge/.NET-8-a6e3a1?style=flat-square&labelColor=181825)

### [⬇ AsciiWallpaper.exe indir](https://github.com/GentleVaderr/AsciiWallpaper/releases/latest/download/AsciiWallpaper.exe)

<img src="docs/images/demo.gif" width="760" alt="Sırayla Matrix yağmuru, yıldızlı gece, dönen donut, ateş ve okyanus efektleri; sağda saat, hava durumu, medya ve not widget'ları">

</div>

## Neden AsciiWallpaper?

- **Tam ekranda durur.** Bir monitörde tam ekran oyun veya video açıldığında o monitörün animasyonu ve widget zamanlayıcısı durur, çıkınca devam eder.
- **İkonlarınızın arkasında kalır.** Masaüstü ikonları üstte ve tıklanabilir kalır. Windows 11 24H2'nin yeni masaüstü yapısını da destekler.
- **Her monitörde çalışır.** Efekt bağlı tüm monitörlerde görünür, widget'lar birincil monitörde durur.
- **Tek dosyadır.** Kurulum, .NET yüklemesi veya yönetici izni istemez. Sistem tepsisinden yönetilir.

## Özellikler

### 12 efekt

<div align="center"><img src="docs/images/effects.png" width="760" alt="On iki ASCII efektinin Terminal Green temasındaki görünümü"></div>

Donut'un hızını ve boyutunu, ateşin yoğunluğunu, rüzgârını ve paletini ayarlayabilirsiniz. **Özel GIF** ile kendi `.gif` dosyanız canlı ASCII animasyonuna dönüşür.

### Terminal widget'ları

<table>
<tr>
<td width="50%" valign="top">
<img src="docs/images/clock.png" alt="Saat widget'ı">

**Saat**<br>
Blok karakterlerle çizilen büyük rakamlar ve Türkçe tarih.
</td>
<td width="50%" valign="top">
<img src="docs/images/weather.png" alt="Hava durumu widget'ı">

**Hava durumu**<br>
Sıcaklık, durum ve rüzgâr. Şehrinizi yazmanız yeterli, hesap veya API anahtarı gerekmez.
</td>
</tr>
<tr>
<td valign="top">
<img src="docs/images/media.png" alt="Medya widget'ı">

**Medya**<br>
Spotify, tarayıcı ve diğer oynatıcılarda çalan parça ile ilerleme çubuğu. Oynatma kontrolleri tepsi menüsünde.
</td>
<td valign="top">
<img src="docs/images/notes.png" alt="Notlar widget'ı">

**Notlar**<br>
Tepsi menüsündeki düzenleyiciyle yazdığınız kısa notlar masaüstünde durur. Not yoksa widget gizlenir.
</td>
</tr>
</table>

Her widget'ı ayrı ayrı kapatabilir, sıralarını değiştirebilir ve ekrandaki sekiz konumdan birine yerleştirebilirsiniz.

### 13 tema ve kendi paletiniz

<div align="center"><img src="docs/images/themes.png" width="760" alt="Dokuz farklı temada aynı efekt ve widget'lar"></div>

Terminal Green *(varsayılan)*, Amber CRT, Cyber Cyan, Dracula, Catppuccin Mocha, Monokai, Tokyo Night, Gruvbox Dark, Nord, One Dark, Solarized Dark, Rosé Pine ve Kanagawa Wave. İsterseniz altı rengi kendiniz seçin; değişiklikler anında önizlenir. Widget arka planının opaklığı %0 ile %100 arasında ayarlanır.

## Kurulum

1. [`AsciiWallpaper.exe`](https://github.com/GentleVaderr/AsciiWallpaper/releases/latest/download/AsciiWallpaper.exe) dosyasını indirip kalıcı bir klasöre koyun.
2. Çalıştırın. Ayarlar için sistem tepsisindeki simgeye çift tıklayın.

Windows 10 (19041 ve üzeri) veya Windows 11, 64 bit gerekir. Çizim için Microsoft Edge WebView2 Runtime kullanılır; Windows 11'de yüklü gelir, eksikse [Microsoft'tan kurabilirsiniz](https://developer.microsoft.com/microsoft-edge/webview2/).

> [!NOTE]
> İlk çalıştırmada SmartScreen uyarısı çıkarsa **Ek bilgi → Yine de çalıştır** seçeneğini kullanın.

> [!TIP]
> Bilgisayar açılınca kendiliğinden başlaması için **Ayarlar → Widget & Sistem** sekmesinden **Windows ile birlikte başlat** seçeneğini açın.

## Ayrıntılar

<details>
<summary><b>Efektler ve ayarları</b></summary>

| Efekt | Açıklama |
|---|---|
| **Matrix Rain** | Klasik düşen karakter yağmuru. |
| **ASCII Wave** | Akışkan, trigonometrik dalga yüzeyi. |
| **Starfield** | 3B derinlikli uzay yolculuğu. |
| **Yıldızlı Gece** | Yanıp sönen yıldızlar, hilal, ince bulutlar ve kayan yıldızlar. |
| **Okyanus Dalgaları** | Çok katmanlı sinüs dalgaları ve köpük tepeleri. |
| **Girişim Dalgaları** | Hareketli merkezlerden yayılan dairesel dalgalar. |
| **Plazma Akışı** | Temanın iki vurgu rengi arasında geçen 2B plazma alanı. |
| **Yağmurlu Gece** | Katmanlı eğik damlalar ve alt kenarda sıçrama halkaları. |
| **Conway's Game of Life** | Durağanlaşınca kendini yeniden tohumlayan hücresel otomat. |
| **Dönen Donut** | 3B torus. Hız (0.2x–3.0x), ölçek (0.5x–1.6x), karakter seti (`Classic`, `Smooth`, `Blocks`) ve renk modu (`ThemeGradient`, `SolidPrimary`, `DepthFade`) ayarlanır. |
| **ASCII Ateş** | DOOM tarzı ısı yayılımı. Yoğunluk (%40–%100), rüzgâr (-3..+3), türbülans (1–5), karakter seti ve palet (`Classic`, `Theme`, `BluePlasma`, `Emerald`) ayarlanır. |
| **Özel GIF** | Seçtiğiniz `.gif` dosyasını kare gecikmelerini koruyarak ASCII'ye dönüştürür (en fazla 600 kare). |

Kare hızı tüm efektler için 10 ile 60 FPS arasında sınırlanabilir (varsayılan 24).

</details>

<details>
<summary><b>Tam ekranda duraklatma ve istisnalar</b></summary>

Öndeki pencere saniyede bir denetlenir; bir monitörü tamamen kaplıyorsa yalnızca o monitör duraklatılır.

WezTerm varsayılan olarak bunun dışındadır, tam ekranken animasyon sürer. Başka uygulamalar eklemek için uygulamayı kapatıp `%AppData%\AsciiWallpaper\settings.json` içindeki listeye `.exe` uzantısı olmadan işlem adını yazın:

```json
"FullscreenPauseExemptProcesses": ["wezterm-gui", "WindowsTerminal"]
```

</details>

<details>
<summary><b>Veri konumları, ağ kullanımı ve kaldırma</b></summary>

- **Ayarlar:** `%AppData%\AsciiWallpaper\settings.json`
- **Notlar:** `%AppData%\AsciiWallpaper\notes.txt`
- **WebView2 önbelleği:** `%LocalAppData%\AsciiWallpaper\WebView2`
- **Windows ile başlatma:** `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`
- **Ağ:** Hava durumu ve şehir araması için [Open-Meteo](https://open-meteo.com/) kullanılır.

**Kaldırmak için** açıksa Windows ile başlatma seçeneğini kapatın, tepsiden **Çıkış** yapın ve `.exe` dosyasını silin. İsterseniz yukarıdaki iki `AsciiWallpaper` klasörünü de silebilirsiniz.

</details>

<details>
<summary><b>Nasıl çalışıyor?</b></summary>

- **C# / .NET 8 ve WinForms:** sistem tepsisi, ayarlar penceresi ve not düzenleyicisi.
- **WebView2 ve HTML5 Canvas 2D:** efektler ve widget'lar. Tüm monitörler tek bir WebView2 ortamını paylaşır.
- **Win32 (`Progman` / `WorkerW`):** her monitör için bir pencere, masaüstü ikonlarının hemen arkasına yerleştirilir. Çıkışta özgün duvar kağıdı geri gelir. Masaüstü katmanı bulunamazsa uygulama çökmez, güvenli moda geçer.
- **Windows SMTC:** çalan parça bilgisi ve oynatma kontrolü.

</details>

## Geliştirme

.NET 10 SDK gerekir (sürüm `global.json` dosyasında sabitlenmiştir); uygulama .NET 8'i hedefler.

```powershell
git clone https://github.com/GentleVaderr/AsciiWallpaper.git
cd AsciiWallpaper

# Uygulamayı çalıştırma
dotnet run

# Tek dosya, bağımsız .exe üretme
dotnet publish -c Release -r win-x64 --self-contained true -p:EnableCompressionInSingleFile=true -o ./publish
```

Çıktı `./publish/AsciiWallpaper.exe` konumunda oluşur.
