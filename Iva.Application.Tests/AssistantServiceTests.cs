using System.Runtime.CompilerServices;
using Iva.Application.Abstractions;
using Iva.Application.Services;
using Iva.Domain.Conversations;
using Iva.Infrastructure.Conversations;
using Iva.Infrastructure.Notes;

namespace Iva.Application.Tests;

public class AssistantServiceTests : IDisposable
{
    private readonly string _notesFile = Path.Combine(Path.GetTempPath(), $"iva-test-{Guid.NewGuid():N}.json");
    private readonly FakeAi _ai = new();
    private readonly FakeLauncher _launcher = new();
    private readonly InMemoryConversationStore _store = new();

    private AssistantService CreateService() =>
        new(_ai, _store, new JsonFileNoteRepository(_notesFile), _launcher);

    [Fact]
    public async Task Sohbet_gecmisi_ayni_oturumda_modele_gonderilir()
    {
        var service = CreateService();

        await service.HandleAsync("s1", "Bugün çok yoruldum, biraz konuşalım");
        await service.HandleAsync("s1", "Az önce neden yorgun olduğumu söylemiştim?");

        var last = _ai.Calls.Last();
        Assert.Equal(ChatRole.System, last[0].Role);
        Assert.Contains(last, m => m.Role == ChatRole.User && m.Content.Contains("çok yoruldum"));
        Assert.Contains(last, m => m.Role == ChatRole.Assistant);
    }

    [Fact]
    public async Task Farkli_oturumlar_birbirini_gormez()
    {
        var service = CreateService();

        await service.HandleAsync("s1", "Bugün çok yoruldum");
        await service.HandleAsync("s2", "Merhaba");

        Assert.DoesNotContain(_ai.Calls.Last(), m => m.Content.Contains("yoruldum"));
    }

    [Fact]
    public async Task Soru_cumlesi_uygulama_acmaz_modele_gider()
    {
        var service = CreateService();

        var reply = await service.HandleAsync("s1", "Hesap Makinesi'ni nasıl açarım?");

        Assert.Equal(0, _launcher.LaunchCount);
        Assert.Null(reply.Action);
        Assert.Single(_ai.Calls);
    }

    [Fact]
    public async Task Acma_komutu_launcheri_cagirir_ve_modeli_cagirmaz()
    {
        var service = CreateService();

        var reply = await service.HandleAsync("s1", "Hesap Makinesi'ni aç");

        Assert.Equal(1, _launcher.LaunchCount);
        Assert.True(reply.ActionSucceeded);
        Assert.Empty(_ai.Calls);
    }

    [Fact]
    public async Task Basarisiz_acma_gercek_durumu_bildirir()
    {
        _launcher.Result = new LaunchResult(false, "calc.exe bulunamadı.");
        var service = CreateService();

        var reply = await service.HandleAsync("s1", "Hesap Makinesi'ni aç");

        Assert.False(reply.ActionSucceeded);
        Assert.Contains("açamadım", reply.Reply);
        Assert.Contains("calc.exe bulunamadı", reply.Reply);
    }

    [Fact]
    public async Task Belirsiz_istek_once_sorar_evet_denince_acar()
    {
        var service = CreateService();

        var ask = await service.HandleAsync("s1", "Hesap makinesi");
        Assert.Equal(0, _launcher.LaunchCount);
        Assert.Contains("ister misin", ask.Reply);

        var done = await service.HandleAsync("s1", "Evet");
        Assert.Equal(1, _launcher.LaunchCount);
        Assert.True(done.ActionSucceeded);
    }

    [Fact]
    public async Task Not_yeniden_baslatmadan_sonra_okunur()
    {
        await CreateService().HandleAsync("s1", "Not al, yarın kargoyu hazırla");

        // Yeni depo ve yeni bellek = uygulamanın yeniden başlatılması
        var restarted = new AssistantService(
            _ai, new InMemoryConversationStore(), new JsonFileNoteRepository(_notesFile), _launcher);
        var reply = await restarted.HandleAsync("s9", "Son notumu oku");

        Assert.Contains("yarın kargoyu hazırla", reply.Reply);
        Assert.True(reply.ActionSucceeded);
    }

    [Fact]
    public async Task Not_yokken_bunu_soyler()
    {
        var reply = await CreateService().HandleAsync("s1", "Son notumu oku");

        Assert.Contains("Henüz kayıtlı bir notun yok", reply.Reply);
    }

    [Fact]
    public async Task Akis_yaniti_parca_parca_gelir_ve_gecmise_yazilir()
    {
        var service = CreateService();
        var chunks = new List<AssistantChunk>();

        await foreach (var chunk in service.HandleStreamAsync("s1", "Bugün çok yoruldum"))
        {
            chunks.Add(chunk);
        }

        Assert.True(chunks.Count > 2);
        Assert.Equal("Seni dinliyorum. Anlat bakalım.", chunks.Last().Final!.Reply);
        Assert.Contains(_store.GetHistory("s1"), t => t.Role == ChatRole.Assistant && t.Content == "Seni dinliyorum. Anlat bakalım.");
    }

    [Fact]
    public async Task Akista_komut_tek_parca_doner_ve_modeli_cagirmaz()
    {
        var chunks = new List<AssistantChunk>();
        await foreach (var chunk in CreateService().HandleStreamAsync("s1", "Hesap Makinesi'ni aç"))
        {
            chunks.Add(chunk);
        }

        Assert.Single(chunks);
        Assert.True(chunks[0].Final!.ActionSucceeded);
        Assert.Empty(_ai.Calls);
    }

    public void Dispose()
    {
        if (File.Exists(_notesFile))
        {
            File.Delete(_notesFile);
        }
    }

    private sealed class FakeAi : IAiService
    {
        public List<IReadOnlyList<ChatTurn>> Calls { get; } = new();

        public Task<string> GetResponseAsync(IReadOnlyList<ChatTurn> messages, CancellationToken cancellationToken = default)
        {
            Calls.Add(messages.ToList());
            return Task.FromResult("Seni dinliyorum.");
        }

        public async IAsyncEnumerable<string> StreamResponseAsync(
            IReadOnlyList<ChatTurn> messages,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Calls.Add(messages.ToList());
            foreach (var part in new[] { "Seni ", "dinliyorum. ", "Anlat bakalım." })
            {
                await Task.Yield();
                yield return part;
            }
        }
    }

    private sealed class FakeLauncher : IAppLauncher
    {
        public int LaunchCount { get; private set; }

        public LaunchResult Result { get; set; } = new(true);

        public Task<LaunchResult> LaunchAsync(string appId, CancellationToken cancellationToken = default)
        {
            LaunchCount++;
            return Task.FromResult(Result);
        }
    }
}
