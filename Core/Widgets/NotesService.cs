using System.Diagnostics;
using System.Text;

namespace AsciiWallpaper.Core.Widgets;

/// <summary>
/// Persists quick terminal notes in %AppData%\AsciiWallpaper\notes.txt
/// and emits change notifications whenever saved notes are modified.
/// </summary>
public sealed class NotesService
{
    private const string DefaultNotesContent =
        "[ ] Sistem durumunu kontrol et\r\n" +
        "[ ] Günlük hedefleri gözden geçir\r\n" +
        "[*] Sağ tık > Notları Düzenle ile düzenle";

    private readonly object _syncRoot = new();
    private readonly string _notesFilePath;
    private string _rawText = string.Empty;
    private string[] _lines = [];

    public NotesService()
    {
        string appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AsciiWallpaper");
        _notesFilePath = Path.Combine(appDataDir, "notes.txt");

        EnsureLoaded();
    }

    public event Action<IReadOnlyList<string>>? NotesUpdated;

    public string NotesFilePath => _notesFilePath;

    public string RawText
    {
        get
        {
            lock (_syncRoot)
            {
                return _rawText;
            }
        }
    }

    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (_syncRoot)
            {
                return _lines;
            }
        }
    }

    public void Reload()
    {
        string[]? updatedLines = null;

        lock (_syncRoot)
        {
            string loaded = ReadOrInitializeFile();
            if (!string.Equals(loaded, _rawText, StringComparison.Ordinal))
            {
                _rawText = loaded;
                _lines = ParseLines(loaded);
                updatedLines = _lines;
            }
        }

        if (updatedLines is not null)
        {
            NotesUpdated?.Invoke(updatedLines);
        }
    }

    public bool SaveNotes(string rawText)
    {
        string normalized = string.IsNullOrWhiteSpace(rawText)
            ? string.Empty
            : NormalizeLineEndings(rawText);
        string[]? updatedLines = null;

        try
        {
            string? directory = Path.GetDirectoryName(_notesFilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(_notesFilePath, normalized, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            lock (_syncRoot)
            {
                if (!string.Equals(normalized, _rawText, StringComparison.Ordinal))
                {
                    _rawText = normalized;
                    _lines = ParseLines(normalized);
                    updatedLines = _lines;
                }
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][Notes] Notlar kaydedilemedi: {ex.Message}");
            return false;
        }

        if (updatedLines is not null)
        {
            NotesUpdated?.Invoke(updatedLines);
        }

        return true;
    }

    private void EnsureLoaded()
    {
        lock (_syncRoot)
        {
            string loaded = ReadOrInitializeFile();
            _rawText = loaded;
            _lines = ParseLines(loaded);
        }
    }

    private string ReadOrInitializeFile()
    {
        bool fileExisted = File.Exists(_notesFilePath);

        try
        {
            string? directory = Path.GetDirectoryName(_notesFilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            if (!fileExisted)
            {
                File.WriteAllText(
                    _notesFilePath,
                    DefaultNotesContent,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                return DefaultNotesContent;
            }

            string content = File.ReadAllText(_notesFilePath, Encoding.UTF8);
            return string.IsNullOrWhiteSpace(content) ? string.Empty : NormalizeLineEndings(content);
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[AsciiWallpaper][Notes] Not dosyası okunamadı: {ex.Message}");
            return fileExisted ? _rawText : DefaultNotesContent;
        }
    }

    private static string NormalizeLineEndings(string text)
    {
        return text.Replace("\r\n", "\n", StringComparison.Ordinal)
                   .Replace('\r', '\n')
                   .Replace("\n", Environment.NewLine, StringComparison.Ordinal);
    }

    private static string[] ParseLines(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        string[] rawLines = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n');

        List<string> result = new(rawLines.Length);
        for (int i = 0; i < rawLines.Length; i++)
        {
            string trimmed = rawLines[i].TrimEnd();
            if (!string.IsNullOrWhiteSpace(trimmed))
            {
                result.Add(trimmed);
            }
        }

        return [.. result];
    }
}
