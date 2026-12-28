namespace MicMate.App;

/// <summary>A paragraph in which every other part, split at **, is bold.</summary>
public sealed record Paragraph(string Text, bool Bullet = false);

/// <summary>
/// What changed in this version, from the news folder. The phone app shows the same texts,
/// and the English one also opens the description of the release on GitHub.
/// </summary>
public static class News
{
    public static IReadOnlyList<Paragraph> Read(bool italian)
    {
        using var stream = typeof(News).Assembly.GetManifestResourceStream(italian ? "news.it.md" : "news.en.md")!;
        return Parse(new StreamReader(stream).ReadToEnd());
    }

    /// <summary>One line is one paragraph. The heading is left out, because the dialog has its own.</summary>
    public static IReadOnlyList<Paragraph> Parse(string markdown) =>
    [
        .. markdown.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(line => !line.StartsWith('#'))
            .Select(line => line.StartsWith("- ") ? new Paragraph(line[2..], Bullet: true) : new Paragraph(line)),
    ];
}
