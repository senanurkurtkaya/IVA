namespace Iva.Application.Services;

/// <summary>Kullanıcıya dönülecek yanıt. Bir eylem çalıştırıldıysa sonucu da içerir.</summary>
public sealed record AssistantReply(
    string Reply,
    string? Action = null,
    bool? ActionSucceeded = null);

/// <summary>Akış hâlinde yanıtın bir parçası. Final doluysa yanıt bitmiştir.</summary>
public sealed record AssistantChunk(string Delta, AssistantReply? Final = null);
