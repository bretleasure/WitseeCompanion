using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Coach;

internal sealed record CoachProviderResult(string? Markdown = null, string? Error = null);

public sealed class CoachProviderClient(IHttpClientFactory clients, CoachConnections connections, CoachEndpoints endpoints,
    CoachPreferences preferences)
{
    internal const string ClientName = "CoachProvider";
    internal const string PersonalClientName = "CoachPersonalProvider";
    private const int ResponseLimit = 256 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal static SocketsHttpHandler CreateHandler(bool publicOnly) => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false,
        ActivityHeadersPropagator = null,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectCallback = publicOnly ? CoachPublicNetwork.ConnectAsync : null
    };

    internal Task<CoachProviderResult> TestAsync(CoachConnection connection, CancellationToken cancellationToken) =>
        RequestAsync(connection, null, null, cancellationToken);

    internal Task<CoachProviderResult> ReviewAsync(CoachConnection connection, string message, CoachOptions preparedWith,
        CancellationToken cancellationToken) => RequestAsync(connection, message, preparedWith, cancellationToken);

    private async Task<CoachProviderResult> RequestAsync(CoachConnection connection, string? message,
        CoachOptions? preparedWith, CancellationToken cancellationToken)
    {
        if (await endpoints.ResolveAsync(connection, cancellationToken) is not { } endpoint)
        {
            return new(Error: "This destination or model is no longer approved. Check AI Connections.");
        }

        string? credential;
        try
        {
            credential = connections.ReadCredential(connection);
        }
        catch (CryptographicException)
        {
            return new(Error: "The saved provider credential could not be read. Enter it again in AI Connections.");
        }

        if (endpoint.RequiresCredential && credential is null)
        {
            return new(Error: "Enter a credential in AI Connections before using this provider.");
        }

        var test = message is null;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(test ? 15 : 90));
        try
        {
            using var client = clients.CreateClient(endpoint.IsPersonal ? PersonalClientName : ClientName);
            using var request = CreateRequest(endpoint, connection.Model, credential, message);
            if (!test && (preparedWith is null || !await preferences.CanSendAsync(connection, preparedWith, cancellationToken)))
            {
                return new(Error: "AI Coach settings or the connection changed. Nothing was sent. Reload the session and try again.");
            }

            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if (!response.IsSuccessStatusCode)
            {
                return new(Error: StatusMessage(response.StatusCode, test));
            }

            await response.Content.LoadIntoBufferAsync(ResponseLimit, deadline.Token);
            await using var body = await response.Content.ReadAsStreamAsync(deadline.Token);
            return test
                ? await ReadConnectionTestAsync(body, endpoint, connection.Model, deadline.Token)
                : await ReadReviewAsync(body, endpoint, deadline.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(Error: test ? "The metadata request timed out. Check the provider address and availability."
                : "The review request timed out. The provider may still process or charge for it.");
        }
        catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
        {
            return new(Error: "The provider response is too large. Choose a different model or contact the provider.");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new(Error: endpoint.IsPersonal
                ? "The provider could not be reached over public HTTPS. Ask your administrator to add private endpoints under Global AI Providers."
                : "The provider could not be reached. Check connectivity and the TLS certificate from the Companion server.");
        }
        catch (JsonException)
        {
            return new(Error: "The provider returned invalid JSON. Check the endpoint and model in AI Connections.");
        }
    }

    private static HttpRequestMessage CreateRequest(CoachEndpoint endpoint, string model, string? credential, string? message)
    {
        var modelsPath = endpoint.IsGemini ? $"models/{model}" : "models";
        var reviewPath = endpoint.IsGemini ? $"{modelsPath}:generateContent" : "chat/completions";
        var request = new HttpRequestMessage(message is null ? HttpMethod.Get : HttpMethod.Post,
            new Uri(endpoint.BaseUri, message is null ? modelsPath : reviewPath));
        if (credential is not null)
        {
            if (endpoint.IsGemini)
            {
                request.Headers.Add("x-goog-api-key", credential);
            }
            else
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
            }
        }

        if (message is not null)
        {
            request.Content = endpoint.IsGemini
                ? JsonContent.Create(new { contents = new[] { new { role = "user", parts = new[] { new { text = message } } } } })
                : JsonContent.Create(new { model, stream = false, messages = new[] { new { role = "user", content = message } } });
        }

        return request;
    }

    private static async Task<CoachProviderResult> ReadConnectionTestAsync(Stream body, CoachEndpoint endpoint,
        string model, CancellationToken cancellationToken)
    {
        bool available;
        if (endpoint.IsGemini)
        {
            var metadata = await JsonSerializer.DeserializeAsync<GeminiModel>(body, JsonOptions, cancellationToken);
            available = metadata?.Name == $"models/{model}" &&
                metadata.SupportedGenerationMethods?.Contains("generateContent", StringComparer.Ordinal) == true;
        }
        else
        {
            var metadata = await JsonSerializer.DeserializeAsync<CompatibleModels>(body, JsonOptions, cancellationToken);
            available = metadata?.Data?.Any(item => item?.Id == model) == true;
        }

        return available ? new() : new(Error: "The metadata response did not list the selected model for this connection.");
    }

    private static async Task<CoachProviderResult> ReadReviewAsync(Stream body, CoachEndpoint endpoint,
        CancellationToken cancellationToken)
    {
        string? markdown = null;
        if (endpoint.IsGemini)
        {
            var review = await JsonSerializer.DeserializeAsync<GeminiReview>(body, JsonOptions, cancellationToken);
            var candidate = review?.Candidates?.FirstOrDefault();
            if (candidate is { FinishReason: null or "STOP", Content.Parts: { } parts })
            {
                markdown = string.Concat(parts.Where(part => part is { Thought: not true }).Select(part => part?.Text));
            }
        }
        else
        {
            var review = await JsonSerializer.DeserializeAsync<CompatibleReview>(body, JsonOptions, cancellationToken);
            if (review?.Choices?.FirstOrDefault() is { FinishReason: null or "stop", Message.Role: "assistant" } choice)
            {
                markdown = choice.Message.Content;
            }
        }

        markdown = CoachPrompt.NormalizeText(markdown)?.Trim();
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return new(Error: "The provider did not return a complete coaching response. Check the model and provider settings.");
        }

        return markdown.Length <= SessionCoachText.FeedbackLimit
            ? new(Markdown: markdown)
            : new(Error: "The feedback exceeds Companion's 20,000-character limit. Ask for a shorter response in AI Coach defaults.");
    }

    private static string StatusMessage(HttpStatusCode status, bool test) => (int)status switch
    {
        >= 300 and < 400 => "The provider tried to redirect the request. Ask the administrator to approve the direct endpoint.",
        401 or 403 => "The provider denied access. Check the credential and model permissions in AI Connections.",
        402 or 429 => "The provider reported a billing, quota or rate-limit issue. Check your provider account before retrying.",
        404 when test => "The provider metadata endpoint or model was not found. Check the configured endpoint and model.",
        404 => "The review endpoint or model was not found. Check AI Connections.",
        400 or 413 or 422 => "The provider rejected the request. Check the model and consider sharing fewer sessions or summaries only.",
        _ => "The provider returned an error. Check its availability before retrying."
    };

    private sealed record CompatibleModel(string? Id);
    private sealed record CompatibleModels(CompatibleModel?[]? Data);
    private sealed record CompatibleReview(CompatibleChoice?[]? Choices);
    private sealed record CompatibleChoice(
        [property: JsonPropertyName("finish_reason")] string? FinishReason, CompatibleMessage? Message);
    private sealed record CompatibleMessage(string? Role, string? Content);
    private sealed record GeminiModel(string? Name, string[]? SupportedGenerationMethods);
    private sealed record GeminiReview(GeminiCandidate?[]? Candidates);
    private sealed record GeminiCandidate(string? FinishReason, GeminiContent? Content);
    private sealed record GeminiContent(GeminiPart?[]? Parts);
    private sealed record GeminiPart(string? Text, bool? Thought);
}
