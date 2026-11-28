using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Iva.Application.Abstractions;
using Iva.Domain.Conversations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Iva.Infrastructure.AI;

/// <summary>Yerel Ollama sunucusunun /api/chat uç noktasını kullanır. Hiçbir veri harici servise gitmez.</summary>
public sealed class OllamaAiService : IAiService
{
    private readonly HttpClient _http;
    private readonly OllamaOptions _options;
    private readonly ILogger<OllamaAiService> _logger;

    public OllamaAiService(HttpClient http, IOptions<OllamaOptions> options, ILogger<OllamaAiService> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<string> GetResponseAsync(
        IReadOnlyList<ChatTurn> messages,
        CancellationToken cancellationToken = default)
    {
        HttpResponseMessage response;
        try
        {
            response = await _http.PostAsJsonAsync("api/chat", BuildRequest(messages, stream: false), cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw Unreachable(ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw TimedOut(ex);
        }

        using (response)
        {
            await EnsureSuccessAsync(response, cancellationToken);

            var result = await response.Content.ReadFromJsonAsync<OllamaChatResponse>(cancellationToken);
            var content = result?.Message?.Content;

            if (string.IsNullOrWhiteSpace(content))
            {
                throw new AssistantUnavailableException("Dil modeli boş bir yanıt döndürdü. Lütfen tekrar dene.");
            }

            return content;
        }
    }

    /// <summary>Yanıtı üretildikçe parça parça döndürür (Ollama stream modu).</summary>
    public async IAsyncEnumerable<string> StreamResponseAsync(
        IReadOnlyList<ChatTurn> messages,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/chat")
        {
            Content = JsonContent.Create(BuildRequest(messages, stream: true))
        };

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw Unreachable(ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw TimedOut(ex);
        }

        using (response)
        {
            await EnsureSuccessAsync(response, cancellationToken);

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var reader = new StreamReader(stream);

            string? line;
            while ((line = await reader.ReadLineAsync(cancellationToken)) is not null)
            {
                if (line.Length == 0)
                {
                    continue;
                }

                var chunk = JsonSerializer.Deserialize<OllamaChatResponse>(line);
                if (!string.IsNullOrEmpty(chunk?.Error))
                {
                    throw new AssistantUnavailableException($"Dil modeli bir hata döndürdü: {chunk.Error}");
                }

                var text = chunk?.Message?.Content;
                if (!string.IsNullOrEmpty(text))
                {
                    yield return text;
                }

                if (chunk?.Done == true)
                {
                    yield break;
                }
            }
        }
    }

    /// <summary>Modeli boş bir istekle belleğe yükler. Hata olursa sessizce geçer; asıl istekte hata mesajı gösterilir.</summary>
    public async Task PreloadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _http.PostAsJsonAsync(
                "api/generate",
                new { model = _options.Model, keep_alive = _options.KeepAlive },
                cancellationToken);
            _logger.LogInformation("Ollama modeli ön yükleme: {Model} → {Status}", _options.Model, (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning("Ollama modeli önceden yüklenemedi ({Message}). Ollama açık mı?", ex.Message);
        }
    }

    private OllamaChatRequest BuildRequest(IReadOnlyList<ChatTurn> messages, bool stream) => new(
        Model: _options.Model,
        Messages: messages.Select(m => new OllamaMessage(ToRole(m.Role), m.Content)).ToList(),
        Stream: stream,
        KeepAlive: _options.KeepAlive,
        Options: new OllamaRequestOptions(_options.Temperature, _options.ContextLength, _options.MaxResponseTokens));

    private async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        _logger.LogWarning("Ollama hata döndürdü: {Status} {Body}", response.StatusCode, body);

        if (response.StatusCode == HttpStatusCode.NotFound || body.Contains("not found", StringComparison.OrdinalIgnoreCase))
        {
            throw new AssistantUnavailableException(
                $"\"{_options.Model}\" modeli bilgisayarında bulunamadı. Bir CMD penceresinde " +
                $"\"ollama pull {_options.Model}\" komutunu çalıştırıp indirme bitince tekrar dene.");
        }

        throw new AssistantUnavailableException(
            $"Dil modeli bir hata döndürdü ({(int)response.StatusCode}). Ayrıntı: {Truncate(body, 300)}");
    }

    private AssistantUnavailableException Unreachable(Exception ex)
    {
        _logger.LogWarning(ex, "Ollama'ya bağlanılamadı ({BaseUrl}).", _options.BaseUrl);
        return new AssistantUnavailableException(
            $"Yerel dil modeline ulaşamadım ({_options.BaseUrl}). Ollama kurulu ve açık mı? " +
            "Ollama uygulamasını başlat ya da bir CMD penceresinde \"ollama serve\" çalıştır, sonra tekrar dene.", ex);
    }

    private AssistantUnavailableException TimedOut(Exception ex) => new(
        $"Dil modeli {_options.TimeoutSeconds} saniye içinde yanıt vermedi. İlk istekte model belleğe " +
        "yüklenirken bu olabilir; tekrar dene. Sürekli oluyorsa daha küçük bir model seç " +
        "(ör. Ollama__Model=gemma3:1b).", ex);

    private static string ToRole(ChatRole role) => role switch
    {
        ChatRole.System => "system",
        ChatRole.Assistant => "assistant",
        _ => "user"
    };

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max] + "…";

    private sealed record OllamaChatRequest(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("messages")] List<OllamaMessage> Messages,
        [property: JsonPropertyName("stream")] bool Stream,
        [property: JsonPropertyName("keep_alive")] string KeepAlive,
        [property: JsonPropertyName("options")] OllamaRequestOptions Options);

    private sealed record OllamaRequestOptions(
        [property: JsonPropertyName("temperature")] double Temperature,
        [property: JsonPropertyName("num_ctx")] int NumCtx,
        [property: JsonPropertyName("num_predict")] int NumPredict);

    private sealed record OllamaMessage(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] string Content);

    private sealed record OllamaChatResponse(
        [property: JsonPropertyName("message")] OllamaMessage? Message,
        [property: JsonPropertyName("done")] bool Done,
        [property: JsonPropertyName("error")] string? Error);
}
