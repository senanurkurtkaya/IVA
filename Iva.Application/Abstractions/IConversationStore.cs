using Iva.Domain.Commands;
using Iva.Domain.Conversations;

namespace Iva.Application.Abstractions;

/// <summary>Oturum bazlı kısa süreli sohbet belleği.</summary>
public interface IConversationStore
{
    IReadOnlyList<ChatTurn> GetHistory(string sessionId);

    void Append(string sessionId, ChatTurn turn);

    /// <summary>Onay veya ek bilgi bekleyen eylemi döndürür ve temizler.</summary>
    PendingAction? TakePending(string sessionId);

    void SetPending(string sessionId, PendingAction action);

    void Clear(string sessionId);
}
