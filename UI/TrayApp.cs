using System.Diagnostics;
using System.Runtime.InteropServices;
using AsciiWallpaper.Core.Config;
using AsciiWallpaper.Core.Engine;
using AsciiWallpaper.Core.Monitoring;
using AsciiWallpaper.Core.Rendering;
using AsciiWallpaper.Core.Widgets;
using AsciiWallpaper.Core.Win32;
using Microsoft.Web.WebView2.Core;

namespace AsciiWallpaper.UI;

/// <summary>
/// ApplicationContext that runs AsciiWallpaper from the Windows System Tray,
/// hosting an independent WebView2 DirectComposition canvas per connected monitor
/// using a single shared CoreWebView2Environment.
/// </summary>
public sealed class TrayApp : ApplicationContext
{
    private readonly SettingsService _settingsService;
    private readonly WorkerWHelper _workerWHelper;
    private readonly FullscreenMonitor _fullscreenMonitor;
    private readonly WeatherService _weatherService;
    private readonly MediaService _mediaService;
    private readonly NotesService _notesService;

    private readonly List<AsciiCanvasForm> _canvasForms = [];
    private readonly Dictionary<AsciiEffect, ToolStripMenuItem> _effectMenuItems = [];
    private readonly ContextMenuStrip _contextMenu;
    private readonly ToolStripMenuItem _clockWidgetMenuItem;
    private readonly ToolStripMenuItem _weatherWidgetMenuItem;
    private readonly ToolStripMenuItem _mediaWidgetMenuItem;
    private readonly ToolStripMenuItem _notesWidgetMenuItem;
    private readonly ToolStripMenuItem _pauseMenuItem;
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _trayIcon;

    private CoreWebView2Environment? _sharedWebViewEnvironment;
    private NotesEditorForm? _notesEditorForm;
    private SettingsForm? _settingsForm;
    private AppSettings _settings;
    private GifAsciiData? _cachedGifData;
    private string _loadedGifPath = string.Empty;
    private AsciiEffect _selectedEffect = AsciiEffect.MatrixRain;
    private ThemePalette _activePalette = ColorThemeInfo.GetPalette(ColorTheme.TerminalGreen);
    private EffectParamsPayload _effectParams = EffectParamsPayload.Default;
    private int _targetFps = AppSettings.DefaultFps;
    private WidgetVisibilityState _widgetVisibility = WidgetVisibilityState.AllVisible;
    private WidgetLayoutState _widgetLayout = WidgetLayoutState.Default;
    private FullscreenState _fullscreenState = FullscreenState.None;
    private bool _suppressMenuEvents;
    private bool _isManuallyPaused;
    private bool _isSafeMode;
    private bool _cleanedUp;

