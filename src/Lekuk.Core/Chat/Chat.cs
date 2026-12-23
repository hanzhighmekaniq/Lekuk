namespace Lekuk.Core.Chat;

public enum ChatProvider { Claude, OpenAi, Gemini, OpenRouter }

public sealed record ChatTurn(bool FromUser, string Text);

public sealed record ChatModel(string Id, string Name);

/// <param name="Turns">Seluruh percakapan; yang terakhir selalu pertanyaan pengguna.</param>
public sealed record ChatRequest(string Key, string Model, string System, IReadOnlyList<ChatTurn> Turns);

/// <summary><see cref="CutOff"/>: jawabannya terpotong. <see cref="TooLong"/>: pertanyaannya yang terlalu besar.</summary>
public enum ChatError { BadKey, NoCredit, RateLimited, Overloaded, ModelNotFound, Forbidden, TooLong, CutOff, Refused, Offline, Timeout, Unknown }

/// <param name="Detail">Penjelasan dari penyedia, apa adanya; tidak pernah berisi API key.</param>
public sealed class ChatException(ChatError error, string detail = "") : Exception(detail.Length > 0 ? detail : error.ToString())
{
    public ChatError Error { get; } = error;
    public string Detail { get; } = detail;
}

/// <summary>Satu penyedia AI. Jawabannya datang sepotong demi sepotong.</summary>
public interface IChatBackend
{
    /// <exception cref="ChatException" />
    IAsyncEnumerable<string> AskAsync(ChatRequest request, CancellationToken cancel);

    /// <summary>Model percakapan yang bisa dipakai dengan API key ini.</summary>
    /// <exception cref="ChatException" />
    Task<IReadOnlyList<ChatModel>> ModelsAsync(string key, CancellationToken cancel);
}

public sealed record ProviderInfo(ChatProvider Id, string Name, ChatModel DefaultModel, string KeyPage, string BillingPage)
{
    public static readonly ProviderInfo[] All =
    [
        new(ChatProvider.Claude, "Claude", new("claude-opus-5-6", "Claude Opus 5.6"), "https://platform.claude.com/settings/keys", "https://platform.claude.com/settings/billing"),
        new(ChatProvider.OpenAi, "OpenAI", new("gpt-6.2-sol", "gpt-6.2-sol"), "https://platform.openai.com/api-keys", "https://platform.openai.com/settings/organization/billing"),
        new(ChatProvider.Gemini, "Gemini", new("gemini-helium", "Gemini Helium"), "https://aistudio.google.com/apikey", "https://aistudio.google.com/billing"),
        new(ChatProvider.OpenRouter, "OpenRouter", new("openrouter/auto", "Auto Router"), "https://openrouter.ai/settings/keys", "https://openrouter.ai/settings/credits"),
    ];

    public static ProviderInfo Get(ChatProvider id) => All.First(p => p.Id == id);
}
