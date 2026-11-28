namespace Iva.Application.Abstractions;

/// <summary>
/// Yerel bir bileşen (Ollama, Whisper modeli, Piper) çalışmıyor veya eksik olduğunda fırlatılır.
/// Mesaj doğrudan kullanıcıya gösterilecek şekilde Türkçe ve yönlendirici yazılır.
/// </summary>
public sealed class AssistantUnavailableException : Exception
{
    public AssistantUnavailableException(string userMessage, Exception? inner = null)
        : base(userMessage, inner)
    {
    }
}
