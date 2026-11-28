namespace Iva.Application.Services;

public interface IAssistantService
{
    Task<AssistantReply> HandleAsync(
        string sessionId,
        string userMessage,
        CancellationToken cancellationToken = default);

    /// <summary>Komutlarda tek parça, sohbette model ürettikçe parça parça yanıt döndürür.</summary>
    IAsyncEnumerable<AssistantChunk> HandleStreamAsync(
        string sessionId,
        string userMessage,
        CancellationToken cancellationToken = default);

    void ResetSession(string sessionId);
}
