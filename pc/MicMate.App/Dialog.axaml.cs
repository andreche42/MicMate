using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace MicMate.App;

/// <summary>A Material dialog over the window it is in.</summary>
public partial class Dialog : UserControl
{
    private Action? _onFirst;
    private Action? _onSecond;

    public Dialog()
    {
        InitializeComponent();
        First.Click += (_, _) => Close(_onFirst);
        Second.Click += (_, _) => Close(_onSecond);
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Close(_onFirst);
        };
    }

    /// <summary>Takes the place of any dialog already open.</summary>
    public void Open(string title, IEnumerable<Paragraph> text, string first, Action onFirst,
        string? second = null, Action? onSecond = null)
    {
        (_onFirst, _onSecond) = (onFirst, onSecond);
        Heading.Text = title;
        First.Content = first;
        Second.Content = second;
        Second.IsVisible = second is not null;
        Body.Children.Clear();
        foreach (var paragraph in text) Body.Children.Add(Show(paragraph));
        Scroller.Offset = default;
        IsVisible = true;
        Dispatcher.UIThread.Post(() => First.Focus());
    }

    private void Close(Action? then)
    {
        IsVisible = false;
        then?.Invoke();
    }

    private static Control Show(Paragraph paragraph)
    {
        var text = new TextBlock { Classes = { "body" }, Inlines = [] };
        var parts = paragraph.Text.Split("**");
        for (var i = 0; i < parts.Length; i++)
        {
            var run = new Run(parts[i]);
            if (i % 2 == 1)
            {
                run.FontWeight = FontWeight.SemiBold;
                run[!TextElement.ForegroundProperty] = text.GetResourceObservable("OnSurface").ToBinding();
            }
            text.Inlines.Add(run);
        }
        if (!paragraph.Bullet) return text;

        Grid.SetColumn(text, 1);
        return new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Children = { new Border { Classes = { "bullet" } }, text },
        };
    }
}
