# AsciiWallpaper

Windows 10 ve Windows 11 (24H2 çoklu monitör uyumlu) için geliştirilmiş; düşük kaynak tüketimli, canlı terminal estetiğinde **ASCII duvar kağıdı motoru ve masaüstü widget paketi**.

Tek bir taşınabilir `.exe` dosyası olarak çalışır, sistem tepsisinden yönetilir ve tam ekran oyun veya uygulama açıldığında kendini otomatik olarak duraklatarak **%0 CPU/GPU** tüketir.

---

## Özellikler & İşleyiş

- **Windows 11 24H2+ & Çoklu Monitör Desteği:** `WorkerW` / `Progman` entegrasyonu ve tüm monitörler arasında paylaşımlı tek `CoreWebView2Environment` (DirectComposition) ile masaüstü ikonlarının arkasında akıcı ve düşük bellekli çizim.
- **Tam Ekran Otomatik Duraklatma (Fullscreen Auto-Pause):** Herhangi bir monitörde tam ekran oyun, video veya uygulama algılandığında ilgili monitörün animasyon döngüsünü ve widget zamanlayıcısını otomatik durdurur; çıkıldığında kaldığı yerden devam eder. WezTerm varsayılan olarak bunun dışındadır; istisna listesi `%AppData%\AsciiWallpaper\settings.json` içindeki `FullscreenPauseExemptProcesses` alanından düzenlenir (uygulamayı kapatıp düzenleyin).
- **12 Canlı ASCII Efekti:**
  - `Matrix Rain` — Klasik düşen karakter yağmuru
  - `ASCII Wave` — Akışkan trigonometrik ASCII dalga yüzeyi
  - `Starfield` — 3B derinlikli uzay yolculuğu
  - `Yıldızlı Gece (StarryNight)` — Yanıp sönen yıldızlar, hilal, ince bulutlar ve kayan yıldızlar
  - `Okyanus Dalgaları (OceanWaves)` — Çok katmanlı sinüs dalgaları ve köpük tepeleri
  - `Girişim Dalgaları (RippleWaves)` — Hareketli merkezlerden yayılan dairesel dalga girişimleri
  - `Plazma Akışı (PlasmaFlow)` — Birincil ve ikincil tema renkleri arasında geçişli 2B plazma alanı
  - `Yağmurlu Gece (RainStorm)` — Katmanlı eğik yağmur damlaları ve alt kenar su sıçrama halkaları
  - `Conway's Game of Life` — Durağanlaştığında kendini yeniden tohumlayan hücresel otomat
  - `Dönen Donut (SpinningDonut)` — Hız (`0.2x–3.0x`), ölçek (`0.5x–1.6x`), karakter seti (`Classic`, `Smooth`, `Blocks`) ve renk modu (`ThemeGradient`, `SolidPrimary`, `DepthFade`) ayarlanabilen 3B torus
  - `ASCII Ateş (Fire)` — Yoğunluk (`%40–%100`), rüzgar (`-3..+3`), türbülans (`1–5`), karakter seti ve 4 alev paleti (`Classic`, `Theme`, `BluePlasma`, `Emerald`) ayarlanabilen DOOM tarzı ısı yayılımı
  - `Özel GIF (CustomGif)` — Seçtiğiniz herhangi bir `.gif` dosyasını kare gecikmeleriyle birlikte canlı ASCII animasyonuna dönüştürür
- **Terminal Masaüstü Widget'ları (Birincil Monitör):**
  - **Saat:** Blok ASCII büyük rakamlı canlı saat ve Türkçe tarih
  - **Hava Durumu:** API anahtarı gerektirmeyen **Open-Meteo** entegrasyonu ve yerleşik şehir arama (Geocoding)
  - **Medya (SMTC):** Spotify, tarayıcı ve diğer Windows medya oynatıcılarından canlı parça bilgisi, ilerleme çubuğu ve sistem tepsisinden oynat/duraklat/önceki/sonraki kontrolü
  - **Notlar:** Koyu temalı dahili editörle hızlı masaüstü notları (uzun satırlarda otomatik alt satıra geçiş, notlar boşsa otomatik gizlenme)
  - **Esnek Konum & Sıralama:** 8 ekran konumu (`Sol Üst`, `Sol Orta`, `Sol Alt`, `Üst Orta`, `Alt Orta`, `Sağ Üst`, `Sağ Orta`, `Sağ Alt`) — görev çubuğunun altında kalmaması için güvenli alt boşluk — ve özelleştirilebilir widget sırası.
- **Koyu Temalı Sekmeli Ayarlar & Sistem Entegrasyonu:**
  - `Efektler`, `Görünüm & Renkler` ve `Widget & Sistem` sekmeleri
  - 10–60 FPS sınırlayıcısı
  - Yönetici izni gerektirmeden **Windows ile birlikte başlat** (`HKCU\...\Run`)
  - Çift açılmayı önleyen tek örnek (**Single-Instance Mutex**) koruması
  - Tüm ayarlar `%AppData%\AsciiWallpaper\settings.json`, notlar `%AppData%\AsciiWallpaper\notes.txt`, WebView2 önbelleği `%LocalAppData%\AsciiWallpaper\WebView2` altında saklanır.

---

## Renk Temaları & Özel Palet Editörü

