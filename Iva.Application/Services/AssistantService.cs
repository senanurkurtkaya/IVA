using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Iva.Application.Abstractions;
using Iva.Application.Commands;
using Iva.Domain.Commands;
using Iva.Domain.Conversations;

namespace Iva.Application.Services;

/// <summary>
/// Kullanıcı mesajını işler: önce kural tabanlı komutları dener, komut değilse yerel dil modeliyle sohbet eder.
/// Eylemler yalnızca <see cref="CommandParser"/> sonucuna göre, sabit bir listeden çalıştırılır.
/// </summary>
public sealed class AssistantService : IAssistantService
{
    /// <summary>Modele gönderilecek en fazla geçmiş mesaj sayısı.</summary>
    private const int MaxHistoryTurns = 20;

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    private readonly IAiService _ai;
    private readonly IConversationStore _conversations;
    private readonly INoteRepository _notes;
    private readonly IAppLauncher _apps;

    public AssistantService(
        IAiService ai,
        IConversationStore conversations,
        INoteRepository notes,
        IAppLauncher apps)
    {
        _ai = ai;
        _conversations = conversations;
        _notes = notes;
        _apps = apps;
    }

    public async Task<AssistantReply> HandleAsync(
        string sessionId,
        string userMessage,
        CancellationToken cancellationToken = default)
    {
        var text = userMessage.Trim();

        var reply = await TryHandlePendingAsync(sessionId, text, cancellationToken)
                    ?? await TryHandleCommandAsync(sessionId, CommandParser.Parse(text), cancellationToken);

        if (reply is not null)
        {
            Remember(sessionId, text, reply.Reply);
            return reply;
        }

        return await ChatAsync(sessionId, text, cancellationToken);
    }

    public async IAsyncEnumerable<AssistantChunk> HandleStreamAsync(
        string sessionId,
        string userMessage,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var text = userMessage.Trim();

        var commandReply = await TryHandlePendingAsync(sessionId, text, cancellationToken)
                           ?? await TryHandleCommandAsync(sessionId, CommandParser.Parse(text), cancellationToken);

        if (commandReply is not null)
        {
            Remember(sessionId, text, commandReply.Reply);
            yield return new AssistantChunk(commandReply.Reply, commandReply);
            yield break;
        }

        var full = new StringBuilder();
        await foreach (var delta in _ai.StreamResponseAsync(BuildMessages(sessionId, text), cancellationToken))
        {
            full.Append(delta);
            yield return new AssistantChunk(delta);
        }

        var reply = full.ToString().Trim();
        if (reply.Length == 0)
        {
            throw new AssistantUnavailableException("Dil modeli boş bir yanıt döndürdü. Lütfen tekrar dene.");
        }

        // Yanıt tamamlanınca geçmişe yazılır; yarıda kesilirse yazılmaz.
        Remember(sessionId, text, reply);
        yield return new AssistantChunk(string.Empty, new AssistantReply(reply));
    }

    public void ResetSession(string sessionId) => _conversations.Clear(sessionId);

    private async Task<AssistantReply?> TryHandlePendingAsync(string sessionId, string text, CancellationToken ct)
    {
        var pending = _conversations.TakePending(sessionId);
        if (pending is null)
        {
            return null;
        }

        switch (pending.Kind)
        {
            case CommandKind.OpenApp:
                if (CommandParser.IsYes(text))
                {
                    return await OpenAppAsync(pending.Argument!, ct);
                }

                if (CommandParser.IsNo(text))
                {
                    return new AssistantReply("Tamam, açmıyorum.");
                }

                // Ne evet ne hayır: bekleyen eylemi bırakıp mesajı normal işle.
                return null;

            case CommandKind.AddNote:
                if (CommandParser.IsNo(text))
                {
                    return new AssistantReply("Tamam, not almaktan vazgeçtim.");
                }

                return await AddNoteAsync(text, ct);

            default:
                return null;
        }
    }

    private async Task<AssistantReply?> TryHandleCommandAsync(string sessionId, ParsedCommand command, CancellationToken ct)
    {
        switch (command.Kind)
        {
            case CommandKind.OpenApp:
                return await OpenAppAsync(command.Argument!, ct);

            case CommandKind.ConfirmOpenApp:
                _conversations.SetPending(sessionId, new PendingAction(CommandKind.OpenApp, command.Argument));
                return new AssistantReply($"{KnownApps.DisplayName(command.Argument!)}'ni açmamı ister misin?");

            case CommandKind.AddNote:
                return await AddNoteAsync(command.Argument!, ct);

            case CommandKind.AskNoteContent:
                _conversations.SetPending(sessionId, new PendingAction(CommandKind.AddNote));
                return new AssistantReply("Tabii, ne not almamı istersin?");

            case CommandKind.ReadLastNote:
                return await ReadLastNoteAsync(ct);

            default:
                return null;
        }
    }

    private async Task<AssistantReply> OpenAppAsync(string appId, CancellationToken ct)
    {
        var name = KnownApps.DisplayName(appId);
        var action = $"{name}'ni aç";
        var result = await _apps.LaunchAsync(appId, ct);

        return result.Success
            ? new AssistantReply($"{name}'ni açtım.", action, true)
            : new AssistantReply($"{name}'ni açamadım. {result.Error}".Trim(), action, false);
    }

    private async Task<AssistantReply> AddNoteAsync(string text, CancellationToken ct)
    {
        try
        {
            var note = await _notes.AddAsync(text, ct);
            return new AssistantReply($"Not aldım: {note.Text}", "Not al", true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new AssistantReply($"Notu kaydedemedim: {ex.Message}", "Not al", false);
        }
    }

    private async Task<AssistantReply> ReadLastNoteAsync(CancellationToken ct)
    {
        try
        {
            var note = await _notes.GetLastAsync(ct);
            if (note is null)
            {
                return new AssistantReply("Henüz kayıtlı bir notun yok.", "Son notu oku", true);
            }

            var when = note.CreatedAt.ToLocalTime().ToString("d MMMM HH:mm", Turkish);
            return new AssistantReply($"Son notun, {when} tarihli: {note.Text}", "Son notu oku", true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return new AssistantReply($"Notlarını okuyamadım: {ex.Message}", "Son notu oku", false);
        }
    }

    private List<ChatTurn> BuildMessages(string sessionId, string text)
    {
        var history = _conversations.GetHistory(sessionId);
        var messages = new List<ChatTurn>(history.Count + 2)
        {
            new(ChatRole.System, AssistantPrompts.System)
        };
        messages.AddRange(history.TakeLast(MaxHistoryTurns));
        messages.Add(new ChatTurn(ChatRole.User, text));
        return messages;
    }

    private async Task<AssistantReply> ChatAsync(string sessionId, string text, CancellationToken ct)
    {
        var messages = BuildMessages(sessionId, text);

        // Model hata verirse mesaj geçmişe yazılmaz; böylece tekrar denendiğinde çift kayıt olmaz.
        var reply = (await _ai.GetResponseAsync(messages, ct)).Trim();

        Remember(sessionId, text, reply);
        return new AssistantReply(reply);
    }

    private void Remember(string sessionId, string userText, string reply)
    {
        _conversations.Append(sessionId, new ChatTurn(ChatRole.User, userText));
        _conversations.Append(sessionId, new ChatTurn(ChatRole.Assistant, reply));
    }
}
