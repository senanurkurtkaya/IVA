namespace Iva.Domain.Commands;

public enum CommandKind
{
    /// <summary>Komut değil; normal sohbet olarak dil modeline gider.</summary>
    None,

    /// <summary>Beyaz listedeki bir uygulamayı aç. Argüman: uygulama kimliği.</summary>
    OpenApp,

    /// <summary>Not ekle. Argüman: not metni.</summary>
    AddNote,

    /// <summary>Son notu oku.</summary>
    ReadLastNote,

    /// <summary>Uygulama adı geçti ama açma isteği net değil; kullanıcıya sorulmalı. Argüman: uygulama kimliği.</summary>
    ConfirmOpenApp,

    /// <summary>"Not al" dendi ama içerik yok; içerik sorulmalı.</summary>
    AskNoteContent
}

public sealed record ParsedCommand(CommandKind Kind, string? Argument = null)
{
    public static ParsedCommand None { get; } = new(CommandKind.None);
}
