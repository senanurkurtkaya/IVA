using Iva.Application.Abstractions;
using Iva.Infrastructure.AI;
using Iva.Infrastructure.Speech;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Iva.Infrastructure.Configuration;

/// <summary>
/// Uygulama açıldıktan hemen sonra Whisper ve Ollama modellerini arka planda belleğe yükler.
/// Böylece ilk sesli/yazılı istekte model yükleme beklemesi yaşanmaz. Uygulamanın açılmasını geciktirmez.
/// </summary>
public sealed class WarmupService : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly WhisperSpeechToText _whisper;
    private readonly IOptions<WhisperOptions> _whisperOptions;
    private readonly IOptions<OllamaOptions> _ollamaOptions;

    public WarmupService(
        IServiceProvider services,
        WhisperSpeechToText whisper,
        IOptions<WhisperOptions> whisperOptions,
        IOptions<OllamaOptions> ollamaOptions)
    {
        _services = services;
        _whisper = whisper;
        _whisperOptions = whisperOptions;
        _ollamaOptions = ollamaOptions;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Sunucunun dinlemeye başlamasına izin ver.
        await Task.Yield();

        var tasks = new List<Task>();

        if (_ollamaOptions.Value.PreloadOnStartup)
        {
            tasks.Add(Task.Run(async () =>
            {
                using var scope = _services.CreateScope();
                if (scope.ServiceProvider.GetRequiredService<IAiService>() is OllamaAiService ollama)
                {
                    await ollama.PreloadAsync(stoppingToken);
                }
            }, stoppingToken));
        }

        if (_whisperOptions.Value.PreloadOnStartup)
        {
            tasks.Add(Task.Run(() => _whisper.PreloadAsync(stoppingToken), stoppingToken));
        }

        try
        {
            await Task.WhenAll(tasks);
        }
        catch (OperationCanceledException)
        {
            // Uygulama kapanırken iptal edildi.
        }
    }
}
