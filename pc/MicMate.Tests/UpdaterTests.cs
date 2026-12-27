using System.Net;
using System.Security.Cryptography;
using MicMate.Core;
using Xunit;

namespace MicMate.Tests;

public class UpdaterTests
{
    private static readonly byte[] Setup = [1, 2, 3, 4];

    private sealed class FakeGitHub(string tag, string? digest) : HttpMessageHandler
    {
        public int Downloads;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.Host != "api.github.com")
            {
                Downloads++;
                return Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent(Setup) });
            }
            var digestJson = digest is null ? "null" : $"\"{digest}\"";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""
                    {"tag_name":"{{tag}}","assets":[
                      {"name":"MicMate.apk","digest":"sha256:00","browser_download_url":"https://example.com/a"},
                      {"name":"MicMateSetup.exe","digest":{{digestJson}},"browser_download_url":"https://example.com/s"}]}
                    """),
            });
        }
    }

    private static readonly string Good = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Setup));

    private static Updater Make(FakeGitHub gitHub) => new(new HttpClient(gitHub), new Version(0, 1, 0),
        Path.Combine(Path.GetTempPath(), $"micmate-{Guid.NewGuid():N}"));

    [Fact]
    public async Task DownloadsANewerVersionOnlyOnce()
    {
        var gitHub = new FakeGitHub("v0.2.0", Good);
        var updater = Make(gitHub);
        var update = await updater.FetchAsync(default);
        Assert.Equal(new Version(0, 2, 0), update!.Value.Version);
        Assert.Equal(Setup, File.ReadAllBytes(update.Value.Path));
        await updater.FetchAsync(default);
        Assert.Equal(1, gitHub.Downloads);
    }

    [Theory]
    [InlineData("v0.1.0")]
    [InlineData("v0.0.9")]
    [InlineData("nightly")]
    public async Task IgnoresAnythingNotNewer(string tag) =>
        Assert.Null(await Make(new FakeGitHub(tag, Good)).FetchAsync(default));

    [Fact]
    public async Task RefusesADamagedOrUnverifiableDownload()
    {
        await Assert.ThrowsAsync<InvalidDataException>(
            () => Make(new FakeGitHub("v0.2.0", "sha256:" + new string('0', 64))).FetchAsync(default));
        Assert.Null(await Make(new FakeGitHub("v0.2.0", null)).FetchAsync(default));
    }
}
