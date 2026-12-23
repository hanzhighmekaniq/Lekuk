using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Lekuk.Core;

namespace Lekuk.Tests;

public class ClaudeHooksTests
{
    private const string Existing = """
        {
          "model": "opus",
          "teks": "é & <b>",
          "hooks": {
            "Stop": [ { "hooks": [ { "type": "command", "command": "milik-pengguna" } ] } ],
            "PreCompact": []
          },
          "theme": "dark"
        }
        """;

    private static string Install(string? json) => ClaudeHooks.Install(json, @"C:\Windows\System32\curl.exe", @"C:\a b\t.txt");
    private static bool Same(string a, string b) => JsonNode.DeepEquals(JsonNode.Parse(a), JsonNode.Parse(b));

    [Fact]
    public void Install_then_remove_restores_original()
    {
        string installed = Install(Existing);
        Assert.True(ClaudeHooks.IsInstalled(installed));
        Assert.Contains("milik-pengguna", installed);
        Assert.Contains("é & <b>", installed);
        Assert.True(Same(Existing, ClaudeHooks.Remove(installed)));
        Assert.False(ClaudeHooks.IsInstalled(Existing));
    }

    [Fact]
    public void Installing_twice_changes_nothing() => Assert.Equal(Install(Existing), Install(Install(Existing)));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{}")]
    public void Works_without_existing_settings(string? json)
    {
        Assert.True(ClaudeHooks.IsInstalled(Install(json)));
        Assert.Equal("{}", ClaudeHooks.Remove(Install(json)));
    }

    [Theory]
    [InlineData("{ rusak")]
    [InlineData("[]")]
    [InlineData("{ /* komentar */ }")]
    [InlineData("""{ "hooks": [] }""")]
    [InlineData("""{ "hooks": { "Stop": {} } }""")]
    [InlineData("""{ "a": 1, "a": 2 }""")]
    public void Refuses_what_it_cannot_preserve(string json) => Assert.Throws<FormatException>(() => Install(json));

    [Fact]
    public async Task Receiver_accepts_only_valid_token()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        var seen = new List<AiEvent>();
        using var receiver = new AiReceiver("rahasia", seen.Add, port);
        Assert.True(receiver.TryStart());
        using (var second = new AiReceiver("x", seen.Add, port)) Assert.False(second.TryStart());

        using var http = new HttpClient();
        const string body = """{"hook_event_name":"Stop","session_id":"s"}""";
        Assert.Equal(403, await Post(null, body));
        Assert.Equal(403, await Post("salah", body));
        Assert.Equal(400, await Post("rahasia", "bukan json"));
        Assert.Empty(seen);
        Assert.Equal(200, await Post("rahasia", body));
        Assert.Equal("Stop", Assert.Single(seen).Name);

        async Task<int> Post(string? token, string text)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}{ClaudeHooks.Path}")
            { Content = new StringContent(text, Encoding.UTF8, "application/json") };
            if (token is not null) request.Headers.Add("Authorization", "Bearer " + token);
            using var response = await http.SendAsync(request);
            Assert.Equal("", await response.Content.ReadAsStringAsync());
            return (int)response.StatusCode;
        }
    }
}
