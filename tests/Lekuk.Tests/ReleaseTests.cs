using System.Security.Cryptography;
using Lekuk.Core;

namespace Lekuk.Tests;

public class ReleaseTests
{
    private static readonly byte[] File = [1, 2, 3, 4];
    private static readonly string Digest = "sha256:" + Convert.ToHexString(SHA256.HashData(File)).ToLowerInvariant();

    private static string Json(string tag = "v1.3.0", string name = "HanzDeck-1.3.0-setup.exe", string? digest = null, string host = "https://github.com", string more = "\"draft\":false,\"prerelease\":false") =>
        $$"""{"tag_name":"{{tag}}",{{more}},"assets":[{"name":"HanzDeck-1.3.0.zip","size":9,"digest":"x","browser_download_url":"y"},{"name":"{{name}}","size":4,"digest":"{{digest ?? Digest}}","browser_download_url":"{{host}}/a/b/releases/download/v1.3.0/{{name}}"}]}""";

    [Fact]
    public void Reads_the_setup_of_a_release()
    {
        var release = Release.Parse(Json())!;
        Assert.Equal(new Version(1, 3, 0), release.Version);
        Assert.EndsWith("/HanzDeck-1.3.0-setup.exe", release.Setup);
        Assert.True(release.Version > new Version(1, 2, 9));
        Assert.False(release.Version > new Version(1, 3, 0));
    }

    [Fact]
    public void Leaves_out_what_cannot_be_trusted_or_installed()
    {
        Assert.Null(Release.Parse(Json(tag: "terbaru")));
        Assert.Null(Release.Parse(Json(tag: "v1.3")));
        Assert.Null(Release.Parse(Json(tag: "v1.4.0")));
        Assert.Null(Release.Parse(Json(digest: "")));
        Assert.Null(Release.Parse(Json(digest: "sha1:abc")));
        Assert.Null(Release.Parse(Json(host: "http://github.com")));
        Assert.Null(Release.Parse(Json(host: "https://github.com.contoh.id")));
        Assert.Null(Release.Parse(Json(more: "\"draft\":true")));
        Assert.Null(Release.Parse(Json(more: "\"prerelease\":true")));
        Assert.Null(Release.Parse("""{"message":"Not Found"}"""));
        Assert.Null(Release.Parse("[]"));
    }

    [Fact]
    public void Only_the_very_same_file_matches()
    {
        var release = Release.Parse(Json())!;
        Assert.True(release.Matches(new MemoryStream(File)));
        Assert.False(release.Matches(new MemoryStream([1, 2, 3, 5])));
        Assert.False(release.Matches(new MemoryStream([1, 2, 3])));
    }
}