    public TrayApp()
    {
        Application.ApplicationExit += OnApplicationExit;

        _settingsService = new SettingsService();
        _settings = _settingsService.Current;
        _settings.StartWithWindows = StartupHelper.IsEnabled();

        _selectedEffect = _settings.Effect;
        _activePalette = ColorThemeInfo.ResolvePalette(_settings);
        _effectParams = EffectParamsPayload.FromSettings(_settings);
        _targetFps = _settings.TargetFps;
        _widgetVisibility = new WidgetVisibilityState(
            Clock: _settings.ShowClock,
            Weather: _settings.ShowWeather,
            Media: _settings.ShowMedia,
            Notes: _settings.ShowNotes);
        _widgetLayout = BuildWidgetLayout(_settings);

        _workerWHelper = new WorkerWHelper();
        _fullscreenMonitor = new FullscreenMonitor();
        _fullscreenMonitor.SetExemptProcesses(_settings.FullscreenPauseExemptProcesses);
        _fullscreenMonitor.FullscreenStateChanged += OnFullscreenStateChanged;

        _weatherService = new WeatherService(
            cityName: _settings.WeatherCity,
            latitude: _settings.Latitude,
            longitude: _settings.Longitude);
        _weatherService.WeatherUpdated += OnWeatherUpdated;

        _mediaService = new MediaService();
        _mediaService.MediaUpdated += OnMediaUpdated;

        _notesService = new NotesService();
        _notesService.NotesUpdated += OnNotesUpdated;

        _trayIcon = CreateTerminalTrayIcon();

        _contextMenu = new ContextMenuStrip();

        ToolStripMenuItem settingsItem = new("Ayarlar...");
        settingsItem.Click += OnSettingsClicked;
        _contextMenu.Items.Add(settingsItem);

        _contextMenu.Items.Add(new ToolStripSeparator());

        ToolStripMenuItem effectsMenu = new("Efektler");
        for (int i = 0; i < AsciiEffectInfo.AllEffects.Count; i++)
        {
            AsciiEffect effect = AsciiEffectInfo.AllEffects[i];
            AddEffectMenuItem(effectsMenu, AsciiEffectInfo.GetDisplayName(effect), effect);
        }
        _contextMenu.Items.Add(effectsMenu);

        ToolStripMenuItem widgetsMenu = new("Widget'lar");
        _clockWidgetMenuItem = CreateWidgetToggleMenuItem("Saat", _widgetVisibility.Clock);
        _weatherWidgetMenuItem = CreateWidgetToggleMenuItem("Hava Durumu", _widgetVisibility.Weather);
        _mediaWidgetMenuItem = CreateWidgetToggleMenuItem("Medya", _widgetVisibility.Media);
        _notesWidgetMenuItem = CreateWidgetToggleMenuItem("Notlar", _widgetVisibility.Notes);
        widgetsMenu.DropDownItems.Add(_clockWidgetMenuItem);
        widgetsMenu.DropDownItems.Add(_weatherWidgetMenuItem);
        widgetsMenu.DropDownItems.Add(_mediaWidgetMenuItem);
        widgetsMenu.DropDownItems.Add(_notesWidgetMenuItem);
        _contextMenu.Items.Add(widgetsMenu);

        ToolStripMenuItem mediaMenu = new("Medya Kontrolü");
        ToolStripMenuItem playPauseItem = new("Oynat / Duraklat");
        playPauseItem.Click += (_, _) => _ = _mediaService.PlayPauseAsync();
        ToolStripMenuItem nextTrackItem = new("Sonraki Parça");
        nextTrackItem.Click += (_, _) => _ = _mediaService.NextAsync();
        ToolStripMenuItem prevTrackItem = new("Önceki Parça");
        prevTrackItem.Click += (_, _) => _ = _mediaService.PreviousAsync();
        mediaMenu.DropDownItems.Add(playPauseItem);
        mediaMenu.DropDownItems.Add(nextTrackItem);
        mediaMenu.DropDownItems.Add(prevTrackItem);
        _contextMenu.Items.Add(mediaMenu);

        ToolStripMenuItem editNotesItem = new("Notları Düzenle...");
        editNotesItem.Click += OnEditNotesClicked;
        _contextMenu.Items.Add(editNotesItem);

        _contextMenu.Items.Add(new ToolStripSeparator());

        _pauseMenuItem = new ToolStripMenuItem("Duraklat");
        _pauseMenuItem.Click += OnPauseToggleClicked;
        _contextMenu.Items.Add(_pauseMenuItem);

        _contextMenu.Items.Add(new ToolStripSeparator());

        ToolStripMenuItem exitItem = new("Çıkış");
        exitItem.Click += OnExitClicked;
        _contextMenu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "AsciiWallpaper",
            ContextMenuStrip = _contextMenu,
            Visible = true
        };
        _notifyIcon.DoubleClick += OnSettingsClicked;

