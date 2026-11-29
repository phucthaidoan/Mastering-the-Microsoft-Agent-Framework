using System.ClientModel;
using Microsoft.Extensions.AI;

namespace MasteringAgentFramework.Shared;

/// <summary>
/// A delegating chat client that automatically retries on HTTP 429 (Too Many Requests)
/// responses using exponential back-off with optional Retry-After header support.
/// Useful when running samples against free-tier API endpoints.
/// </summary>
internal sealed class RateLimitRetryingChatClient : DelegatingChatClient
{
    private const int DefaultMaxRetries = 6;
    private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(64);

    private readonly int _maxRetries;

    internal RateLimitRetryingChatClient(IChatClient innerClient, int maxRetries = DefaultMaxRetries)
        : base(innerClient)
    {
        if (maxRetries < 0)
            throw new ArgumentOutOfRangeException(nameof(maxRetries), "maxRetries must be >= 0.");
        _maxRetries = maxRetries;
    }

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        return await ExecuteWithRetryAsync(
            () => base.GetResponseAsync(messages, options, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // Streaming must buffer the entire response before we can retry, because
        // partial writes to the caller cannot be undone on a mid-stream 429.
        ChatResponse response = await ExecuteWithRetryAsync(
            () => base.GetResponseAsync(messages, options, cancellationToken),
            cancellationToken).ConfigureAwait(false);

        foreach (ChatResponseUpdate update in response.ToChatResponseUpdates())
        {
            yield return update;
        }
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    private async Task<T> ExecuteWithRetryAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
    {
        int attempt = 0;

        while (true)
        {
            try
            {
                return await operation().ConfigureAwait(false);
            }
            catch (ClientResultException ex) when (IsRateLimitException(ex) && attempt < _maxRetries)
            {
                TimeSpan delay = GetRetryDelay(ex, attempt);
                Console.Error.WriteLine(
                    $"[RateLimitRetry] 429 Too Many Requests (attempt {attempt + 1}/{_maxRetries}). " +
                    $"Retrying in {delay.TotalSeconds:F1}s...");
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                attempt++;
            }
        }
    }

    private static bool IsRateLimitException(ClientResultException ex)
        => ex.Status == 429;

    private static TimeSpan GetRetryDelay(ClientResultException ex, int attempt)
    {
        // Try to honour a Retry-After header from the API response
        if (TryGetRetryAfterSeconds(ex, out double seconds))
        {
            // Add a small jitter and cap at MaxDelay
            double jitter = Random.Shared.NextDouble() * 2;
            return Min(TimeSpan.FromSeconds(seconds + jitter), MaxDelay);
        }

        // Exponential back-off: 1s, 2s, 4s, 8s, 16s, 32s, capped at 64s
        double backoff = Math.Pow(2, attempt);
        double jitterSec = Random.Shared.NextDouble() * 2;
        return Min(TimeSpan.FromSeconds(backoff + jitterSec), MaxDelay);
    }

    private static bool TryGetRetryAfterSeconds(ClientResultException ex, out double seconds)
    {
        seconds = 0;
        IEnumerable<string>? values = null;
        ex.GetRawResponse()?.Headers.TryGetValues("Retry-After", out values);
        string? header = values?.FirstOrDefault();

        if (header is null)
            return false;

        // The header value may be an integer number of seconds
        if (double.TryParse(header, out double parsed))
        {
            seconds = parsed;
            return true;
        }

        // Or an HTTP-date (RFC 7231); compute delta from now
        if (DateTimeOffset.TryParse(header, out DateTimeOffset date))
        {
            double delta = (date - DateTimeOffset.UtcNow).TotalSeconds;
            seconds = Math.Max(0, delta);
            return true;
        }

        return false;
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;
}
