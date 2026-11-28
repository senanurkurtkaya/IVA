using System.Text;
using Iva.Application.Abstractions;
using Iva.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Whisper.net;

namespace Iva.Infrastructure.Speech;

/// <summary>
/// whisper.cpp tabanlı Whisper.net ile tamamen yerel konuşma tanıma.
/// Model bir kez yüklenir ve tekil (singleton) olarak paylaşılır.
/// </summary>
public sealed class WhisperSpeechToText : ISpeechToText, IDisposable
{
    private readonly WhisperOptions _options;
    private readonly ILogger<WhisperSpeechToText> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, WhisperFactory> _factories = new(StringComparer.OrdinalIgnoreCase);

    public WhisperSpeechToText(IOptions<WhisperOptions> options, ILogger<WhisperSpeechToText> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public string ResolvedModelPath => IvaPaths.Resolve(_options.ModelPath);

    public string ResolvedWakeModelPath => IvaPaths.Resolve(_options.WakeModelPath);

    public async Task<string?> TryTranscribeQuickAsync(Stream wavAudio, CancellationToken cancellationToken = default)
    {
        if (!await _gate.WaitAsync(0, cancellationToken))
        {
            return null;
        }

        try
        {
            var path = File.Exists(ResolvedWakeModelPath) ? ResolvedWakeModelPath : ResolvedModelPath;
            return await RunAsync(GetFactory(path), wavAudio, cancellationToken);
        }
        catch (AssistantUnavailableException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Hızlı ses tanıma başarısız.");
            return string.Empty;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string> TranscribeAsync(Stream wavAudio, CancellationToken cancellationToken = default)
    {
        // whisper.cpp yoğun CPU kullanır; aynı anda tek tanıma çalıştırıyoruz.
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await RunAsync(GetFactory(ResolvedModelPath), wavAudio, cancellationToken);
        }
        catch (AssistantUnavailableException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Whisper ses tanıma hatası.");
            throw new AssistantUnavailableException(
                "Ses kaydını metne çeviremedim. Kayıt çok kısa ya da bozuk olabilir; tekrar dene. " +
                $"Ayrıntı: {ex.Message}", ex);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<string> RunAsync(WhisperFactory factory, Stream wavAudio, CancellationToken cancellationToken)
    {
        var builder = factory.CreateBuilder()
            .WithLanguage(_options.Language)
            .WithThreads(ThreadCount);

        if (!string.IsNullOrWhiteSpace(_options.Prompt))
        {
            builder = builder.WithPrompt(_options.Prompt);
        }

        await using var processor = builder.Build();

        var text = new StringBuilder();
        await foreach (var segment in processor.ProcessAsync(wavAudio, cancellationToken))
        {
            text.Append(segment.Text);
        }

        return text.ToString().Trim();
    }

    private int ThreadCount =>
        _options.Threads > 0 ? _options.Threads : Math.Clamp(Environment.ProcessorCount, 1, 4);

    /// <summary>Modeli belleğe yükler. Model yoksa sessizce geçer; asıl istekte hata mesajı gösterilir.</summary>
    public async Task PreloadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(ResolvedModelPath))
        {
            _logger.LogWarning("Whisper modeli bulunamadı, ön yükleme atlandı: {Path}", ResolvedModelPath);
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var started = System.Diagnostics.Stopwatch.StartNew();
            GetFactory(ResolvedModelPath);
            if (File.Exists(ResolvedWakeModelPath))
            {
                GetFactory(ResolvedWakeModelPath);
            }
            else
            {
                _logger.LogWarning("Hızlı uyandırma modeli yok ({Path}); \"IVA\" kontrolü ana modelle yapılacak ve yavaş olacak.", ResolvedWakeModelPath);
            }

            _logger.LogInformation("Whisper modelleri {Ms} ms'de yüklendi ({Threads} çekirdek).", started.ElapsedMilliseconds, ThreadCount);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Whisper modeli önceden yüklenemedi.");
        }
        finally
        {
            _gate.Release();
        }
    }

    private WhisperFactory GetFactory(string path)
    {
        if (_factories.TryGetValue(path, out var existing))
        {
            return existing;
        }

        if (!File.Exists(path))
        {
            throw new AssistantUnavailableException(
                $"Konuşma tanıma modeli bulunamadı: {path}. README'deki \"Whisper modelini indir\" adımını uygula " +
                "veya Whisper__ModelPath ortam değişkeniyle doğru dosyayı göster.");
        }

        _logger.LogInformation("Whisper modeli yükleniyor: {Path}", path);
        var factory = WhisperFactory.FromPath(path);
        _factories[path] = factory;
        return factory;
    }

    public void Dispose()
    {
        foreach (var factory in _factories.Values)
        {
            factory.Dispose();
        }
        _gate.Dispose();
    }
}
