using System.Globalization;
using System.Text.Json;

namespace MicMate.App;

/// <summary>What the user chose, kept between runs. The installer and the app share it.</summary>
public sealed class Settings
{
    private static readonly string DefaultPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MicMate", "settings.json");

    private readonly string _path;
    private Values _values;

    private sealed record Values(bool Italian, string? OutputId = null, bool HearYourself = false, bool Welcomed = false,
        bool AutoUpdate = true, bool KnowsTray = false, string? NewsSeen = null);

    public Settings(string? path = null)
    {
        _path = path ?? DefaultPath;
        _values = new Values(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "it");
        try
        {
            if (File.Exists(_path))
                _values = JsonSerializer.Deserialize<Values>(File.ReadAllText(_path)) ?? _values;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // Unreadable settings are not worth stopping for: start from the defaults.
        }
    }

    public event Action? LanguageChanged;

    public bool Italian
    {
        get => _values.Italian;
        set
        {
            if (value == _values.Italian) return;
            _values = _values with { Italian = value };
            Save();
            LanguageChanged?.Invoke();
        }
    }

    /// <summary>The Windows sound device that gets the voice, or null for the virtual microphone.</summary>
    public string? OutputId
    {
        get => _values.OutputId;
        set => _values = _values with { OutputId = value };
    }

    /// <summary>Also play the voice in the user's own headphones.</summary>
    public bool HearYourself
    {
        get => _values.HearYourself;
        set => _values = _values with { HearYourself = value };
    }

    /// <summary>True once the user has been through the welcome pages.</summary>
    public bool Welcomed
    {
        get => _values.Welcomed;
        set => _values = _values with { Welcomed = value };
    }

    /// <summary>Look for new versions and download them.</summary>
    public bool AutoUpdate
    {
        get => _values.AutoUpdate;
        set => _values = _values with { AutoUpdate = value };
    }

    /// <summary>True once the user has been told that closing the window leaves MicMate running.</summary>
    public bool KnowsTray
    {
        get => _values.KnowsTray;
        set => _values = _values with { KnowsTray = value };
    }

    /// <summary>The last version whose news the user has seen. Versions before 0.1.2 left it empty.</summary>
    public string? NewsSeen
    {
        get => _values.NewsSeen;
        set => _values = _values with { NewsSeen = value };
    }

    /// <summary>Picks the text in the chosen language.</summary>
    public string T(string english, string italian) => Italian ? italian : english;

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_values));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The choice still holds until the program is closed.
        }
    }
}
