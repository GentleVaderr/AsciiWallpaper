using System.Globalization;
using System.Runtime.InteropServices;
using AsciiWallpaper.Core.Config;
using AsciiWallpaper.Core.Rendering;

namespace AsciiWallpaper.UI;

/// <summary>
/// Result returned to <see cref="SettingsForm"/> after applying and saving settings.
/// </summary>
public sealed record SettingsApplyResult(
    bool Success,
    string StatusMessage,
    AppSettings AppliedSettings);

/// <summary>
/// Dark-themed tabbed WinForms settings dialog organizing Effects (with dynamic Donut & Fire
/// parameter panels), Appearance & Manual Color Editor (with live mini preview), and Widgets & System.
/// </summary>
public sealed class SettingsForm : Form
{
    private const int DwmwaUseImmersiveDarkMode = 20;

    private static readonly Color BgDark = Color.FromArgb(0x0D, 0x11, 0x17);
    private static readonly Color SurfaceDark = Color.FromArgb(0x16, 0x1B, 0x22);
    private static readonly Color InputDark = Color.FromArgb(0x1F, 0x24, 0x2D);
    private static readonly Color AccentGreen = Color.FromArgb(0x00, 0xFF, 0x41);
    private static readonly Color BorderEmerald = Color.FromArgb(0x2E, 0xA0, 0x43);
    private static readonly Color BorderMuted = Color.FromArgb(0x30, 0x36, 0x3D);
    private static readonly Color ButtonPrimaryBg = Color.FromArgb(0x1F, 0x6F, 0x31);
    private static readonly Color ButtonSecondaryBg = Color.FromArgb(0x21, 0x26, 0x2D);
    private static readonly Color TextPrimary = Color.FromArgb(0xE6, 0xED, 0xF3);
    private static readonly Color TextMuted = Color.FromArgb(0x8B, 0x94, 0x9E);
    private static readonly Color WarningAmber = Color.FromArgb(0xE3, 0xB3, 0x41);

    private readonly Func<AppSettings, Action<string>, Task<SettingsApplyResult>> _onApplyAsync;
    private readonly Action<ThemePalette> _onPalettePreview;
    private readonly Action _onRevertPreview;

    private readonly Font _monoHeaderFont;
    private readonly Font _monoFont;
    private readonly Font _monoSmallFont;
    private readonly Font _uiFont;
    private readonly Font _smallFont;

    private readonly DarkTabControl _tabControl;

    // --- Tab 1: Efektler ---
    private readonly ComboBox _effectComboBox;
    private readonly TextBox _gifPathTextBox;
    private readonly Button _browseGifButton;
    private readonly TrackBar _fpsTrackBar;
    private readonly Label _fpsValueLabel;

    private readonly Panel _donutParamsCard;
    private readonly TrackBar _donutSpeedTrackBar;
    private readonly Label _donutSpeedValueLabel;
    private readonly TrackBar _donutScaleTrackBar;
    private readonly Label _donutScaleValueLabel;
    private readonly ComboBox _donutCharStyleComboBox;
    private readonly ComboBox _donutColorModeComboBox;

    private readonly Panel _fireParamsCard;
    private readonly TrackBar _fireIntensityTrackBar;
    private readonly Label _fireIntensityValueLabel;
    private readonly TrackBar _fireWindTrackBar;
    private readonly Label _fireWindValueLabel;
    private readonly TrackBar _fireTurbulenceTrackBar;
    private readonly Label _fireTurbulenceValueLabel;
    private readonly ComboBox _fireColorModeComboBox;
    private readonly ComboBox _fireCharStyleComboBox;

    // --- Tab 2: Görünüm & Renkler ---
    private readonly ComboBox _themeComboBox;
    private readonly TrackBar _widgetOpacityTrackBar;
    private readonly Label _widgetOpacityValueLabel;
    private readonly ColorRoleRow _bgColorRow;
    private readonly ColorRoleRow _widgetBgColorRow;
    private readonly ColorRoleRow _primaryColorRow;
    private readonly ColorRoleRow _secondaryColorRow;
    private readonly ColorRoleRow _textColorRow;
    private readonly ColorRoleRow _mutedColorRow;
    private readonly ColorRoleRow[] _allColorRows;
    private readonly MiniPreviewPanel _miniPreviewPanel;
    private readonly Button _copyThemeButton;
    private readonly Button _resetPaletteButton;

    // --- Tab 3: Widget & Sistem ---
    private readonly TextBox _cityTextBox;
    private readonly Label _coordsHintLabel;
    private readonly CheckBox _clockCheckBox;
    private readonly CheckBox _weatherCheckBox;
    private readonly CheckBox _mediaCheckBox;
    private readonly CheckBox _notesCheckBox;
    private readonly ComboBox _widgetPositionComboBox;
    private readonly ListBox _widgetOrderListBox;
    private readonly Button _moveWidgetUpButton;
    private readonly Button _moveWidgetDownButton;
    private readonly CheckBox _startupCheckBox;

    // --- Fixed Footer ---
    private readonly Label _statusLabel;
    private readonly Button _applySaveButton;
    private readonly Button _cancelButton;

    private AppSettings _baseSettings;
    private ColorTheme _lastPresetTheme = ColorTheme.TerminalGreen;
    private bool _isApplying;
    private bool _suppressEvents;

