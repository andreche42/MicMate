using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace MicMate.App;

/// <summary>The two-part Material button that switches between English and Italian.</summary>
public sealed class LanguagePicker : UserControl
{
    private readonly ToggleButton _english = Segment("EN", "English", "first");
    private readonly ToggleButton _italian = Segment("IT", "Italiano", "last");
    private Settings? _settings;

    public LanguagePicker()
    {
        Content = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 2,
            Children = { _english, _italian },
        };
        _english.Click += (_, _) => Choose(false);
        _italian.Click += (_, _) => Choose(true);
    }

    public Settings? Settings
    {
        get => _settings;
        set
        {
            _settings = value;
            Show();
        }
    }

    private void Choose(bool italian)
    {
        if (_settings is not null) _settings.Italian = italian;
        Show();
    }

    private void Show()
    {
        _english.IsChecked = _settings?.Italian == false;
        _italian.IsChecked = _settings?.Italian == true;
    }

    private static ToggleButton Segment(string text, string name, string position)
    {
        var button = new ToggleButton { Content = text, Classes = { "segment", position } };
        Avalonia.Automation.AutomationProperties.SetName(button, name);
        return button;
    }
}
