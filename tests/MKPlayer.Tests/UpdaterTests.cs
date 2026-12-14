using Xunit;

namespace MKPlayer.Tests;

public sealed class UpdaterTests
{
    private const string Url = "https://github.com/daominhkhoi/MKPlayer/releases/download/v2.3.0/MKPlayer-Setup.exe";

    private static string Release(string tag = "v2.3.0", string name = "MKPlayer-Setup.exe", string url = Url,
        string? digest = "sha256:ABCDEF", bool prerelease = false) => $$"""
        {
          "tag_name": "{{tag}}", "html_url": "https://github.com/daominhkhoi/MKPlayer/releases/tag/{{tag}}",
          "draft": false, "prerelease": {{(prerelease ? "true" : "false")}},
          "assets": [
            { "name": "notes.txt", "size": 1, "browser_download_url": "https://github.com/x", "digest": null },
            { "name": "{{name}}", "size": 89484938, "browser_download_url": "{{url}}"{{(digest is null ? "" : $", \"digest\": \"{digest}\"")}} }
          ]
        }
        """;

    [Fact]
    public void ReadsTheInstallerAssetOfTheLatestRelease()
    {
        var info = Assert.IsType<UpdateInfo>(Updater.Parse(Release()));
        Assert.Equal(new Version(2, 3, 0), info.Version);
        Assert.Equal(Url, info.DownloadUrl);
        Assert.Equal(89484938, info.Size);
        Assert.Equal("abcdef", info.Sha256);
    }

    [Theory]
    [InlineData("v2.3.0", "MKPlayer-Setup.exe", Url, "sha256:ab", false, true)]
    [InlineData("v2.3.0", "Other.exe", Url, "sha256:ab", false, false)]           // no installer asset
    [InlineData("v2.3.0", "MKPlayer-Setup.exe", Url, null, false, false)]          // cannot verify without a digest
    [InlineData("v2.3.0", "MKPlayer-Setup.exe", Url, "md5:ab", false, false)]
    [InlineData("v2.3.0", "MKPlayer-Setup.exe", Url, "sha256:ab", true, false)]    // pre-releases are skipped
    [InlineData("bản mới", "MKPlayer-Setup.exe", Url, "sha256:ab", false, false)]
    [InlineData("v2.3.0", "MKPlayer-Setup.exe", "https://evil.example/MKPlayer-Setup.exe", "sha256:ab", false, false)]
    [InlineData("v2.3.0", "MKPlayer-Setup.exe", "http://github.com/daominhkhoi/MKPlayer/releases/download/v2.3.0/MKPlayer-Setup.exe", "sha256:ab", false, false)]
    [InlineData("v2.3.0", "MKPlayer-Setup.exe", "https://github.com/someone/MKPlayer/releases/download/v2.3.0/MKPlayer-Setup.exe", "sha256:ab", false, false)]
    public void OnlyAcceptsVerifiableInstallersFromThisRepository(string tag, string name, string url, string? digest, bool prerelease, bool accepted)
    {
        Assert.Equal(accepted, Updater.Parse(Release(tag, name, url, digest, prerelease)) is not null);
    }

    [Theory]
    [InlineData("2.3.0", Url, "8ffdfd046939e47f560358f9080a5460f5364d7372e6f2c31edd956bbd3e283c", true)]
    [InlineData("2.3.0", Url, "8ffdfd04", false)]                                   // truncated hash
    [InlineData("2.3.0", Url, "zzfdfd046939e47f560358f9080a5460f5364d7372e6f2c31edd956bbd3e283c", false)]
    [InlineData("2.3.0", "https://evil.example/MKPlayer-Setup.exe", "8ffdfd046939e47f560358f9080a5460f5364d7372e6f2c31edd956bbd3e283c", false)]
    [InlineData("mới", Url, "8ffdfd046939e47f560358f9080a5460f5364d7372e6f2c31edd956bbd3e283c", false)]
    public void ReadsTheUpdateManifest(string version, string url, string sha, bool accepted)
    {
        var json = $$"""{ "version": "{{version}}", "url": "{{url}}", "size": 42, "sha256": "{{sha}}", "notes": "https://github.com/daominhkhoi/MKPlayer/releases/tag/v2.3.0" }""";
        var info = Updater.ParseManifest(json);
        Assert.Equal(accepted, info is not null);
        if (info is not null) Assert.Equal((new Version(2, 3, 0), 42L), (info.Version, info.Size));
    }

    [Theory]
    [InlineData("2.3.0", "2.2.0", true)]
    [InlineData("2.2.0", "2.2.0", false)]
    [InlineData("2.2.0", "2.2.0.0", false)]
    [InlineData("2.1.9", "2.2.0", false)]
    [InlineData("10.0.0", "9.9.9", true)]
    public void OffersOnlyNewerVersions(string latest, string current, bool newer)
    {
        var info = new UpdateInfo(Version.Parse(latest), "", Url, 1, "");
        Assert.Equal(newer, Updater.IsNewer(info, Version.Parse(current)));
    }

    [SkippableNetworkFact]
    public async Task DownloadsAndVerifiesThePublishedInstaller()
    {
        var info = await Updater.CheckAsync(CancellationToken.None);
        Assert.NotNull(info);
        var path = await Updater.DownloadAsync(info, null, CancellationToken.None);
        Assert.Equal(info.Size, new FileInfo(path).Length);
        // A tampered digest must be refused, and the bad download removed.
        await Assert.ThrowsAsync<InvalidDataException>(() => Updater.DownloadAsync(info with { Version = new Version(0, 0, 1), Sha256 = new string('0', 64) }, null, CancellationToken.None));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "MKPlayer-Setup-0.0.1.exe.part")));
    }
}

internal sealed class SkippableNetworkFactAttribute : FactAttribute
{
    public SkippableNetworkFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MK_TEST_NETWORK")))
            Skip = "Set MK_TEST_NETWORK=1 to download the published installer from GitHub.";
    }
}