        AttachAllMonitors();
    }

    private void AttachAllMonitors()
    {
        Screen[] screens = Screen.AllScreens;
        if (screens.Length == 0)
        {
            ShowSafeModeWarning("Bağlı monitör bulunamadı.");
            return;
        }

        bool hasPrimaryFlag = false;
        for (int i = 0; i < screens.Length; i++)
        {
            if (screens[i].Primary)
            {
                hasPrimaryFlag = true;
                break;
            }
        }

        int attachedCount = 0;
        for (int i = 0; i < screens.Length; i++)
        {
            Screen screen = screens[i];
            bool showWidgetsOnMonitor = hasPrimaryFlag ? screen.Primary : i == 0;
            AsciiCanvasForm form = new(i + 1, screen.Bounds, showWidgetsOnMonitor);
            form.Show();

            bool attached = _workerWHelper.Attach(form.Handle, screen.Bounds);
            if (attached)
            {
                form.SetThemePalette(_activePalette);
                form.SetEffectParams(_effectParams);
                form.SetFps(_targetFps);
                form.SetEffect(_selectedEffect);

                if (showWidgetsOnMonitor)
                {
                    form.SetWidgetLayout(_widgetLayout);
                    form.SetWidgetVisibility(_widgetVisibility);
                    form.UpdateWeather(_weatherService.CurrentSnapshot);
                    form.UpdateMedia(_mediaService.CurrentSnapshot);
                    form.UpdateNotes(_notesService.Lines);
                }

                _canvasForms.Add(form);
                attachedCount++;
            }
            else
            {
                form.Hide();
                form.Close();
                form.Dispose();
            }
        }

        if (attachedCount == 0)
        {
            string safeMessage = string.IsNullOrWhiteSpace(_workerWHelper.LastStatusMessage)
                ? "WorkerW katmanı bulunamadığı için güvenli modda çalışılıyor."
                : _workerWHelper.LastStatusMessage;
            ShowSafeModeWarning(safeMessage);
            return;
        }

        _fullscreenMonitor.Start();
        _weatherService.Start();
        _mediaService.Start();
        _ = InitializeSharedWebViewsAsync();

        if (_selectedEffect == AsciiEffect.CustomGif
            && !string.IsNullOrWhiteSpace(_settings.CustomGifPath)
            && File.Exists(_settings.CustomGifPath))
        {
            _ = LoadAndBroadcastGifAsync(_settings.CustomGifPath);
        }
    }

    private void AddEffectMenuItem(ToolStripMenuItem parentMenu, string label, AsciiEffect effect)
    {
        ToolStripMenuItem item = new(label)
        {
            Checked = effect == _selectedEffect
        };
        item.Click += (_, _) => SelectEffect(effect);
        parentMenu.DropDownItems.Add(item);
        _effectMenuItems[effect] = item;
    }

    private ToolStripMenuItem CreateWidgetToggleMenuItem(string label, bool initialChecked)
    {
        ToolStripMenuItem item = new(label)
        {
            CheckOnClick = true,
            Checked = initialChecked
        };
        item.CheckedChanged += OnWidgetVisibilityChanged;
        return item;
    }

    private void OnWidgetVisibilityChanged(object? sender, EventArgs e)
    {
        if (_cleanedUp || _suppressMenuEvents)
        {
            return;
        }

        _widgetVisibility = new WidgetVisibilityState(
            Clock: _clockWidgetMenuItem.Checked,
            Weather: _weatherWidgetMenuItem.Checked,
            Media: _mediaWidgetMenuItem.Checked,
            Notes: _notesWidgetMenuItem.Checked);

        _settings.ShowClock = _widgetVisibility.Clock;
        _settings.ShowWeather = _widgetVisibility.Weather;
        _settings.ShowMedia = _widgetVisibility.Media;
        _settings.ShowNotes = _widgetVisibility.Notes;
        _settingsService.Save(_settings);

        PushToWidgetMonitors(form => form.SetWidgetVisibility(_widgetVisibility));
        _settingsForm?.SyncFromSettings(_settings);
    }

    private void OnWeatherUpdated(WeatherSnapshot snapshot)
    {
        if (_cleanedUp)
        {
            return;
        }

        PushToWidgetMonitors(form => form.UpdateWeather(snapshot));
    }

    private void OnMediaUpdated(MediaSnapshot snapshot)
    {
        if (_cleanedUp)
        {
            return;
        }

        PushToWidgetMonitors(form => form.UpdateMedia(snapshot));
    }

    private void OnNotesUpdated(IReadOnlyList<string> lines)
    {
        if (_cleanedUp)
        {
            return;
        }

        PushToWidgetMonitors(form => form.UpdateNotes(lines));
    }

    private void PushToWidgetMonitors(Action<AsciiCanvasForm> updateAction)
    {
        for (int i = 0; i < _canvasForms.Count; i++)
        {
            AsciiCanvasForm form = _canvasForms[i];
            if (!form.IsDisposed && form.ShowWidgets)
            {
                updateAction(form);
            }
        }
    }

    private void OnEditNotesClicked(object? sender, EventArgs e)
    {
        if (_cleanedUp)
        {
            return;
        }

        if (_notesEditorForm is not null && !_notesEditorForm.IsDisposed)
        {
            if (_notesEditorForm.WindowState == FormWindowState.Minimized)
            {
                _notesEditorForm.WindowState = FormWindowState.Normal;
            }

            _notesEditorForm.BringToFront();
            _notesEditorForm.Activate();
            return;
        }

        _notesService.Reload();
        _notesEditorForm = new NotesEditorForm(
            initialText: _notesService.RawText,
            notesFilePath: _notesService.NotesFilePath,
            onSave: text => _notesService.SaveNotes(text),
            windowIcon: _trayIcon);

        _notesEditorForm.FormClosed += (_, _) => _notesEditorForm = null;
        _notesEditorForm.Show();
        _notesEditorForm.Activate();
    }

    private void OnSettingsClicked(object? sender, EventArgs e)
    {
        if (_cleanedUp)
        {
            return;
        }

        if (_settingsForm is not null && !_settingsForm.IsDisposed)
        {
            if (_settingsForm.WindowState == FormWindowState.Minimized)
            {
                _settingsForm.WindowState = FormWindowState.Normal;
            }

            _settingsForm.BringToFront();
            _settingsForm.Activate();
            return;
        }

        _settings.StartWithWindows = StartupHelper.IsEnabled();
        _settingsForm = new SettingsForm(
            initialSettings: _settings,
            onApplyAsync: ApplySettingsAsync,
            onPalettePreview: PreviewPaletteAcrossMonitors,
            onRevertPreview: RevertThemePreview,
            windowIcon: _trayIcon);

        _settingsForm.FormClosed += (_, _) => _settingsForm = null;
        _settingsForm.Show();
        _settingsForm.Activate();
    }

    private void PreviewPaletteAcrossMonitors(ThemePalette palette)
    {
        if (_cleanedUp)
        {
            return;
        }

        BroadcastToAllMonitors(form => form.SetThemePalette(palette));
    }

    private void RevertThemePreview()
    {
        if (_cleanedUp)
        {
            return;
        }

        BroadcastToAllMonitors(form => form.SetThemePalette(_activePalette));
    }

    private async Task<SettingsApplyResult> ApplySettingsAsync(AppSettings draft, Action<string> reportProgress)
    {
        if (_cleanedUp)
        {
            return new SettingsApplyResult(false, "Uygulama kapanıyor.", _settings.Clone());
        }

        AppSettings updated = draft.Clone();
        updated.Normalize();

        List<string> warnings = [];

        // 1. Resolve city via Open-Meteo Geocoding when city name changed.
        bool cityChanged = !string.Equals(updated.WeatherCity, _settings.WeatherCity, StringComparison.OrdinalIgnoreCase);
        if (cityChanged)
        {
            reportProgress($"Şehir aranıyor: {updated.WeatherCity}...");
            GeocodingResult? geo = await _weatherService.SearchCityAsync(updated.WeatherCity);
            if (geo is not null)
            {
                updated.WeatherCity = geo.Name;
                updated.Latitude = geo.Latitude;
                updated.Longitude = geo.Longitude;
                _weatherService.UpdateLocation(geo.Name, geo.Latitude, geo.Longitude);
            }
            else
            {
                warnings.Add($"'{updated.WeatherCity}' bulunamadı; önceki konum ({_settings.WeatherCity}) korundu.");
                updated.WeatherCity = _settings.WeatherCity;
                updated.Latitude = _settings.Latitude;
                updated.Longitude = _settings.Longitude;
            }
        }

        // 2. Convert custom GIF to ASCII frames if CustomGif is selected and changed.
        GifAsciiData? gifDataToApply = _cachedGifData;
        if (updated.Effect == AsciiEffect.CustomGif)
        {
            bool needsReload = gifDataToApply is null
                || !string.Equals(_loadedGifPath, updated.CustomGifPath, StringComparison.OrdinalIgnoreCase);

            if (needsReload)
            {
                reportProgress("GIF ASCII karelere dönüştürülüyor...");
                try
                {
                    gifDataToApply = await GifAsciiConverter.ConvertFromFileAsync(updated.CustomGifPath);
                    _cachedGifData = gifDataToApply;
                    _loadedGifPath = updated.CustomGifPath;
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning($"[AsciiWallpaper][GIF] Dönüştürme hatası: {ex.Message}");
                    warnings.Add($"GIF yüklenemedi: {ex.Message}");
                    updated.Effect = _selectedEffect == AsciiEffect.CustomGif
                        ? AsciiEffect.MatrixRain
                        : _selectedEffect;
                }
            }
        }

        // 3. Apply Windows startup registration via HKCU\...\Run.
        if (updated.StartWithWindows != StartupHelper.IsEnabled())
        {
            bool startupOk = StartupHelper.SetEnabled(updated.StartWithWindows);
            if (!startupOk)
            {
                warnings.Add("Windows başlangıç ayarı güncellenemedi.");
                updated.StartWithWindows = StartupHelper.IsEnabled();
            }
        }

        // 4. Persist to settings.json and broadcast to all monitors immediately.
        bool saved = _settingsService.Save(updated);
        if (!saved)
        {
            warnings.Add("settings.json dosyasına yazılamadı.");
        }

        _settings = updated.Clone();
        _fullscreenMonitor.SetExemptProcesses(_settings.FullscreenPauseExemptProcesses);
        _selectedEffect = _settings.Effect;
        _activePalette = ColorThemeInfo.ResolvePalette(_settings);
        _effectParams = EffectParamsPayload.FromSettings(_settings);
        _targetFps = _settings.TargetFps;
        _widgetVisibility = new WidgetVisibilityState(
            Clock: _settings.ShowClock,
            Weather: _settings.ShowWeather,
            Media: _settings.ShowMedia,
            Notes: _settings.ShowNotes);
        _widgetLayout = BuildWidgetLayout(_settings);

        SyncTrayMenuState();

        BroadcastToAllMonitors(form =>
        {
            form.SetThemePalette(_activePalette);
            form.SetEffectParams(_effectParams);
            form.SetFps(_targetFps);
            if (_selectedEffect == AsciiEffect.CustomGif && _cachedGifData is not null)
            {
                form.SetGifData(_cachedGifData);
            }

            form.SetEffect(_selectedEffect);
        });

        PushToWidgetMonitors(form =>
        {
            form.SetWidgetLayout(_widgetLayout);
            form.SetWidgetVisibility(_widgetVisibility);
        });

        if (warnings.Count > 0)
        {
            return new SettingsApplyResult(false, string.Join(" ", warnings), _settings.Clone());
        }

        return new SettingsApplyResult(true, "Ayarlar kaydedildi ve tüm monitörlere uygulandı.", _settings.Clone());
    }

    private async Task LoadAndBroadcastGifAsync(string gifPath)
    {
        try
        {
            GifAsciiData data = await GifAsciiConverter.ConvertFromFileAsync(gifPath);
            if (_cleanedUp)
            {
                return;
            }

            _cachedGifData = data;
            _loadedGifPath = gifPath;
            BroadcastToAllMonitors(form => form.SetGifData(data));
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][GIF] Başlangıç GIF'i yüklenemedi: {ex.Message}");
        }
    }

    private static WidgetLayoutState BuildWidgetLayout(AppSettings settings)
    {
        return new WidgetLayoutState(
            Position: settings.WidgetPosition.ToString(),
            Order: [.. WidgetLayoutInfo.NormalizeOrder(settings.WidgetOrder)]);
    }

    private void SyncTrayMenuState()
    {
        _suppressMenuEvents = true;
        try
        {
            foreach (KeyValuePair<AsciiEffect, ToolStripMenuItem> pair in _effectMenuItems)
            {
                pair.Value.Checked = pair.Key == _selectedEffect;
            }

            _clockWidgetMenuItem.Checked = _widgetVisibility.Clock;
            _weatherWidgetMenuItem.Checked = _widgetVisibility.Weather;
            _mediaWidgetMenuItem.Checked = _widgetVisibility.Media;
            _notesWidgetMenuItem.Checked = _widgetVisibility.Notes;
        }
        finally
        {
            _suppressMenuEvents = false;
        }
    }

    private void BroadcastToAllMonitors(Action<AsciiCanvasForm> updateAction)
    {
        for (int i = 0; i < _canvasForms.Count; i++)
        {
            AsciiCanvasForm form = _canvasForms[i];
            if (!form.IsDisposed)
            {
                updateAction(form);
            }
        }
    }

    private void SelectEffect(AsciiEffect effect)
    {
        if (_cleanedUp)
        {
            return;
        }

        if (effect == AsciiEffect.CustomGif)
        {
            if (string.IsNullOrWhiteSpace(_settings.CustomGifPath) || !File.Exists(_settings.CustomGifPath))
            {
                OnSettingsClicked(this, EventArgs.Empty);
                return;
            }

            if (_cachedGifData is null || !string.Equals(_loadedGifPath, _settings.CustomGifPath, StringComparison.OrdinalIgnoreCase))
            {
                _ = LoadAndBroadcastGifAsync(_settings.CustomGifPath);
            }
            else
            {
                BroadcastToAllMonitors(form => form.SetGifData(_cachedGifData));
            }
        }

        _selectedEffect = effect;
        _settings.Effect = effect;
        _settingsService.Save(_settings);

        SyncTrayMenuState();
        BroadcastToAllMonitors(form => form.SetEffect(effect));
        _settingsForm?.SyncFromSettings(_settings);
    }

    private void OnPauseToggleClicked(object? sender, EventArgs e)
    {
        if (_cleanedUp)
        {
            return;
        }

        _isManuallyPaused = !_isManuallyPaused;
        _pauseMenuItem.Text = _isManuallyPaused ? "Devam Et" : "Duraklat";
        ApplyPauseState();
    }

    private void OnFullscreenStateChanged(FullscreenState state)
    {
        if (_cleanedUp)
        {
            return;
        }

        _fullscreenState = state;
        ApplyPauseState();
    }

    private void ApplyPauseState()
    {
        bool anyAutoPaused = false;

        for (int i = 0; i < _canvasForms.Count; i++)
        {
            AsciiCanvasForm form = _canvasForms[i];
            if (form.IsDisposed)
            {
                continue;
            }

            bool autoPauseThisMonitor = _fullscreenState.CoversMonitor(form.MonitorBounds);
            if (autoPauseThisMonitor)
            {
                anyAutoPaused = true;
            }

            if (_isManuallyPaused || autoPauseThisMonitor)
            {
                form.Pause();
            }
            else
            {
                form.Resume();
            }
        }

        if (!_isSafeMode && !_cleanedUp)
        {
            _notifyIcon.Text = _isManuallyPaused
                ? "AsciiWallpaper (Duraklatıldı)"
                : anyAutoPaused
                    ? "AsciiWallpaper (Tam Ekran - Duraklatıldı)"
                    : "AsciiWallpaper";
        }
    }

    private async Task InitializeSharedWebViewsAsync()
    {
        try
        {
            string userDataFolder = AsciiCanvasForm.GetWebViewUserDataFolder();

            _sharedWebViewEnvironment = await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: userDataFolder);

            if (_cleanedUp || _sharedWebViewEnvironment is null)
            {
                return;
            }

            List<Task> initTasks = new(_canvasForms.Count);
            for (int i = 0; i < _canvasForms.Count; i++)
            {
                AsciiCanvasForm form = _canvasForms[i];
                if (!form.IsDisposed)
                {
                    initTasks.Add(form.InitializeWebViewAsync(_sharedWebViewEnvironment));
                }
            }

            await Task.WhenAll(initTasks);
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][TrayApp] WebView2 ortamı başlatılamadı: {ex.Message}");
            if (!_cleanedUp)
            {
                ShowSafeModeWarning($"WebView2 Runtime başlatılamadı: {ex.Message}");
            }
        }
    }

    private void ShowSafeModeWarning(string safeMessage)
    {
        _isSafeMode = true;
        Trace.TraceWarning($"[AsciiWallpaper][TrayApp] Güvenli mod aktif: {safeMessage}");
        _notifyIcon.Text = "AsciiWallpaper (Güvenli Mod)";
        _notifyIcon.ShowBalloonTip(
            4000,
            "AsciiWallpaper - Güvenli Mod",
            safeMessage,
            ToolTipIcon.Warning);
    }

    private void OnExitClicked(object? sender, EventArgs e)
    {
        CleanupResources();
        ExitThread();
    }

    private void OnApplicationExit(object? sender, EventArgs e)
    {
        CleanupResources();
    }

    private void CleanupResources()
    {
        if (_cleanedUp)
        {
            return;
        }

        _cleanedUp = true;
        Application.ApplicationExit -= OnApplicationExit;

        try
        {
            _weatherService.WeatherUpdated -= OnWeatherUpdated;
            _weatherService.Dispose();
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][TrayApp] WeatherService temizlenirken hata: {ex.Message}");
        }

        try
        {
            _mediaService.MediaUpdated -= OnMediaUpdated;
            _mediaService.Dispose();
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][TrayApp] MediaService temizlenirken hata: {ex.Message}");
        }

        try
        {
            _notesService.NotesUpdated -= OnNotesUpdated;
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][TrayApp] NotesService ayrılırken hata: {ex.Message}");
        }

        try
        {
            if (_settingsForm is not null && !_settingsForm.IsDisposed)
            {
                _settingsForm.Close();
                _settingsForm.Dispose();
            }

            _settingsForm = null;
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][TrayApp] SettingsForm kapatılırken hata: {ex.Message}");
        }

        try
        {
            if (_notesEditorForm is not null && !_notesEditorForm.IsDisposed)
            {
                _notesEditorForm.Close();
                _notesEditorForm.Dispose();
            }

            _notesEditorForm = null;
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][TrayApp] NotesEditorForm kapatılırken hata: {ex.Message}");
        }

        try
        {
            _fullscreenMonitor.FullscreenStateChanged -= OnFullscreenStateChanged;
            _fullscreenMonitor.Dispose();
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][TrayApp] FullscreenMonitor temizlenirken hata: {ex.Message}");
        }

        try
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][TrayApp] NotifyIcon temizlenirken hata: {ex.Message}");
        }

        try
        {
            _contextMenu.Dispose();
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][TrayApp] ContextMenu temizlenirken hata: {ex.Message}");
        }

        try
        {
            _trayIcon.Dispose();
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][TrayApp] Tray ikon temizlenirken hata: {ex.Message}");
        }

        // Detach all monitor windows and restore hidden ProgmanChildWorkerW before closing forms.
        try
        {
            _workerWHelper.DetachAll();
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][TrayApp] WorkerW ayrılırken hata: {ex.Message}");
        }

        for (int i = 0; i < _canvasForms.Count; i++)
        {
            try
            {
                AsciiCanvasForm form = _canvasForms[i];
                if (!form.IsDisposed)
                {
                    form.Close();
                    form.Dispose();
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"[AsciiWallpaper][TrayApp] CanvasForm kapatılırken hata: {ex.Message}");
            }
        }

        _canvasForms.Clear();
        _sharedWebViewEnvironment = null;
        _workerWHelper.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CleanupResources();
        }

        base.Dispose(disposing);
    }

    private static Icon CreateTerminalTrayIcon()
    {
        using Bitmap bitmap = new(16, 16);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.FromArgb(0x0D, 0x11, 0x17));

            using Pen borderPen = new(Color.FromArgb(0x00, 0xFF, 0x41), 1f);
            g.DrawRectangle(borderPen, 0, 0, 15, 15);

            using Pen promptPen = new(Color.FromArgb(0x00, 0xFF, 0x41), 1.5f);
            g.DrawLine(promptPen, 3, 5, 7, 8);
            g.DrawLine(promptPen, 7, 8, 3, 11);
            g.DrawLine(promptPen, 8, 11, 12, 11);
        }

        IntPtr hIcon = bitmap.GetHicon();
        try
        {
            using Icon tempIcon = Icon.FromHandle(hIcon);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
