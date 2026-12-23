using System.Runtime.InteropServices;

namespace AsciiWallpaper.UI;

/// <summary>
/// Lightweight dark-themed terminal notes editor dialog for updating desktop notes.
/// </summary>
public sealed class NotesEditorForm : Form
{
    private const int DwmwaUseImmersiveDarkMode = 20;

    private static readonly Color BgDark = Color.FromArgb(13, 17, 23);
    private static readonly Color SurfaceDark = Color.FromArgb(22, 27, 34);
    private static readonly Color AccentGreen = Color.FromArgb(0, 255, 65);
    private static readonly Color ButtonPrimaryBg = Color.FromArgb(31, 111, 49);
    private static readonly Color ButtonSecondaryBg = Color.FromArgb(33, 38, 45);
    private static readonly Color TextPrimary = Color.FromArgb(230, 237, 243);
    private static readonly Color TextMuted = Color.FromArgb(139, 148, 158);
    private static readonly Color BorderEmerald = Color.FromArgb(46, 160, 67);

    private readonly TextBox _editorTextBox;
    private readonly Action<string> _onSave;
    private readonly Font _monoFont;
    private readonly Font _uiFont;
    private readonly ToolTip _toolTip;

    public NotesEditorForm(string initialText, string notesFilePath, Action<string> onSave, Icon? windowIcon = null)
    {
        _onSave = onSave;

        Text = "AsciiWallpaper — Notları Düzenle";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(520, 380);
        MinimumSize = new Size(400, 280);
        BackColor = BgDark;
        ForeColor = TextPrimary;
        KeyPreview = true;
        ShowInTaskbar = true;

        if (windowIcon is not null)
        {
            Icon = windowIcon;
        }

        _monoFont = CreateMonospaceFont(10.5f);
        _uiFont = CreateMonospaceFont(9f);
        _toolTip = new ToolTip();

        Label headerLabel = new()
        {
            Text = "┌─[ NOTLAR ]─ Her satır masaüstünde bir terminal maddesi olarak görünür",
            Dock = DockStyle.Top,
            Height = 28,
            Padding = new Padding(12, 8, 12, 0),
            ForeColor = AccentGreen,
            BackColor = BgDark,
            Font = _uiFont
        };

        Panel editorFrame = new()
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 8, 12, 8),
            BackColor = BgDark
        };

        Panel borderPanel = new()
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(1),
            BackColor = BorderEmerald
        };

        _editorTextBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            AcceptsReturn = true,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            BorderStyle = BorderStyle.None,
            BackColor = SurfaceDark,
            ForeColor = TextPrimary,
            Font = _monoFont,
            Text = initialText
        };
        _editorTextBox.SelectionStart = _editorTextBox.TextLength;
        _editorTextBox.SelectionLength = 0;

        borderPanel.Controls.Add(_editorTextBox);
        editorFrame.Controls.Add(borderPanel);

        Panel footerPanel = new()
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            Padding = new Padding(12, 8, 12, 10),
            BackColor = BgDark
        };

        Label hintLabel = new()
        {
            Text = "Ctrl+S: Kaydet  •  Esc: İptal",
            AutoSize = true,
            ForeColor = TextMuted,
            Font = _uiFont,
            Location = new Point(12, 15)
        };

        Button saveButton = new()
        {
            Text = "Kaydet",
            Width = 96,
            Height = 30,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            FlatStyle = FlatStyle.Flat,
            BackColor = ButtonPrimaryBg,
            ForeColor = TextPrimary,
            Font = _uiFont,
            Cursor = Cursors.Hand
        };
        saveButton.FlatAppearance.BorderColor = BorderEmerald;
        saveButton.FlatAppearance.BorderSize = 1;
        saveButton.Click += (_, _) => SaveAndClose();

        Button cancelButton = new()
        {
            Text = "İptal",
            Width = 84,
            Height = 30,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            FlatStyle = FlatStyle.Flat,
            BackColor = ButtonSecondaryBg,
            ForeColor = TextPrimary,
            Font = _uiFont,
            Cursor = Cursors.Hand
        };
        cancelButton.FlatAppearance.BorderColor = TextMuted;
        cancelButton.FlatAppearance.BorderSize = 1;
        cancelButton.Click += (_, _) => Close();

        void PositionFooterButtons()
        {
            cancelButton.Location = new Point(footerPanel.ClientSize.Width - cancelButton.Width - 12, 8);
            saveButton.Location = new Point(cancelButton.Left - saveButton.Width - 8, 8);
        }

        footerPanel.Resize += (_, _) => PositionFooterButtons();
        _toolTip.SetToolTip(hintLabel, notesFilePath);

        footerPanel.Controls.Add(hintLabel);
        footerPanel.Controls.Add(saveButton);
        footerPanel.Controls.Add(cancelButton);

        Controls.Add(editorFrame);
        Controls.Add(footerPanel);
        Controls.Add(headerLabel);

        PositionFooterButtons();
        CancelButton = cancelButton;
        KeyDown += OnEditorKeyDown;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
            _monoFont.Dispose();
            _uiFont.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        EnableDarkTitleBar();
    }

    public void RefreshContent(string text)
    {
        if (IsDisposed)
        {
            return;
        }

        _editorTextBox.Text = text;
        _editorTextBox.SelectionStart = _editorTextBox.TextLength;
        _editorTextBox.SelectionLength = 0;
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.S)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            SaveAndClose();
        }
    }

    private void SaveAndClose()
    {
        _onSave(_editorTextBox.Text);
        Close();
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

    private static Font CreateMonospaceFont(float size)
    {
        try
        {
            return new Font("Cascadia Code", size, FontStyle.Regular);
        }
        catch
        {
            return new Font("Consolas", size, FontStyle.Regular);
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}
