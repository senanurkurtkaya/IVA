using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Iva.Infrastructure.AI;
using Iva.Infrastructure.Speech;
using Microsoft.Extensions.Options;

namespace Iva.Infrastructure.Configuration;

public sealed record LocalComponentStatus(
    bool OllamaReachable,
    string OllamaModel,
    bool OllamaModelInstalled,
    string WhisperModelPath,
    bool WhisperModelFound,
    string WhisperWakeModelPath,
    bool WhisperWakeModelFound,
    string PiperPath,
    bool PiperFound,
    string VoicePath,
    bool VoiceFound,
    string DataDirectory);

/// <summary>Yerel bileşenlerin (Ollama, Whisper modeli, Piper) hazır olup olmadığını kontrol eder.</summary>
public sealed class LocalComponentChecker
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly OllamaOptions _ollama;
    private readonly WhisperSpeechToText _whisper;
    private readonly PiperTextToSpeech _piper;

    public LocalComponentChecker(
        IHttpClientFactory httpClientFactory,
        IOptions<OllamaOptions> ollama,
        WhisperSpeechToText whisper,
        PiperTextToSpeech piper)
    {
        _httpClientFactory = httpClientFactory;
        _ollama = ollama.Value;
        _whisper = whisper;
        _piper = piper;
    }

    public async Task<LocalComponentStatus> CheckAsync(CancellationToken cancellationToken = default)
    {
        var reachable = false;
        var installed = false;

        try
        {
            var http = _httpClientFactory.CreateClient();
            http.Timeout = TimeSpan.FromSeconds(3);
            var tags = await http.GetFromJsonAsync<TagsResponse>(
                _ollama.BaseUrl.TrimEnd('/') + "/api/tags", cancellationToken);
            reachable = true;
            installed = tags?.Models?.Any(m => IsSameModel(m.Name, _ollama.Model)) == true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            reachable = false;
        }

        return new LocalComponentStatus(
            reachable,
            _ollama.Model,
            installed,
            _whisper.ResolvedModelPath,
            File.Exists(_whisper.ResolvedModelPath),
            _whisper.ResolvedWakeModelPath,
            File.Exists(_whisper.ResolvedWakeModelPath),
            _piper.ResolvedExecutablePath,
            File.Exists(_piper.ResolvedExecutablePath),
            _piper.ResolvedVoicePath,
            File.Exists(_piper.ResolvedVoicePath) && File.Exists(_piper.ResolvedVoicePath + ".json"),
            IvaPaths.DataDirectory);
    }

    // "gemma3" ile "gemma3:latest" aynı modeldir.
    private static bool IsSameModel(string? installed, string configured)
    {
        static string Normalize(string name) => name.Contains(':') ? name : name + ":latest";
        return installed is not null &&
               string.Equals(Normalize(installed), Normalize(configured), StringComparison.OrdinalIgnoreCase);
    }

    private sealed record TagsResponse([property: JsonPropertyName("models")] List<TagModel>? Models);

    private sealed record TagModel([property: JsonPropertyName("name")] string? Name);
}