AsciiWallpaper, hem arka plan ASCII efektlerini hem de masaüstü widget'larını `:root` CSS değişkenleri ve çok renkli palet rampalarıyla anlık güncelleyen **13 hazır tema** + **Özel (Custom)** tema editörü içerir. Ayrıca **Widget Opaklığı (`0%–100%`)** tüm temalarda canlı olarak ayarlanabilir.

| Tema | Arka Plan | Birincil Vurgu | İkincil Vurgu | Ana Metin | Soluk Metin |
| :--- | :---: | :---: | :---: | :---: | :---: |
| **Terminal Green** | `#0D1117` | `#00FF41` | `#2EA043` | `#E6EDF3` | `#8B949E` |
| **Amber CRT** | `#0D1117` | `#FFB000` | `#FF6D00` | `#F5E6C8` | `#9E8B6E` |
| **Cyber Cyan** | `#0D1117` | `#00E5FF` | `#38BDF8` | `#E6F4F9` | `#7D98A6` |
| **Dracula** | `#282A36` | `#BD93F9` | `#FF79C6` | `#F8F8F2` | `#6272A4` |
| **Catppuccin Mocha** | `#1E1E2E` | `#CBA6F7` | `#89B4FA` | `#CDD6F4` | `#6C7086` |
| **Monokai** | `#272822` | `#A6E22E` | `#F92672` | `#F8F8F2` | `#75715E` |
| **Tokyo Night** | `#1A1B26` | `#7AA2F7` | `#BB9AF7` | `#C0CAF5` | `#565F89` |
| **Gruvbox Dark** | `#282828` | `#FABD2F` | `#FE8019` | `#EBDBB2` | `#928374` |
| **Nord** | `#2E3440` | `#88C0D0` | `#81A1C1` | `#ECEFF4` | `#4C566A` |
| **One Dark** | `#282C34` | `#61AFEF` | `#98C379` | `#ABB2BF` | `#5C6370` |
| **Solarized Dark** | `#002B36` | `#268BD2` | `#2AA198` | `#839496` | `#586E75` |
| **Rosé Pine** | `#191724` | `#C4A7E7` | `#EBBCBA` | `#E0DEF4` | `#6E6A86` |
| **Kanagawa Wave** | `#1F1F28` | `#7E9CD8` | `#957FB8` | `#DCD7BA` | `#727169` |
| **Özel (Custom)** | Kullanıcı tanımlı | Kullanıcı tanımlı | Kullanıcı tanımlı | Kullanıcı tanımlı | Kullanıcı tanımlı |

> **Özel (Custom) Tema Editörü:** Ayarlar → **Görünüm & Renkler** sekmesinde 6 renk rolünün her biri için renk seçici ve `#RRGGBB` hex girişi, canlı mini terminal önizlemesi, **Seçili Temadan Kopyala** ve **Varsayılana Sıfırla** araçları bulunur.

---

## Kurulum ve Kullanım

### Seçenek 1: Hazır Tek Dosya Sürümü İndir (Önerilen)

Kurulum veya `.NET` yüklemesi gerektirmez (Windows 10/11'de yerleşik gelen Microsoft Edge WebView2 Runtime yeterlidir):

1. [Releases sayfasından](https://github.com/GentleVaderr/AsciiWallpaper/releases/latest) `AsciiWallpaper.exe` dosyasını indirin.
2. Dosyayı kalıcı bir klasöre taşıyın (ör. `C:\Apps\AsciiWallpaper\`).
3. `AsciiWallpaper.exe` dosyasına çift tıklayın.
   - *İlk çalıştırmada Windows SmartScreen uyarısı çıkarsa:* **Ek bilgi (More info) → Yine de çalıştır (Run anyway)** seçeneğini tıklayın.
4. Sağ alt köşedeki **Sistem Tepsisi** ikonuna sağ tıklayıp **Ayarlar...** üzerinden efekt, tema, şehir, widget düzeni ve **Windows ile birlikte başlat** seçeneklerini dilediğiniz gibi yapılandırın.

**Kaldırmak için:** Sistem tepsisinden **Çıkış** yapın (açıksa başlangıç seçeneğini kapatın) ve `.exe` dosyasını silin. İsteğe bağlı olarak `%AppData%\AsciiWallpaper` ve `%LocalAppData%\AsciiWallpaper` klasörlerini de temizleyebilirsiniz.

---

### Seçenek 2: Kaynak Koddan Derleme

**Gereksinimler:** Windows 10/11 (x64) ve [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

```powershell
git clone https://github.com/GentleVaderr/AsciiWallpaper.git
cd AsciiWallpaper
dotnet run
```

Kendi tek dosya bağımsız `.exe` çıktınızı üretmek için:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:EnableCompressionInSingleFile=true -o ./publish
```

Çıktı `./publish/AsciiWallpaper.exe` konumunda tek dosya olarak oluşturulur.

---

## Teknoloji Yığını

- **C# / .NET 8** (`net8.0-windows10.0.19041.0`)
- **WinForms** (Sistem Tepsisi + koyu temalı ayarlar ve not editörü)
- **Microsoft WebView2** (DirectComposition, paylaşımlı ortam, HTML5 Canvas 2D)
- **Win32 P/Invoke** (`WorkerW` / `Progman` çoklu monitör katmanlama, tam ekran algılama, `HKCU\Run` başlangıç kaydı)
- **Windows SMTC** (Sistem medya oturumu kontrolü) & **Open-Meteo API** (Hava durumu & Geocoding)
