using Iva.Domain.Conversations;

namespace Iva.Application.Abstractions;

/// <summary>Yerel dil modeli. Verilen mesaj geçmişine göre bir yanıt üretir.</summary>
public interface IAiService
{
    Task<string> GetResponseAsync(
        IReadOnlyList<ChatTurn> messages,
        CancellationToken cancellationToken = default);

    /// <summary>Yanıtı üretildikçe parça parça döndürür; ilk cümle hazır olur olmaz seslendirmeye başlamak için.</summary>
    IAsyncEnumerable<string> StreamResponseAsync(
        IReadOnlyList<ChatTurn> messages,
        CancellationToken cancellationToken = default);
}
