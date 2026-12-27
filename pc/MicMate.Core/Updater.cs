using System.Security.Cryptography;
using System.Text.Json;

namespace MicMate.Core;

public sealed record Release(Version Version, Uri Setup, string Sha256);

/// <summary>
/// Looks for a newer MicMate on GitHub and downloads its installer. The new installer brings the
/// matching Android app with it, and the phone is updated through the cable at the next connection.
/// </summary>
public sealed class Updater(HttpClient http, Version current, string folder)
{
    public const string SetupName = "MicMateSetup.exe";
    private static readonly Uri Latest = new("https://api.github.com/repos/andreche42/MicMate/releases/latest");

    /// <summary>Returns the path of a downloaded and checked installer, or null if there is nothing new.</summary>
    public async Task<(Version Version, string Path)?> FetchAsync(CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Latest);
        request.Headers.UserAgent.ParseAdd("MicMate");
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null; // no release yet
        response.EnsureSuccessStatusCode();

        var release = Parse(await response.Content.ReadAsStringAsync(ct));
        if (release is null || release.Version <= current)
        {
            Clean();
            return null;
        }

        var path = Path.Combine(folder, $"MicMateSetup-{release.Version}.exe");
        if (!await IsIntactAsync(path, release.Sha256, ct))
        {
            Clean();
            Directory.CreateDirectory(folder);
            var partial = path + ".part";
            await using (var source = await http.GetStreamAsync(release.Setup, ct))
            await using (var target = File.Create(partial))
                await source.CopyToAsync(target, ct);
            if (!await IsIntactAsync(partial, release.Sha256, ct))
            {
                File.Delete(partial);
                throw new InvalidDataException("The downloaded update is damaged.");
            }
            File.Move(partial, path, overwrite: true);
        }
        return (release.Version, path);
    }

    /// <summary>Null when the release has no installer that can be verified.</summary>
    public static Release? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (!Version.TryParse(root.GetProperty("tag_name").GetString()?.TrimStart('v'), out var version)) return null;
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != SetupName) continue;
            var digest = asset.TryGetProperty("digest", out var value) ? value.GetString() : null;
            if (digest?.StartsWith("sha256:") != true) return null;
            return new Release(version, new Uri(asset.GetProperty("browser_download_url").GetString()!), digest[7..]);
        }
        return null;
    }

    private static async Task<bool> IsIntactAsync(string path, string sha256, CancellationToken ct)
    {
        if (!File.Exists(path)) return false;
        await using var file = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(file, ct)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }

    private void Clean()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }
}
