using System.Runtime.CompilerServices;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;

namespace Lekuk.Core.Chat;

/// <summary>Claude lewat SDK resmi Anthropic, yang juga mencoba ulang sendiri saat server sibuk.</summary>
public sealed class ClaudeBackend(HttpClient http, string? address = null) : IChatBackend
{
    public async IAsyncEnumerable<string> AskAsync(ChatRequest r, [EnumeratorCancellation] CancellationToken cancel)
    {
        var parameters = new MessageCreateParams
        {
            Model = r.Model,
            MaxTokens = 16000,
            System = r.System,
            Messages = [.. r.Turns.Select(t => t.FromUser ? (BetaMessageParam)new BetaUserMessageParam { Content = t.Text } : new BetaAssistantMessageParam { Content = t.Text })],
        };
        if (TakesEffort(r.Model)) parameters = parameters with { OutputConfig = new BetaOutputConfig { Effort = Effort.Low } };
        // Bila pengaman menolak pertanyaan yang sebenarnya wajar, API mencoba model pengganti yang disarankan.
        if (TakesFallback(r.Model)) parameters = parameters with { Fallbacks = new Default(), Betas = ["server-side-fallback-2026-07-01"] };

        await using var events = Client(r.Key).Beta.Messages.CreateStreaming(parameters, cancel).GetAsyncEnumerator(cancel);
        while (await Guard(() => events.MoveNextAsync().AsTask(), cancel))
        {
            if (events.Current.TryPickContentBlockDelta(out var block) && block.Delta.TryPickText(out var text)) yield return text.Text;
            else if (events.Current.TryPickDelta(out var end) && end.Delta.StopReason is { } reason)
            {
                if (reason == BetaStopReason.Refusal) throw new ChatException(ChatError.Refused);
                if (reason == BetaStopReason.MaxTokens) throw new ChatException(ChatError.CutOff);
            }
        }
    }

    public Task<IReadOnlyList<ChatModel>> ModelsAsync(string key, CancellationToken cancel) => Guard<IReadOnlyList<ChatModel>>(async () =>
    {
        var models = new List<ChatModel>();
        var page = await Client(key).Models.List(cancellationToken: cancel);
        await foreach (var m in page.Paginate(cancel)) models.Add(new(m.ID, m.DisplayName));
        return models;
    }, cancel);

    private AnthropicClient Client(string key) => address is null ? new() { ApiKey = key, HttpClient = http } : new() { ApiKey = key, HttpClient = http, BaseUrl = address, MaxRetries = 0 };

    // Menjawab obrolan singkat tidak butuh berpikir panjang; model lama tidak mengenal pengaturan ini.
    private static bool TakesEffort(string model) => model.Contains("-5") && !model.Contains("4-5") || model.Contains("4-6") || model.Contains("4-7") || model.Contains("4-8");
    private static bool TakesFallback(string model) => model is "claude-fable-5-2" or "claude-fable-5-1" or "claude-opus-5-6" or "claude-opus-5-5" or "claude-opus-5" or "claude-sonnet-5-6" or "claude-sonnet-5-5";

    private static async Task<T> Guard<T>(Func<Task<T>> action, CancellationToken cancel)
    {
        try { return await action(); }
        catch (AnthropicUnauthorizedException ex) { throw new ChatException(ChatError.BadKey, Detail(ex)); }
        catch (AnthropicForbiddenException ex) { throw new ChatException(ChatError.Forbidden, Detail(ex)); }
        catch (AnthropicNotFoundException ex) { throw new ChatException(ChatError.ModelNotFound, Detail(ex)); }
        catch (Anthropic.Models.AnthropicEnforcedSpendLimitReachedException ex) { throw new ChatException(ChatError.NoCredit, Detail(ex)); }
        catch (AnthropicRateLimitException ex) { throw new ChatException(ChatError.RateLimited, Detail(ex)); }
        catch (AnthropicContentTooLargeException ex) { throw new ChatException(ChatError.TooLong, Detail(ex)); }
        catch (AnthropicGatewayTimeoutException ex) { throw new ChatException(ChatError.Timeout, Detail(ex)); }
        catch (Anthropic5xxException ex) { throw new ChatException(ChatError.Overloaded, Detail(ex)); }
        catch (AnthropicApiException ex) { throw new ChatException((int)ex.StatusCode == 402 ? ChatError.NoCredit : ChatError.Unknown, Detail(ex)); }
        catch (AnthropicSseException ex) { throw new ChatException(ex.Type?.Raw() is "overloaded_error" or "api_error" ? ChatError.Overloaded : ex.Type?.Raw() is "rate_limit_error" ? ChatError.RateLimited : ChatError.Unknown); }
        catch (Exception ex) when (ex is AnthropicIOException or HttpRequestException or IOException) { throw new ChatException(ChatError.Offline); }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new ChatException(ChatError.Timeout); }
    }

    private static string Detail(AnthropicApiException ex) => HttpBackend.Failure(ex.StatusCode, ex.ResponseBody).Detail;
}