    public SettingsForm(
        AppSettings initialSettings,
        Func<AppSettings, Action<string>, Task<SettingsApplyResult>> onApplyAsync,
        Action<ThemePalette> onPalettePreview,
        Action onRevertPreview,
        Icon? windowIcon = null)
    {
        _baseSettings = initialSettings.Clone();
        if (_baseSettings.Theme != ColorTheme.Custom)
        {
            _lastPresetTheme = _baseSettings.Theme;
        }

        _onApplyAsync = onApplyAsync;
        _onPalettePreview = onPalettePreview;
        _onRevertPreview = onRevertPreview;

        Text = "AsciiWallpaper — Ayarlar";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        ClientSize = new Size(600, 560);
        BackColor = BgDark;
        ForeColor = TextPrimary;
        KeyPreview = true;

        if (windowIcon is not null)
        {
            Icon = windowIcon;
        }

        _monoHeaderFont = CreateFont("Cascadia Code", "Consolas", 9.5f, FontStyle.Bold);
        _monoFont = CreateFont("Cascadia Code", "Consolas", 9.0f, FontStyle.Regular);
        _monoSmallFont = CreateFont("Cascadia Code", "Consolas", 8.25f, FontStyle.Regular);
        _uiFont = CreateFont("Segoe UI", "Consolas", 9.5f, FontStyle.Regular);
        _smallFont = CreateFont("Segoe UI", "Consolas", 8.5f, FontStyle.Regular);

        Label headerLabel = new()
        {
            Text = "┌─[ AYARLAR ]─ AsciiWallpaper Yapılandırması",
            Dock = DockStyle.Top,
            Height = 36,
            Padding = new Padding(16, 10, 16, 0),
            ForeColor = AccentGreen,
            BackColor = BgDark,
            Font = _monoHeaderFont
        };

        _tabControl = new DarkTabControl(_uiFont)
        {
            Dock = DockStyle.Fill,
            Padding = new Point(16, 8)
        };

        TabPage effectsTab = CreateDarkTabPage("Efektler");
        TabPage appearanceTab = CreateDarkTabPage("Görünüm & Renkler");
        TabPage widgetsTab = CreateDarkTabPage("Widget & Sistem");

        // =====================================================================
        // TAB 1 — EFEKTLER
        // =====================================================================
        Panel effectMainCard = CreateSectionCard("ARKA PLAN EFEKTİ VE FPS", 552, 146);
        effectMainCard.Location = new Point(14, 10);

        Label effectLabel = CreateFieldLabel("Efekt:", 14, 34);
        _effectComboBox = CreateDarkComboBox(132, 30, 404);
        _effectComboBox.MaxDropDownItems = 12;
        for (int i = 0; i < AsciiEffectInfo.AllEffects.Count; i++)
        {
            AsciiEffect eff = AsciiEffectInfo.AllEffects[i];
            _effectComboBox.Items.Add(new EffectChoice(eff, AsciiEffectInfo.GetDisplayName(eff)));
        }
        _effectComboBox.DrawItem += OnEffectComboDrawItem;
        _effectComboBox.SelectedIndexChanged += OnEffectSelectionChanged;

        Label gifLabel = CreateFieldLabel("GIF Dosyası:", 14, 68);
        _gifPathTextBox = new TextBox
        {
            Location = new Point(132, 65),
            Width = 312,
            BackColor = InputDark,
            ForeColor = TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = _uiFont,
            PlaceholderText = "Özel GIF için .gif dosyası seçin..."
        };

        _browseGifButton = CreateStyledButton("Gözat...", 450, 64, 86, 25, isPrimary: false);
        _browseGifButton.Click += OnBrowseGifClicked;

        Label fpsLabel = CreateFieldLabel("Hedef FPS:", 14, 106);
        _fpsValueLabel = CreateValueLabel(472, 105, 64, "24 FPS");
        _fpsTrackBar = CreateDarkTrackBar(128, 100, 338, AppSettings.MinFps, AppSettings.MaxFps, 5);
        _fpsTrackBar.ValueChanged += (_, _) => _fpsValueLabel.Text = $"{_fpsTrackBar.Value} FPS";

        effectMainCard.Controls.Add(effectLabel);
        effectMainCard.Controls.Add(_effectComboBox);
        effectMainCard.Controls.Add(gifLabel);
        effectMainCard.Controls.Add(_gifPathTextBox);
        effectMainCard.Controls.Add(_browseGifButton);
        effectMainCard.Controls.Add(fpsLabel);
        effectMainCard.Controls.Add(_fpsTrackBar);
        effectMainCard.Controls.Add(_fpsValueLabel);

        // --- Dynamic Panel A: Spinning Donut Ayarları ---
        _donutParamsCard = CreateSectionCard("DÖNEN DONUT AYARLARI", 552, 198);
        _donutParamsCard.Location = new Point(14, effectMainCard.Bottom + 12);

        Label donutSpeedLabel = CreateFieldLabel("Dönme Hızı:", 14, 38);
        _donutSpeedValueLabel = CreateValueLabel(472, 37, 64, "1.0x");
        _donutSpeedTrackBar = CreateDarkTrackBar(128, 32, 338, 2, 30, 4);
        _donutSpeedTrackBar.ValueChanged += (_, _) =>
        {
            double val = _donutSpeedTrackBar.Value / 10.0;
            _donutSpeedValueLabel.Text = string.Create(CultureInfo.InvariantCulture, $"{val:0.0}x");
        };

        Label donutScaleLabel = CreateFieldLabel("Ölçek:", 14, 78);
        _donutScaleValueLabel = CreateValueLabel(472, 77, 64, "1.00x");
        _donutScaleTrackBar = CreateDarkTrackBar(128, 72, 338, 50, 160, 10);
        _donutScaleTrackBar.ValueChanged += (_, _) =>
        {
            double val = _donutScaleTrackBar.Value / 100.0;
            _donutScaleValueLabel.Text = string.Create(CultureInfo.InvariantCulture, $"{val:0.00}x");
        };

        Label donutCharLabel = CreateFieldLabel("Karakter Seti:", 14, 118);
        _donutCharStyleComboBox = CreateDarkComboBox(132, 114, 404);
        _donutCharStyleComboBox.Items.Add(new KeyedChoice("Classic", "Klasik (.,-~:;=!*#$@)"));
        _donutCharStyleComboBox.Items.Add(new KeyedChoice("Smooth", "Yumuşak ( .:-=+*#%@)"));
        _donutCharStyleComboBox.Items.Add(new KeyedChoice("Blocks", "Bloklar ( ░▒▓█)"));
        _donutCharStyleComboBox.DrawItem += (_, e) => DrawSimpleDarkComboItem(_donutCharStyleComboBox, e);

        Label donutColorLabel = CreateFieldLabel("Renk Modu:", 14, 156);
        _donutColorModeComboBox = CreateDarkComboBox(132, 152, 404);
        _donutColorModeComboBox.Items.Add(new KeyedChoice("ThemeGradient", "Tema Geçişi (İkincil → Birincil)"));
        _donutColorModeComboBox.Items.Add(new KeyedChoice("SolidPrimary", "Tek Ana Renk"));
        _donutColorModeComboBox.Items.Add(new KeyedChoice("DepthFade", "Derinlik Solması (Z-Buffer)"));
        _donutColorModeComboBox.DrawItem += (_, e) => DrawSimpleDarkComboItem(_donutColorModeComboBox, e);

        _donutParamsCard.Controls.Add(donutSpeedLabel);
        _donutParamsCard.Controls.Add(_donutSpeedTrackBar);
        _donutParamsCard.Controls.Add(_donutSpeedValueLabel);
        _donutParamsCard.Controls.Add(donutScaleLabel);
        _donutParamsCard.Controls.Add(_donutScaleTrackBar);
        _donutParamsCard.Controls.Add(_donutScaleValueLabel);
        _donutParamsCard.Controls.Add(donutCharLabel);
        _donutParamsCard.Controls.Add(_donutCharStyleComboBox);
        _donutParamsCard.Controls.Add(donutColorLabel);
        _donutParamsCard.Controls.Add(_donutColorModeComboBox);

        // --- Dynamic Panel B: Fire Ayarları ---
        _fireParamsCard = CreateSectionCard("ASCII ATEŞ (FIRE) AYARLARI", 552, 236);
        _fireParamsCard.Location = new Point(14, effectMainCard.Bottom + 12);

        Label fireIntLabel = CreateFieldLabel("Yoğunluk:", 14, 38);
        _fireIntensityValueLabel = CreateValueLabel(472, 37, 64, "%85");
        _fireIntensityTrackBar = CreateDarkTrackBar(128, 32, 338, 40, 100, 10);
        _fireIntensityTrackBar.ValueChanged += (_, _) => _fireIntensityValueLabel.Text = $"%{_fireIntensityTrackBar.Value}";

        Label fireWindLabel = CreateFieldLabel("Rüzgar:", 14, 78);
        _fireWindValueLabel = CreateValueLabel(472, 77, 64, "0");
        _fireWindTrackBar = CreateDarkTrackBar(128, 72, 338, AppSettings.MinFireWind, AppSettings.MaxFireWind, 1);
        _fireWindTrackBar.ValueChanged += (_, _) =>
        {
            int w = _fireWindTrackBar.Value;
            _fireWindValueLabel.Text = w > 0 ? $"+{w}" : w.ToString(CultureInfo.InvariantCulture);
        };

        Label fireTurbLabel = CreateFieldLabel("Türbülans:", 14, 118);
        _fireTurbulenceValueLabel = CreateValueLabel(472, 117, 64, "2");
        _fireTurbulenceTrackBar = CreateDarkTrackBar(128, 112, 338, AppSettings.MinFireTurbulence, AppSettings.MaxFireTurbulence, 1);
        _fireTurbulenceTrackBar.ValueChanged += (_, _) =>
            _fireTurbulenceValueLabel.Text = _fireTurbulenceTrackBar.Value.ToString(CultureInfo.InvariantCulture);

        Label fireColorLabel = CreateFieldLabel("Renk Paleti:", 14, 158);
        _fireColorModeComboBox = CreateDarkComboBox(132, 154, 404);
        _fireColorModeComboBox.Items.Add(new KeyedChoice("Classic", "Klasik Ateş (Kırmızı → Turuncu → Sarı → Beyaz)"));
        _fireColorModeComboBox.Items.Add(new KeyedChoice("Theme", "Aktif Tema Paleti"));
        _fireColorModeComboBox.Items.Add(new KeyedChoice("BluePlasma", "Mavi Plazma (Lacivert → Mavi → Camgöbeği)"));
        _fireColorModeComboBox.Items.Add(new KeyedChoice("Emerald", "Zümrüt Alev (Koyu Yeşil → Parlak Yeşil)"));
        _fireColorModeComboBox.DrawItem += (_, e) => DrawSimpleDarkComboItem(_fireColorModeComboBox, e);

        Label fireCharLabel = CreateFieldLabel("Karakter Seti:", 14, 196);
        _fireCharStyleComboBox = CreateDarkComboBox(132, 192, 404);
        _fireCharStyleComboBox.Items.Add(new KeyedChoice("Classic", "Klasik ( .:-=+*#%@)"));
        _fireCharStyleComboBox.Items.Add(new KeyedChoice("Blocks", "Bloklar ( ░▒▓█)"));
        _fireCharStyleComboBox.Items.Add(new KeyedChoice("Minimal", "Minimal ( .,:;xX&)"));
        _fireCharStyleComboBox.DrawItem += (_, e) => DrawSimpleDarkComboItem(_fireCharStyleComboBox, e);

        _fireParamsCard.Controls.Add(fireIntLabel);
        _fireParamsCard.Controls.Add(_fireIntensityTrackBar);
        _fireParamsCard.Controls.Add(_fireIntensityValueLabel);
        _fireParamsCard.Controls.Add(fireWindLabel);
        _fireParamsCard.Controls.Add(_fireWindTrackBar);
        _fireParamsCard.Controls.Add(_fireWindValueLabel);
        _fireParamsCard.Controls.Add(fireTurbLabel);
        _fireParamsCard.Controls.Add(_fireTurbulenceTrackBar);
        _fireParamsCard.Controls.Add(_fireTurbulenceValueLabel);
        _fireParamsCard.Controls.Add(fireColorLabel);
        _fireParamsCard.Controls.Add(_fireColorModeComboBox);
        _fireParamsCard.Controls.Add(fireCharLabel);
        _fireParamsCard.Controls.Add(_fireCharStyleComboBox);

        effectsTab.Controls.Add(effectMainCard);
        effectsTab.Controls.Add(_donutParamsCard);
        effectsTab.Controls.Add(_fireParamsCard);

        // =====================================================================
        // TAB 2 — GÖRÜNÜM & RENKLER
        // =====================================================================
        Panel themeTopCard = CreateSectionCard("TEMA VE WİDGET OPAKLIĞI", 552, 108);
        themeTopCard.Location = new Point(14, 10);

        Label themeLabel = CreateFieldLabel("Renk Teması:", 14, 33);
        _themeComboBox = CreateDarkComboBox(132, 29, 404);
        _themeComboBox.MaxDropDownItems = 14;
        for (int i = 0; i < ColorThemeInfo.AllThemes.Count; i++)
        {
            _themeComboBox.Items.Add(new ThemeChoice(ColorThemeInfo.AllThemes[i]));
        }
        _themeComboBox.DrawItem += OnThemeComboDrawItem;
        _themeComboBox.SelectedIndexChanged += OnThemeSelectionChanged;

        Label opacityLabel = CreateFieldLabel("Widget Opaklığı:", 14, 70);
        _widgetOpacityValueLabel = CreateValueLabel(472, 69, 64, "%82");
        _widgetOpacityTrackBar = CreateDarkTrackBar(
            128, 64, 338,
            AppSettings.MinWidgetBgOpacity,
            AppSettings.MaxWidgetBgOpacity,
            10);
        _widgetOpacityTrackBar.ValueChanged += OnWidgetOpacityChanged;

        themeTopCard.Controls.Add(themeLabel);
        themeTopCard.Controls.Add(_themeComboBox);
        themeTopCard.Controls.Add(opacityLabel);
        themeTopCard.Controls.Add(_widgetOpacityTrackBar);
        themeTopCard.Controls.Add(_widgetOpacityValueLabel);

        Panel paletteCard = CreateSectionCard("MANUEL RENK PALETİ VE CANLI ÖNİZLEME", 552, 296);
        paletteCard.Location = new Point(14, themeTopCard.Bottom + 12);

        _bgColorRow = CreateColorRoleRow(paletteCard, "Arka Plan:", 34, CustomPaletteSettings.DefaultBackground);
        _widgetBgColorRow = CreateColorRoleRow(paletteCard, "Widget Zemini:", 68, CustomPaletteSettings.DefaultWidgetBg);
        _primaryColorRow = CreateColorRoleRow(paletteCard, "Birincil Vurgu:", 102, CustomPaletteSettings.DefaultPrimaryAccent);
        _secondaryColorRow = CreateColorRoleRow(paletteCard, "İkincil Vurgu:", 136, CustomPaletteSettings.DefaultSecondaryAccent);
        _textColorRow = CreateColorRoleRow(paletteCard, "Ana Metin:", 170, CustomPaletteSettings.DefaultText);
        _mutedColorRow = CreateColorRoleRow(paletteCard, "Soluk Metin:", 204, CustomPaletteSettings.DefaultMuted);

        _allColorRows =
        [
            _bgColorRow,
            _widgetBgColorRow,
            _primaryColorRow,
            _secondaryColorRow,
            _textColorRow,
            _mutedColorRow
        ];

        Label previewCaption = new()
        {
            Text = "Canlı Mini Önizleme",
            Location = new Point(282, 32),
            Width = 252,
            Height = 18,
            ForeColor = TextMuted,
            BackColor = SurfaceDark,
            Font = _smallFont
        };

        _miniPreviewPanel = new MiniPreviewPanel(_monoSmallFont)
        {
            Location = new Point(282, 54),
            Size = new Size(254, 174)
        };

        _copyThemeButton = CreateStyledButton("Seçili Temadan Kopyala", 14, 250, 176, 30, isPrimary: false);
        _copyThemeButton.Click += OnCopyFromThemeClicked;

        _resetPaletteButton = CreateStyledButton("Varsayılana Sıfırla", 198, 250, 146, 30, isPrimary: false);
        _resetPaletteButton.Click += OnResetPaletteClicked;

        paletteCard.Controls.Add(previewCaption);
        paletteCard.Controls.Add(_miniPreviewPanel);
        paletteCard.Controls.Add(_copyThemeButton);
        paletteCard.Controls.Add(_resetPaletteButton);

        appearanceTab.Controls.Add(themeTopCard);
        appearanceTab.Controls.Add(paletteCard);

        // =====================================================================
        // TAB 3 — WİDGET & SİSTEM
        // =====================================================================
        Panel weatherCard = CreateSectionCard("HAVA DURUMU (OPEN-METEO)", 552, 86);
        weatherCard.Location = new Point(14, 10);

        Label cityLabel = CreateFieldLabel("Şehir Adı:", 14, 32);
        _cityTextBox = new TextBox
        {
            Location = new Point(132, 29),
            Width = 404,
            BackColor = InputDark,
            ForeColor = TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = _uiFont,
            PlaceholderText = "Örn: Istanbul, Ankara, Izmir..."
        };

        _coordsHintLabel = new Label
        {
            Location = new Point(132, 58),
            Width = 404,
            Height = 18,
            ForeColor = TextMuted,
            BackColor = SurfaceDark,
            Font = _smallFont
        };

        weatherCard.Controls.Add(cityLabel);
        weatherCard.Controls.Add(_cityTextBox);
        weatherCard.Controls.Add(_coordsHintLabel);

        Panel widgetsCard = CreateSectionCard("MASAÜSTÜ WİDGET'LARI", 552, 60);
        widgetsCard.Location = new Point(14, weatherCard.Bottom + 10);

        _clockCheckBox = CreateStyledCheckBox("Saat", 16, 30);
        _weatherCheckBox = CreateStyledCheckBox("Hava Durumu", 124, 30);
        _mediaCheckBox = CreateStyledCheckBox("Medya (SMTC)", 276, 30);
        _notesCheckBox = CreateStyledCheckBox("Notlar", 432, 30);

        widgetsCard.Controls.Add(_clockCheckBox);
        widgetsCard.Controls.Add(_weatherCheckBox);
        widgetsCard.Controls.Add(_mediaCheckBox);
        widgetsCard.Controls.Add(_notesCheckBox);

        Panel layoutCard = CreateSectionCard("WİDGET DÜZENİ", 552, 160);
        layoutCard.Location = new Point(14, widgetsCard.Bottom + 10);

        Label posLabel = CreateFieldLabel("Konum:", 14, 34);
        _widgetPositionComboBox = CreateDarkComboBox(132, 30, 404);
        _widgetPositionComboBox.MaxDropDownItems = 8;
        for (int i = 0; i < WidgetLayoutInfo.AllPositions.Count; i++)
        {
            WidgetPosition pos = WidgetLayoutInfo.AllPositions[i];
            _widgetPositionComboBox.Items.Add(new PositionChoice(pos, WidgetLayoutInfo.GetPositionDisplayName(pos)));
        }
        _widgetPositionComboBox.DrawItem += (_, e) => DrawSimpleDarkComboItem(_widgetPositionComboBox, e);

        Label orderLabel = CreateFieldLabel("Sıralama:", 14, 70);
        _widgetOrderListBox = new ListBox
        {
            Location = new Point(132, 66),
            Width = 294,
            Height = 82,
            BackColor = InputDark,
            ForeColor = TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 20,
            IntegralHeight = false,
            Font = _uiFont
        };
        _widgetOrderListBox.DrawItem += OnWidgetOrderDrawItem;
        _widgetOrderListBox.SelectedIndexChanged += (_, _) => UpdateOrderButtonStates();

        _moveWidgetUpButton = CreateStyledButton("Yukarı ▲", 436, 66, 100, 36, isPrimary: false);
        _moveWidgetUpButton.Click += (_, _) => MoveSelectedWidget(-1);

        _moveWidgetDownButton = CreateStyledButton("Aşağı ▼", 436, 112, 100, 36, isPrimary: false);
        _moveWidgetDownButton.Click += (_, _) => MoveSelectedWidget(1);

        layoutCard.Controls.Add(posLabel);
        layoutCard.Controls.Add(_widgetPositionComboBox);
        layoutCard.Controls.Add(orderLabel);
        layoutCard.Controls.Add(_widgetOrderListBox);
        layoutCard.Controls.Add(_moveWidgetUpButton);
        layoutCard.Controls.Add(_moveWidgetDownButton);

        Panel systemCard = CreateSectionCard("SİSTEM", 552, 58);
        systemCard.Location = new Point(14, layoutCard.Bottom + 10);

        _startupCheckBox = CreateStyledCheckBox("Windows ile birlikte başlat", 16, 28);
        systemCard.Controls.Add(_startupCheckBox);

        widgetsTab.Controls.Add(weatherCard);
        widgetsTab.Controls.Add(widgetsCard);
        widgetsTab.Controls.Add(layoutCard);
        widgetsTab.Controls.Add(systemCard);

        _tabControl.TabPages.Add(effectsTab);
        _tabControl.TabPages.Add(appearanceTab);
        _tabControl.TabPages.Add(widgetsTab);

        // =====================================================================
        // FIXED FOOTER
        // =====================================================================
        Panel footerPanel = new()
        {
            Dock = DockStyle.Bottom,
            Height = 56,
            BackColor = BgDark
        };

        Panel footerSeparator = new()
        {
            Dock = DockStyle.Top,
            Height = 1,
            BackColor = BorderMuted
        };

        _statusLabel = new Label
        {
            Location = new Point(16, 19),
            Width = 340,
            Height = 20,
            ForeColor = TextMuted,
            BackColor = BgDark,
            Font = _smallFont,
            AutoEllipsis = true,
            Text = "Değişiklikler tüm monitörlere anında uygulanır."
        };

        _applySaveButton = CreateStyledButton("Uygula / Kaydet", 364, 13, 134, 30, isPrimary: true);
        _applySaveButton.Click += OnApplySaveClicked;

        _cancelButton = CreateStyledButton("İptal", 506, 13, 78, 30, isPrimary: false);
        _cancelButton.Click += (_, _) => Close();

        footerPanel.Controls.Add(footerSeparator);
        footerPanel.Controls.Add(_statusLabel);
        footerPanel.Controls.Add(_applySaveButton);
        footerPanel.Controls.Add(_cancelButton);

        Controls.Add(_tabControl);
        Controls.Add(footerPanel);
        Controls.Add(headerLabel);

        AcceptButton = _applySaveButton;
        CancelButton = _cancelButton;
        KeyDown += OnSettingsKeyDown;
        FormClosed += OnSettingsFormClosed;

        LoadSettingsIntoControls(_baseSettings);
    }

