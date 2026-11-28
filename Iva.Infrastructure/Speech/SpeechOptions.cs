namespace Iva.Infrastructure.Speech;

public sealed class WhisperOptions
{
    public const string SectionName = "Whisper";

    /// <summary>ggml model dosyası. Göreli yol %LOCALAPPDATA%\IVA klasörüne göredir.</summary>
    public string ModelPath { get; set; } = @"models\ggml-small.bin";

    public string Language { get; set; } = "tr";

    /// <summary>Whisper'a verilen ipucu metni; "IVA" isminin doğru yazılmasına yardım eder. Boş bırakılabilir.</summary>
    public string Prompt { get; set; } = "IVA, merhaba.";

    /// <summary>
    /// "IVA" kontrolü için hızlı model. Dosya yoksa ana model kullanılır.
    /// </summary>
    public string WakeModelPath { get; set; } = @"models\ggml-base.bin";

    /// <summary>
    /// Kullanılacak CPU çekirdeği sayısı. 0 = otomatik (4). Intel'in P/E çekirdekli dizüstü işlemcilerinde
    /// fazla çekirdek genelde yavaşlatır.
    /// </summary>
    public int Threads { get; set; }

    /// <summary>Uygulama açılırken modeli belleğe yükle.</summary>
    public bool PreloadOnStartup { get; set; } = true;
}

public sealed class PiperOptions
{
    public const string SectionName = "Piper";

    /// <summary>piper.exe yolu (piper_windows_amd64.zip içinden çıkar).</summary>
    public string ExecutablePath { get; set; } = @"piper\piper.exe";

    /// <summary>Ses modeli. Aynı klasörde .onnx.json dosyası da bulunmalıdır.</summary>
    public string VoiceModelPath { get; set; } = @"voices\tr_TR-fahrettin-medium.onnx";

    public int TimeoutSeconds { get; set; } = 60;
}
