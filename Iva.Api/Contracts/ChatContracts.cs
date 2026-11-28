namespace Iva.Api.Contracts;

public sealed record ChatRequest(string? SessionId, string Message);

public sealed record ChatResponse(
    string SessionId,
    string Reply,
    string? Action,
    bool? ActionSucceeded,
    long ReplyMs);

public sealed record ErrorResponse(string Error);

public sealed record VoiceResponse(
    string SessionId,
    string Transcript,
    string? Reply,
    string? Action,
    bool? ActionSucceeded,
    string? AudioBase64,
    string? SpeechError,
    long SpeechToTextMs = 0,
    long ReplyMs = 0,
    long TextToSpeechMs = 0);

/// <summary>
/// Sürekli dinleme sonucu. Status: "ignored" (uyandırma kelimesi yok, metin döndürülmez),
/// "wake" (yalnızca "IVA" denildi, sıradaki cümle bekleniyor), "empty" (bir şey anlaşılmadı), "reply" (yanıt verildi).
/// </summary>
public sealed record ListenResponse(
    string SessionId,
    string Status,
    string? Transcript = null,
    string? Reply = null,
    string? Action = null,
    bool? ActionSucceeded = null,
    string? AudioBase64 = null,
    string? SpeechError = null,
    long SpeechToTextMs = 0,
    long ReplyMs = 0,
    long TextToSpeechMs = 0);

public sealed record ChatStreamRequest(string? SessionId, string Message, bool Speak = true);

public sealed record SpeakRequest(string Text);