    public void SyncFromSettings(AppSettings settings)
    {
        if (IsDisposed || _isApplying)
        {
            return;
        }

        _baseSettings = settings.Clone();
        if (_baseSettings.Theme != ColorTheme.Custom)
        {
            _lastPresetTheme = _baseSettings.Theme;
        }

        LoadSettingsIntoControls(_baseSettings);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        EnableDarkTitleBar();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _monoHeaderFont.Dispose();
            _monoFont.Dispose();
            _monoSmallFont.Dispose();
            _uiFont.Dispose();
            _smallFont.Dispose();
        }

        base.Dispose(disposing);
    }

    private void LoadSettingsIntoControls(AppSettings settings)
    {
        _suppressEvents = true;
        try
        {
            // Tab 1: Effects & Params
            SelectEffectInCombo(settings.Effect);
            _gifPathTextBox.Text = settings.CustomGifPath;

            int clampedFps = Math.Clamp(settings.TargetFps, AppSettings.MinFps, AppSettings.MaxFps);
            _fpsTrackBar.Value = clampedFps;
            _fpsValueLabel.Text = $"{clampedFps} FPS";

            int donutSpeedTicks = Math.Clamp((int)Math.Round(settings.DonutSpeed * 10.0), 2, 30);
            _donutSpeedTrackBar.Value = donutSpeedTicks;
            _donutSpeedValueLabel.Text = string.Create(CultureInfo.InvariantCulture, $"{donutSpeedTicks / 10.0:0.0}x");

            int donutScaleTicks = Math.Clamp((int)Math.Round(settings.DonutScale * 100.0), 50, 160);
            _donutScaleTrackBar.Value = donutScaleTicks;
            _donutScaleValueLabel.Text = string.Create(CultureInfo.InvariantCulture, $"{donutScaleTicks / 100.0:0.00}x");

            SelectKeyedChoice(_donutCharStyleComboBox, settings.DonutCharStyle);
            SelectKeyedChoice(_donutColorModeComboBox, settings.DonutColorMode);

            int fireIntTicks = Math.Clamp((int)Math.Round(settings.FireIntensity * 100.0), 40, 100);
            _fireIntensityTrackBar.Value = fireIntTicks;
            _fireIntensityValueLabel.Text = $"%{fireIntTicks}";

            int fireWind = Math.Clamp(settings.FireWind, AppSettings.MinFireWind, AppSettings.MaxFireWind);
            _fireWindTrackBar.Value = fireWind;
            _fireWindValueLabel.Text = fireWind > 0 ? $"+{fireWind}" : fireWind.ToString(CultureInfo.InvariantCulture);

            int fireTurb = Math.Clamp(settings.FireTurbulence, AppSettings.MinFireTurbulence, AppSettings.MaxFireTurbulence);
            _fireTurbulenceTrackBar.Value = fireTurb;
            _fireTurbulenceValueLabel.Text = fireTurb.ToString(CultureInfo.InvariantCulture);

            SelectKeyedChoice(_fireColorModeComboBox, settings.FireColorMode);
            SelectKeyedChoice(_fireCharStyleComboBox, settings.FireCharStyle);

            // Tab 2: Theme, Opacity & Custom Palette
            SelectThemeInCombo(settings.Theme);
            if (settings.Theme != ColorTheme.Custom)
            {
                _lastPresetTheme = settings.Theme;
            }

            int clampedOpacity = Math.Clamp(settings.WidgetBgOpacity, AppSettings.MinWidgetBgOpacity, AppSettings.MaxWidgetBgOpacity);
            _widgetOpacityTrackBar.Value = clampedOpacity;
            _widgetOpacityValueLabel.Text = $"%{clampedOpacity}";

            CustomPaletteSettings custom = settings.CustomPalette ?? new CustomPaletteSettings();
            custom.Normalize();
            ApplyCustomPaletteToRows(custom);

            // Tab 3: Weather, Widgets, Layout & System
            _cityTextBox.Text = settings.WeatherCity;
            UpdateCoordsHint(settings.Latitude, settings.Longitude);

            _clockCheckBox.Checked = settings.ShowClock;
            _weatherCheckBox.Checked = settings.ShowWeather;
            _mediaCheckBox.Checked = settings.ShowMedia;
            _notesCheckBox.Checked = settings.ShowNotes;

            SelectPositionInCombo(settings.WidgetPosition);
            LoadWidgetOrderList(settings.WidgetOrder);

            _startupCheckBox.Checked = settings.StartWithWindows;
        }
        finally
        {
            _suppressEvents = false;
        }

        UpdateEffectParameterPanels();
        UpdateMiniPreview();
        UpdateOrderButtonStates();
    }

    private void ApplyCustomPaletteToRows(CustomPaletteSettings palette)
    {
        _bgColorRow.SetHex(palette.Background);
        _widgetBgColorRow.SetHex(palette.WidgetBg);
        _primaryColorRow.SetHex(palette.PrimaryAccent);
        _secondaryColorRow.SetHex(palette.SecondaryAccent);
        _textColorRow.SetHex(palette.Text);
        _mutedColorRow.SetHex(palette.Muted);
    }

    private CustomPaletteSettings ReadCustomPaletteFromRows()
    {
        CustomPaletteSettings p = new()
        {
            Background = _bgColorRow.CurrentHex,
            WidgetBg = _widgetBgColorRow.CurrentHex,
            PrimaryAccent = _primaryColorRow.CurrentHex,
            SecondaryAccent = _secondaryColorRow.CurrentHex,
            Text = _textColorRow.CurrentHex,
            Muted = _mutedColorRow.CurrentHex
        };
        p.Normalize();
        return p;
    }

    private ThemePalette BuildCurrentPreviewPalette()
    {
        ColorTheme theme = GetSelectedTheme();
        CustomPaletteSettings custom = ReadCustomPaletteFromRows();
        return ColorThemeInfo.ResolvePalette(theme, custom, _widgetOpacityTrackBar.Value);
    }

    private void UpdateMiniPreview()
    {
        ColorTheme theme = GetSelectedTheme();
        CustomPaletteSettings hexSource = theme == ColorTheme.Custom
            ? ReadCustomPaletteFromRows()
            : ColorThemeInfo.GetBaseHexPalette(theme);

        _miniPreviewPanel.UpdatePreview(hexSource, _widgetOpacityTrackBar.Value);
        _themeComboBox.Invalidate();
    }

    private void TriggerLivePalettePreview(string? statusText = null)
    {
        ThemePalette palette = BuildCurrentPreviewPalette();
        UpdateMiniPreview();
        _onPalettePreview(palette);

        if (!string.IsNullOrEmpty(statusText))
        {
            Color accent = ColorThemeInfo.ParseHexColor(palette.PrimaryAccent, AccentGreen);
            SetStatus(statusText, accent);
        }
    }

    private void UpdateEffectParameterPanels()
    {
        AsciiEffect selected = GetSelectedEffect();
        _donutParamsCard.Visible = selected == AsciiEffect.SpinningDonut;
        _fireParamsCard.Visible = selected == AsciiEffect.Fire;
    }

    private AsciiEffect GetSelectedEffect()
    {
        return _effectComboBox.SelectedItem is EffectChoice ec ? ec.Effect : _baseSettings.Effect;
    }

    private ColorTheme GetSelectedTheme()
    {
        return _themeComboBox.SelectedItem is ThemeChoice tc ? tc.Theme : _baseSettings.Theme;
    }

    private static string GetSelectedKeyedChoice(ComboBox comboBox, string fallback)
    {
        return comboBox.SelectedItem is KeyedChoice kc ? kc.Key : fallback;
    }

    private static void SelectKeyedChoice(ComboBox comboBox, string key)
    {
        for (int i = 0; i < comboBox.Items.Count; i++)
        {
            if (comboBox.Items[i] is KeyedChoice kc && string.Equals(kc.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                comboBox.SelectedIndex = i;
                return;
            }
        }

        if (comboBox.Items.Count > 0)
        {
            comboBox.SelectedIndex = 0;
        }
    }

    private void SelectEffectInCombo(AsciiEffect effect)
    {
        for (int i = 0; i < _effectComboBox.Items.Count; i++)
        {
            if (_effectComboBox.Items[i] is EffectChoice choice && choice.Effect == effect)
            {
                _effectComboBox.SelectedIndex = i;
                return;
            }
        }

        if (_effectComboBox.Items.Count > 0)
        {
            _effectComboBox.SelectedIndex = 0;
        }
    }

    private void SelectThemeInCombo(ColorTheme theme)
    {
        for (int i = 0; i < _themeComboBox.Items.Count; i++)
        {
            if (_themeComboBox.Items[i] is ThemeChoice choice && choice.Theme == theme)
            {
                _themeComboBox.SelectedIndex = i;
                return;
            }
        }

        if (_themeComboBox.Items.Count > 0)
        {
            _themeComboBox.SelectedIndex = 0;
        }
    }

    private void SelectPositionInCombo(WidgetPosition position)
    {
        for (int i = 0; i < _widgetPositionComboBox.Items.Count; i++)
        {
            if (_widgetPositionComboBox.Items[i] is PositionChoice choice && choice.Position == position)
            {
                _widgetPositionComboBox.SelectedIndex = i;
                return;
            }
        }

        if (_widgetPositionComboBox.Items.Count > 0)
        {
            _widgetPositionComboBox.SelectedIndex = 0;
        }
    }

    private void LoadWidgetOrderList(IEnumerable<string> order)
    {
        List<string> normalized = WidgetLayoutInfo.NormalizeOrder(order);
        _widgetOrderListBox.BeginUpdate();
        try
        {
            _widgetOrderListBox.Items.Clear();
            for (int i = 0; i < normalized.Count; i++)
            {
                string id = normalized[i];
                _widgetOrderListBox.Items.Add(new WidgetOrderItem(id, WidgetLayoutInfo.GetWidgetDisplayName(id)));
            }

            if (_widgetOrderListBox.Items.Count > 0)
            {
                _widgetOrderListBox.SelectedIndex = 0;
            }
        }
        finally
        {
            _widgetOrderListBox.EndUpdate();
        }
    }

    private void MoveSelectedWidget(int delta)
    {
        int currentIndex = _widgetOrderListBox.SelectedIndex;
        if (currentIndex < 0)
        {
            return;
        }

        int targetIndex = currentIndex + delta;
        if (targetIndex < 0 || targetIndex >= _widgetOrderListBox.Items.Count)
        {
            return;
        }

        object item = _widgetOrderListBox.Items[currentIndex];
        _widgetOrderListBox.BeginUpdate();
        try
        {
            _widgetOrderListBox.Items.RemoveAt(currentIndex);
            _widgetOrderListBox.Items.Insert(targetIndex, item);
            _widgetOrderListBox.SelectedIndex = targetIndex;
        }
        finally
        {
            _widgetOrderListBox.EndUpdate();
        }

        _widgetOrderListBox.Invalidate();
        UpdateOrderButtonStates();
    }

    private void UpdateOrderButtonStates()
    {
        int idx = _widgetOrderListBox.SelectedIndex;
        int count = _widgetOrderListBox.Items.Count;
        bool interactive = !_isApplying && idx >= 0 && count > 1;
        _moveWidgetUpButton.Enabled = interactive && idx > 0;
        _moveWidgetDownButton.Enabled = interactive && idx < count - 1;
    }

    private void UpdateCoordsHint(double latitude, double longitude)
    {
        _coordsHintLabel.Text = string.Create(
            CultureInfo.InvariantCulture,
            $"Konum: {latitude:F4}, {longitude:F4}  •  Kaydedince otomatik güncellenir");
    }

    private void OnEffectSelectionChanged(object? sender, EventArgs e)
    {
        UpdateEffectParameterPanels();
    }

    private void OnBrowseGifClicked(object? sender, EventArgs e)
    {
        using OpenFileDialog dialog = new()
        {
            Title = "GIF Dosyası Seç",
            Filter = "GIF Dosyaları (*.gif)|*.gif|Tüm Dosyalar (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        if (!string.IsNullOrWhiteSpace(_gifPathTextBox.Text))
        {
            try
            {
                string? dir = Path.GetDirectoryName(_gifPathTextBox.Text);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    dialog.InitialDirectory = dir;
                }
            }
            catch
            {
                // Ignore invalid initial path.
            }
        }

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _gifPathTextBox.Text = dialog.FileName;
            SelectEffectInCombo(AsciiEffect.CustomGif);
            SetStatus("GIF seçildi. Uygulamak için 'Uygula / Kaydet'e basın.", TextMuted);
        }
    }

    private void OnThemeSelectionChanged(object? sender, EventArgs e)
    {
        if (_suppressEvents)
        {
            return;
        }

        ColorTheme selected = GetSelectedTheme();
        if (selected != ColorTheme.Custom)
        {
            _lastPresetTheme = selected;
        }

        TriggerLivePalettePreview($"Tema önizleniyor: {ColorThemeInfo.GetDisplayName(selected)}");
    }

    private void OnWidgetOpacityChanged(object? sender, EventArgs e)
    {
        _widgetOpacityValueLabel.Text = $"%{_widgetOpacityTrackBar.Value}";
        if (_suppressEvents)
        {
            return;
        }

        TriggerLivePalettePreview();
    }

    private void OnManualColorEdited()
    {
        if (_suppressEvents)
        {
            return;
        }

        // Automatically switch theme selector to Custom whenever any manual color box is edited.
        if (GetSelectedTheme() != ColorTheme.Custom)
        {
            _suppressEvents = true;
            try
            {
                SelectThemeInCombo(ColorTheme.Custom);
            }
            finally
            {
                _suppressEvents = false;
            }
        }

        TriggerLivePalettePreview("Özel renk paleti önizleniyor.");
    }

    private void OnCopyFromThemeClicked(object? sender, EventArgs e)
    {
        ColorTheme sourceTheme = GetSelectedTheme();
        if (sourceTheme == ColorTheme.Custom)
        {
            sourceTheme = _lastPresetTheme;
        }

        CustomPaletteSettings copied = ColorThemeInfo.GetBaseHexPalette(sourceTheme);
        _suppressEvents = true;
        try
        {
            ApplyCustomPaletteToRows(copied);
            SelectThemeInCombo(ColorTheme.Custom);
        }
        finally
        {
            _suppressEvents = false;
        }

        TriggerLivePalettePreview($"'{ColorThemeInfo.GetDisplayName(sourceTheme)}' renkleri özel palete kopyalandı.");
    }

    private void OnResetPaletteClicked(object? sender, EventArgs e)
    {
        _suppressEvents = true;
        try
        {
            ApplyCustomPaletteToRows(new CustomPaletteSettings());
            _widgetOpacityTrackBar.Value = AppSettings.DefaultWidgetBgOpacity;
            _widgetOpacityValueLabel.Text = $"%{AppSettings.DefaultWidgetBgOpacity}";
            SelectThemeInCombo(ColorTheme.Custom);
        }
        finally
        {
            _suppressEvents = false;
        }

        TriggerLivePalettePreview("Özel palet varsayılan Terminal Green tonlarına sıfırlandı.");
    }

    private async void OnApplySaveClicked(object? sender, EventArgs e)
    {
        if (_isApplying || IsDisposed)
        {
            return;
        }

        AppSettings draft = BuildSettingsFromControls();

        if (draft.Effect == AsciiEffect.CustomGif &&
            (string.IsNullOrWhiteSpace(draft.CustomGifPath) || !File.Exists(draft.CustomGifPath)))
        {
            SetStatus("Lütfen geçerli bir .gif dosyası seçin.", WarningAmber);
            return;
        }

        _isApplying = true;
        SetControlsEnabled(false);
        SetStatus("Ayarlar uygulanıyor...", TextMuted);

        try
        {
            SettingsApplyResult result = await _onApplyAsync(
                draft,
                progressMessage =>
                {
                    if (!IsDisposed)
                    {
                        BeginInvoke(() => SetStatus(progressMessage, TextMuted));
                    }
                });

            if (IsDisposed)
            {
                return;
            }

            _baseSettings = result.AppliedSettings.Clone();
            LoadSettingsIntoControls(_baseSettings);
            SetStatus(
                result.StatusMessage,
                result.Success ? AccentGreen : WarningAmber);
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                SetStatus($"Hata: {ex.Message}", WarningAmber);
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                _isApplying = false;
                SetControlsEnabled(true);
            }
        }
    }

    private void OnSettingsKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.S)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            OnApplySaveClicked(this, EventArgs.Empty);
        }
    }

    private void OnSettingsFormClosed(object? sender, FormClosedEventArgs e)
    {
        // Restore persisted theme & opacity if user closed/canceled without saving.
        _onRevertPreview();
    }

    private AppSettings BuildSettingsFromControls()
    {
        WidgetPosition widgetPosition = _widgetPositionComboBox.SelectedItem is PositionChoice pc
            ? pc.Position
            : _baseSettings.WidgetPosition;

        List<string> widgetOrder = new(_widgetOrderListBox.Items.Count);
        for (int i = 0; i < _widgetOrderListBox.Items.Count; i++)
        {
            if (_widgetOrderListBox.Items[i] is WidgetOrderItem item)
            {
                widgetOrder.Add(item.WidgetId);
            }
        }

        string city = string.IsNullOrWhiteSpace(_cityTextBox.Text)
            ? _baseSettings.WeatherCity
            : _cityTextBox.Text.Trim();

        return new AppSettings
        {
            Effect = GetSelectedEffect(),
            CustomGifPath = _gifPathTextBox.Text.Trim(),
            Theme = GetSelectedTheme(),
            CustomPalette = ReadCustomPaletteFromRows(),
            WidgetBgOpacity = _widgetOpacityTrackBar.Value,
            TargetFps = _fpsTrackBar.Value,
            DonutSpeed = Math.Round(_donutSpeedTrackBar.Value / 10.0, 2),
            DonutScale = Math.Round(_donutScaleTrackBar.Value / 100.0, 2),
            DonutCharStyle = GetSelectedKeyedChoice(_donutCharStyleComboBox, AppSettings.DefaultDonutCharStyle),
            DonutColorMode = GetSelectedKeyedChoice(_donutColorModeComboBox, AppSettings.DefaultDonutColorMode),
            FireIntensity = Math.Round(_fireIntensityTrackBar.Value / 100.0, 2),
            FireWind = _fireWindTrackBar.Value,
            FireTurbulence = _fireTurbulenceTrackBar.Value,
            FireColorMode = GetSelectedKeyedChoice(_fireColorModeComboBox, AppSettings.DefaultFireColorMode),
            FireCharStyle = GetSelectedKeyedChoice(_fireCharStyleComboBox, AppSettings.DefaultFireCharStyle),
            WeatherCity = city,
            Latitude = _baseSettings.Latitude,
            Longitude = _baseSettings.Longitude,
            ShowClock = _clockCheckBox.Checked,
            ShowWeather = _weatherCheckBox.Checked,
            ShowMedia = _mediaCheckBox.Checked,
            ShowNotes = _notesCheckBox.Checked,
            WidgetPosition = widgetPosition,
            WidgetOrder = WidgetLayoutInfo.NormalizeOrder(widgetOrder),
            FullscreenPauseExemptProcesses = [.. _baseSettings.FullscreenPauseExemptProcesses],
            StartWithWindows = _startupCheckBox.Checked
        };
    }

    private void SetControlsEnabled(bool enabled)
    {
        _effectComboBox.Enabled = enabled;
        _gifPathTextBox.Enabled = enabled;
        _browseGifButton.Enabled = enabled;
        _fpsTrackBar.Enabled = enabled;
        _donutSpeedTrackBar.Enabled = enabled;
        _donutScaleTrackBar.Enabled = enabled;
        _donutCharStyleComboBox.Enabled = enabled;
        _donutColorModeComboBox.Enabled = enabled;
        _fireIntensityTrackBar.Enabled = enabled;
        _fireWindTrackBar.Enabled = enabled;
        _fireTurbulenceTrackBar.Enabled = enabled;
        _fireColorModeComboBox.Enabled = enabled;
        _fireCharStyleComboBox.Enabled = enabled;

        _themeComboBox.Enabled = enabled;
        _widgetOpacityTrackBar.Enabled = enabled;
        for (int i = 0; i < _allColorRows.Length; i++)
        {
            _allColorRows[i].SetEnabled(enabled);
        }
        _copyThemeButton.Enabled = enabled;
        _resetPaletteButton.Enabled = enabled;

        _cityTextBox.Enabled = enabled;
        _clockCheckBox.Enabled = enabled;
        _weatherCheckBox.Enabled = enabled;
        _mediaCheckBox.Enabled = enabled;
        _notesCheckBox.Enabled = enabled;
        _widgetPositionComboBox.Enabled = enabled;
        _widgetOrderListBox.Enabled = enabled;
        _startupCheckBox.Enabled = enabled;

        _applySaveButton.Enabled = enabled;
        UpdateOrderButtonStates();
    }

    private void SetStatus(string text, Color color)
    {
        _statusLabel.ForeColor = color;
        _statusLabel.Text = text;
    }

    private TabPage CreateDarkTabPage(string title)
    {
        return new TabPage(title)
        {
            BackColor = BgDark,
            ForeColor = TextPrimary,
            UseVisualStyleBackColor = false,
            AutoScroll = true
        };
    }

    private Panel CreateSectionCard(string title, int width, int height)
    {
        Panel card = new()
        {
            Width = width,
            Height = height,
            BackColor = SurfaceDark
        };

        card.Paint += (_, e) =>
        {
            using Pen borderPen = new(BorderMuted, 1f);
            e.Graphics.DrawRectangle(borderPen, 0, 0, card.Width - 1, card.Height - 1);
        };

        Label titleLabel = new()
        {
            Text = $"[ {title} ]",
            Location = new Point(12, 7),
            AutoSize = true,
            ForeColor = AccentGreen,
            BackColor = SurfaceDark,
            Font = _monoFont
        };

        card.Controls.Add(titleLabel);
        return card;
    }

    private ColorRoleRow CreateColorRoleRow(Panel parent, string labelText, int y, string defaultHex)
    {
        Label label = new()
        {
            Text = labelText,
            Location = new Point(14, y + 3),
            Width = 104,
            Height = 20,
            ForeColor = TextPrimary,
            BackColor = SurfaceDark,
            Font = _uiFont
        };

        Button swatchButton = new()
        {
            Location = new Point(122, y),
            Size = new Size(34, 24),
            FlatStyle = FlatStyle.Flat,
            BackColor = ColorThemeInfo.ParseHexColor(defaultHex, BgDark),
            Cursor = Cursors.Hand,
            TabStop = false
        };
        swatchButton.FlatAppearance.BorderColor = BorderMuted;
        swatchButton.FlatAppearance.BorderSize = 1;

        TextBox hexTextBox = new()
        {
            Location = new Point(164, y),
            Width = 96,
            MaxLength = 7,
            BackColor = InputDark,
            ForeColor = TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = _monoFont,
            Text = defaultHex
        };

        ColorRoleRow row = new(swatchButton, hexTextBox, defaultHex, OnManualColorEdited);

        parent.Controls.Add(label);
        parent.Controls.Add(swatchButton);
        parent.Controls.Add(hexTextBox);

        return row;
    }

    private Label CreateFieldLabel(string text, int x, int y)
    {
        return new Label
        {
            Text = text,
            Location = new Point(x, y),
            Width = 112,
            Height = 22,
            ForeColor = TextPrimary,
            BackColor = SurfaceDark,
            Font = _uiFont
        };
    }

    private Label CreateValueLabel(int x, int y, int width, string initialText)
    {
        return new Label
        {
            Location = new Point(x, y),
            Width = width,
            Height = 22,
            TextAlign = ContentAlignment.MiddleRight,
            ForeColor = AccentGreen,
            BackColor = SurfaceDark,
            Font = _monoHeaderFont,
            Text = initialText
        };
    }

    private static TrackBar CreateDarkTrackBar(int x, int y, int width, int min, int max, int tickFrequency)
    {
        return new TrackBar
        {
            Location = new Point(x, y),
            Width = width,
            Minimum = min,
            Maximum = max,
            TickFrequency = tickFrequency,
            SmallChange = 1,
            LargeChange = Math.Max(1, tickFrequency),
            BackColor = SurfaceDark,
            AutoSize = false,
            Height = 32
        };
    }

    private ComboBox CreateDarkComboBox(int x, int y, int width)
    {
        return new ComboBox
        {
            Location = new Point(x, y),
            Width = width,
            DropDownStyle = ComboBoxStyle.DropDownList,
            DrawMode = DrawMode.OwnerDrawFixed,
            FlatStyle = FlatStyle.Flat,
            BackColor = InputDark,
            ForeColor = TextPrimary,
            Font = _uiFont,
            ItemHeight = 22
        };
    }

    private CheckBox CreateStyledCheckBox(string text, int x, int y)
    {
        return new CheckBox
        {
            Text = text,
            Location = new Point(x, y),
            AutoSize = true,
            ForeColor = TextPrimary,
            BackColor = SurfaceDark,
            Font = _uiFont,
            Cursor = Cursors.Hand
        };
    }

    private Button CreateStyledButton(string text, int x, int y, int width, int height, bool isPrimary)
    {
        Button button = new()
        {
            Text = text,
            Location = new Point(x, y),
            Width = width,
            Height = height,
            FlatStyle = FlatStyle.Flat,
            BackColor = isPrimary ? ButtonPrimaryBg : ButtonSecondaryBg,
            ForeColor = TextPrimary,
            Font = _uiFont,
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderColor = isPrimary ? BorderEmerald : BorderMuted;
        button.FlatAppearance.BorderSize = 1;
        return button;
    }

    private void OnEffectComboDrawItem(object? sender, DrawItemEventArgs e)
    {
        DrawSimpleDarkComboItem(_effectComboBox, e);
    }

    private void DrawSimpleDarkComboItem(ComboBox comboBox, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= comboBox.Items.Count)
        {
            return;
        }

        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        Color bg = selected ? Color.FromArgb(0x23, 0x35, 0x2B) : InputDark;
        using SolidBrush bgBrush = new(bg);
        e.Graphics.FillRectangle(bgBrush, e.Bounds);

        string text = comboBox.Items[e.Index]?.ToString() ?? string.Empty;
        TextRenderer.DrawText(
            e.Graphics,
            text,
            _uiFont,
            new Rectangle(e.Bounds.X + 6, e.Bounds.Y + 1, e.Bounds.Width - 10, e.Bounds.Height - 2),
            selected ? AccentGreen : TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private void OnThemeComboDrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _themeComboBox.Items.Count)
        {
            return;
        }

        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        Color bg = selected ? Color.FromArgb(0x28, 0x2E, 0x38) : InputDark;
        using SolidBrush bgBrush = new(bg);
        e.Graphics.FillRectangle(bgBrush, e.Bounds);

        if (_themeComboBox.Items[e.Index] is ThemeChoice choice)
        {
            CustomPaletteSettings? custom = choice.Theme == ColorTheme.Custom ? ReadCustomPaletteFromRows() : null;
            Color bgColor = ColorThemeInfo.GetBackgroundColor(choice.Theme, custom);
            Color primaryColor = ColorThemeInfo.GetPrimaryColor(choice.Theme, custom);
            Color secondaryColor = ColorThemeInfo.GetSecondaryColor(choice.Theme, custom);

            int swatchY = e.Bounds.Y + 5;
            using SolidBrush b0 = new(bgColor);
            using SolidBrush b1 = new(primaryColor);
            using SolidBrush b2 = new(secondaryColor);
            using Pen swatchBorder = new(BorderMuted, 1f);

            e.Graphics.FillRectangle(b0, e.Bounds.X + 6, swatchY, 10, 12);
            e.Graphics.DrawRectangle(swatchBorder, e.Bounds.X + 6, swatchY, 10, 12);
            e.Graphics.FillRectangle(b1, e.Bounds.X + 18, swatchY, 10, 12);
            e.Graphics.FillRectangle(b2, e.Bounds.X + 30, swatchY, 10, 12);

            TextRenderer.DrawText(
                e.Graphics,
                choice.Label,
                _uiFont,
                new Rectangle(e.Bounds.X + 46, e.Bounds.Y + 1, e.Bounds.Width - 52, e.Bounds.Height - 2),
                selected ? primaryColor : TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    private void OnWidgetOrderDrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _widgetOrderListBox.Items.Count)
        {
            return;
        }

        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        Color bg = selected ? Color.FromArgb(0x23, 0x35, 0x2B) : InputDark;
        using SolidBrush bgBrush = new(bg);
        e.Graphics.FillRectangle(bgBrush, e.Bounds);

        string label = _widgetOrderListBox.Items[e.Index]?.ToString() ?? string.Empty;
        string displayText = $"{e.Index + 1}. {label}";
        TextRenderer.DrawText(
            e.Graphics,
            displayText,
            _uiFont,
            new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 12, e.Bounds.Height),
            selected ? AccentGreen : TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private void EnableDarkTitleBar()
    {
        try
        {
            int useDark = 1;
            _ = DwmSetWindowAttribute(Handle, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int));
        }
        catch
        {
            // Older Windows versions ignore dark title bar attribute.
        }
    }

    private static Font CreateFont(string preferredFamily, string fallbackFamily, float size, FontStyle style)
    {
        try
        {
            return new Font(preferredFamily, size, style);
        }
        catch
        {
            return new Font(fallbackFamily, size, style);
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private sealed record EffectChoice(AsciiEffect Effect, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record ThemeChoice(ColorTheme Theme)
    {
        public string Label => ColorThemeInfo.GetDisplayName(Theme);
        public override string ToString() => Label;
    }

    private sealed record PositionChoice(WidgetPosition Position, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record WidgetOrderItem(string WidgetId, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record KeyedChoice(string Key, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>
    /// Bidirectional color picker swatch + #RRGGBB hex TextBox binding.
    /// </summary>
    private sealed class ColorRoleRow
    {
        private readonly Button _swatchButton;
        private readonly TextBox _hexTextBox;
        private readonly string _fallbackHex;
        private readonly Action _onUserChanged;
        private bool _updating;

        public ColorRoleRow(Button swatchButton, TextBox hexTextBox, string fallbackHex, Action onUserChanged)
        {
            _swatchButton = swatchButton;
            _hexTextBox = hexTextBox;
            _fallbackHex = fallbackHex;
            _onUserChanged = onUserChanged;
            CurrentHex = fallbackHex;

            _swatchButton.Click += OnSwatchClicked;
            _hexTextBox.TextChanged += OnHexTextChanged;
            _hexTextBox.Leave += OnHexTextLeave;
        }

        public string CurrentHex { get; private set; }

        public void SetHex(string hex)
        {
            string normalized = CustomPaletteSettings.NormalizeHexOrDefault(hex, _fallbackHex);
            _updating = true;
            try
            {
                CurrentHex = normalized;
                _hexTextBox.Text = normalized;
                _hexTextBox.ForeColor = TextPrimary;
                _swatchButton.BackColor = ColorThemeInfo.ParseHexColor(normalized, BgDark);
            }
            finally
            {
                _updating = false;
            }
        }

        public void SetEnabled(bool enabled)
        {
            _swatchButton.Enabled = enabled;
            _hexTextBox.Enabled = enabled;
        }

        private void OnSwatchClicked(object? sender, EventArgs e)
        {
            using ColorDialog dialog = new()
            {
                AllowFullOpen = true,
                FullOpen = true,
                Color = ColorThemeInfo.ParseHexColor(CurrentHex, BgDark)
            };

            if (dialog.ShowDialog(_swatchButton.FindForm()) == DialogResult.OK)
            {
                string pickedHex = ColorThemeInfo.ToHexString(dialog.Color);
                SetHex(pickedHex);
                _onUserChanged();
            }
        }

        private void OnHexTextChanged(object? sender, EventArgs e)
        {
            if (_updating)
            {
                return;
            }

            if (CustomPaletteSettings.TryNormalizeHex(_hexTextBox.Text, out string normalized))
            {
                CurrentHex = normalized;
                _hexTextBox.ForeColor = TextPrimary;
                _swatchButton.BackColor = ColorThemeInfo.ParseHexColor(normalized, BgDark);
                _onUserChanged();
            }
            else
            {
                _hexTextBox.ForeColor = WarningAmber;
            }
        }

        private void OnHexTextLeave(object? sender, EventArgs e)
        {
            // Canonicalize or restore last valid #RRGGBB when focus leaves.
            SetHex(CurrentHex);
        }
    }

    /// <summary>
    /// Double-buffered dark terminal mini preview reflecting live palette colors and widget opacity.
    /// </summary>
    private sealed class MiniPreviewPanel : Panel
    {
        private readonly Font _font;
        private Color _bg = Color.FromArgb(0x0D, 0x11, 0x17);
        private Color _widgetBg = Color.FromArgb(0x0D, 0x11, 0x17);
        private Color _primary = Color.FromArgb(0x00, 0xFF, 0x41);
        private Color _secondary = Color.FromArgb(0x2E, 0xA0, 0x43);
        private Color _text = Color.FromArgb(0xE6, 0xED, 0xF3);
        private Color _muted = Color.FromArgb(0x8B, 0x94, 0x9E);
        private int _opacity = 82;

        public MiniPreviewPanel(Font font)
        {
            _font = font;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public void UpdatePreview(CustomPaletteSettings palette, int opacityPercent)
        {
            _bg = ColorThemeInfo.ParseHexColor(palette.Background, Color.FromArgb(0x0D, 0x11, 0x17));
            _widgetBg = ColorThemeInfo.ParseHexColor(palette.WidgetBg, _bg);
            _primary = ColorThemeInfo.ParseHexColor(palette.PrimaryAccent, Color.FromArgb(0x00, 0xFF, 0x41));
            _secondary = ColorThemeInfo.ParseHexColor(palette.SecondaryAccent, Color.FromArgb(0x2E, 0xA0, 0x43));
            _text = ColorThemeInfo.ParseHexColor(palette.Text, Color.FromArgb(0xE6, 0xED, 0xF3));
            _muted = ColorThemeInfo.ParseHexColor(palette.Muted, Color.FromArgb(0x8B, 0x94, 0x9E));
            _opacity = Math.Clamp(opacityPercent, 0, 100);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle rect = new(0, 0, Width - 1, Height - 1);

            // 1. Desktop background + subtle decorative ASCII pattern
            using (SolidBrush bgBrush = new(_bg))
            {
                g.FillRectangle(bgBrush, ClientRectangle);
            }

            Color faintSec = Color.FromArgb(95, _secondary);
            Color faintPri = Color.FromArgb(135, _primary);
            TextRenderer.DrawText(g, "0 1 : . ~ + * # @ 0 1", _font, new Point(10, 10), faintSec);
            TextRenderer.DrawText(g, "  * .  : = +  ~  1 0 ", _font, new Point(10, 28), faintPri);
            TextRenderer.DrawText(g, ".:  # %  +  - .  *  :", _font, new Point(10, 146), faintSec);

            // 2. Semi-transparent terminal widget card
            Rectangle widgetRect = new(16, 36, Width - 32, 104);
            int alpha = (int)Math.Round(_opacity * 2.55);
            using (SolidBrush widgetBrush = new(Color.FromArgb(alpha, _widgetBg)))
            {
                g.FillRectangle(widgetBrush, widgetRect);
            }

            using (Pen borderPen = new(_secondary, 1f))
            {
                g.DrawRectangle(borderPen, widgetRect);
            }

            // Widget content rows
            TextRenderer.DrawText(g, "┌─[ ÖNİZLEME ]─────────┐", _font, new Point(widgetRect.X + 8, widgetRect.Y + 8), _secondary);
            TextRenderer.DrawText(g, "[ ÖNİZLEME ]", _font, new Point(widgetRect.X + 26, widgetRect.Y + 8), _primary);
            TextRenderer.DrawText(g, "12:34:56  •  22.4°C", _font, new Point(widgetRect.X + 14, widgetRect.Y + 30), _text);
            TextRenderer.DrawText(g, "██████████░░░░  68%", _font, new Point(widgetRect.X + 14, widgetRect.Y + 52), _primary);
            TextRenderer.DrawText(g, $"Opaklık: %{_opacity}  (Soluk)", _font, new Point(widgetRect.X + 14, widgetRect.Y + 74), _muted);

            // Outer frame
            using Pen framePen = new(BorderMuted, 1f);
            g.DrawRectangle(framePen, rect);
        }
    }

    /// <summary>
    /// Custom-painted dark TabControl eliminating bright Win32 borders and highlighting the active tab.
    /// </summary>
    private sealed class DarkTabControl : TabControl
    {
        private readonly Font _tabFont;

        public DarkTabControl(Font tabFont)
        {
            _tabFont = tabFont;
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            SizeMode = TabSizeMode.Fixed;
            ItemSize = new Size(164, 34);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush bgBrush = new(BgDark))
            {
                g.FillRectangle(bgBrush, ClientRectangle);
            }

            // Tab strip background
            int stripHeight = ItemSize.Height + 4;
            using (SolidBrush stripBrush = new(SurfaceDark))
            {
                g.FillRectangle(stripBrush, 0, 0, Width, stripHeight);
            }

            using (Pen sepPen = new(BorderMuted, 1f))
            {
                g.DrawLine(sepPen, 0, stripHeight - 1, Width, stripHeight - 1);
            }

            for (int i = 0; i < TabCount; i++)
            {
                Rectangle tabRect = GetTabRect(i);
                bool isSelected = i == SelectedIndex;

                Rectangle drawRect = new(tabRect.X, 2, tabRect.Width, stripHeight - 3);
                using (SolidBrush tabBg = new(isSelected ? BgDark : SurfaceDark))
                {
                    g.FillRectangle(tabBg, drawRect);
                }

                if (isSelected)
                {
                    using Pen accentPen = new(AccentGreen, 2f);
                    g.DrawLine(accentPen, drawRect.Left + 8, drawRect.Bottom - 1, drawRect.Right - 8, drawRect.Bottom - 1);
                }

                TextRenderer.DrawText(
                    g,
                    TabPages[i].Text,
                    _tabFont,
                    drawRect,
                    isSelected ? AccentGreen : TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
    }
}
