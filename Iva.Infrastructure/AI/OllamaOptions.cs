namespace Iva.Infrastructure.AI;

public sealed class OllamaOptions
{
    public const string SectionName = "Ollama";

    /// <summary>Ollama sunucusunun adresi. Varsayılan yerel kurulum adresidir.</summary>
    public string BaseUrl { get; set; } = "http://localhost:11434";

    /// <summary>Kullanılacak model. Ör: gemma3:4b (varsayılan), gemma3:1b (düşük RAM).</summary>
    public string Model { get; set; } = "gemma3:4b";

    public double Temperature { get; set; } = 0.7;

    /// <summary>Modelin bağlam penceresi (token).</summary>
    public int ContextLength { get; set; } = 4096;

    /// <summary>CPU'da ilk yanıt (model yükleme) uzun sürebilir.</summary>
    public int TimeoutSeconds { get; set; } = 180;

    /// <summary>Bir yanıtta üretilecek en fazla token. Kısa tutmak yanıt süresini düşürür.</summary>
    public int MaxResponseTokens { get; set; } = 200;

    /// <summary>Uygulama açılırken modeli belleğe yükle (ilk yanıt beklemesini ortadan kaldırır).</summary>
    public bool PreloadOnStartup { get; set; } = true;

    /// <summary>Modelin bellekte tutulma süresi (Ollama keep_alive biçimi).</summary>
    public string KeepAlive { get; set; } = "30m";
}
