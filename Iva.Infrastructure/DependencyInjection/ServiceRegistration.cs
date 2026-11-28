using Iva.Application.Abstractions;
using Iva.Infrastructure.AI;
using Iva.Infrastructure.Apps;
using Iva.Infrastructure.Configuration;
using Iva.Infrastructure.Conversations;
using Iva.Infrastructure.Notes;
using Iva.Infrastructure.Speech;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Iva.Infrastructure.DependencyInjection;

public static class ServiceRegistration
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<OllamaOptions>(configuration.GetSection(OllamaOptions.SectionName));

        services.AddHttpClient<IAiService, OllamaAiService>((sp, http) =>
        {
            var options = sp.GetRequiredService<IOptions<OllamaOptions>>().Value;
            http.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
            http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
        });

        services.AddSingleton<IConversationStore, InMemoryConversationStore>();

        services.Configure<WhisperOptions>(configuration.GetSection(WhisperOptions.SectionName));
        services.Configure<PiperOptions>(configuration.GetSection(PiperOptions.SectionName));
        services.AddSingleton<WhisperSpeechToText>();
        services.AddSingleton<ISpeechToText>(sp => sp.GetRequiredService<WhisperSpeechToText>());
        services.AddSingleton<PiperTextToSpeech>();
        services.AddSingleton<ITextToSpeech>(sp => sp.GetRequiredService<PiperTextToSpeech>());

        services.AddSingleton<LocalComponentChecker>();

        // Notlar: Notes:FilePath ayarı yoksa %LOCALAPPDATA%\IVA\notes.json
        var notesPath = IvaPaths.Resolve(configuration["Notes:FilePath"] ?? "notes.json");
        services.AddSingleton<INoteRepository>(new JsonFileNoteRepository(notesPath));

        services.AddSingleton<IAppLauncher, WindowsAppLauncher>();

        services.AddHostedService<WarmupService>();

        return services;
    }
}
