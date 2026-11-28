using System.Collections.Concurrent;
using Iva.Application.Abstractions;
using Iva.Domain.Commands;
using Iva.Domain.Conversations;

namespace Iva.Infrastructure.Conversations;

/// <summary>
/// Sohbet geçmişini yalnızca bellekte tutar. Uygulama kapandığında veya oturum sıfırlandığında silinir.
/// </summary>
public sealed class InMemoryConversationStore : IConversationStore
{
    private const int MaxStoredTurns = 40;

    private readonly ConcurrentDictionary<string, List<ChatTurn>> _sessions = new();

    public IReadOnlyList<ChatTurn> GetHistory(string sessionId)
    {
        if (!_sessions.TryGetValue(sessionId, out var turns))
        {
            return Array.Empty<ChatTurn>();
        }

        lock (turns)
        {
            return turns.ToArray();
        }
    }

    public void Append(string sessionId, ChatTurn turn)
    {
        var turns = _sessions.GetOrAdd(sessionId, _ => new List<ChatTurn>());
        lock (turns)
        {
            turns.Add(turn);
            if (turns.Count > MaxStoredTurns)
            {
                turns.RemoveRange(0, turns.Count - MaxStoredTurns);
            }
        }
    }

    private readonly ConcurrentDictionary<string, PendingAction> _pending = new();

    public PendingAction? TakePending(string sessionId) =>
        _pending.TryRemove(sessionId, out var action) ? action : null;

    public void SetPending(string sessionId, PendingAction action) => _pending[sessionId] = action;

    public void Clear(string sessionId)
    {
        _sessions.TryRemove(sessionId, out _);
        _pending.TryRemove(sessionId, out _);
    }
}
