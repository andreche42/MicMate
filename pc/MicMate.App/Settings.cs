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

    private sealed record Values(bool Italian, double Volume);

    public Settings(string? path = null)
    {
        _path = path ?? DefaultPath;
        _values = new Values(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "it", 100);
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

    /// <summary>Microphone volume in percent.</summary>
    public double Volume
    {
        get => _values.Volume;
        set => _values = _values with { Volume = value };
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
