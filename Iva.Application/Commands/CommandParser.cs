using System.Globalization;
using System.Text.RegularExpressions;
using Iva.Domain.Commands;

namespace Iva.Application.Commands;

/// <summary>
/// Türkçe cümleden önceden tanımlı komutları kural tabanlı olarak çıkarır.
/// Dil modeli kullanılmaz; böylece model çıktısı hiçbir zaman bir eyleme dönüşmez.
/// </summary>
public static class CommandParser
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private const RegexOptions Opts = RegexOptions.CultureInvariant | RegexOptions.Compiled;

    // "Not al, yarın kargoyu hazırla" / "Şunu not al: ..." / "Bir not ekler misin ..."
    // Orijinal metne uygulanır; not içeriğinin büyük/küçük harfi korunur. Türkçe karaktersiz yazım da kabul edilir.
    private static readonly Regex AddNote = new(
        @"^\s*(?:l[üu]tfen\s+)?(?:bir\s+|[şs]unu\s+|[şs][öo]yle\s+bir\s+)?not\s+(?:al|et|ekle|yaz)(?:[ıi]r\s*m[ıi]s[ıi]n|ar\s*m[ıi]s[ıi]n|abilir\s*m[ıi]s[ıi]n|sana|[ıi]n)?(?![\p{L}])[\s,:;.\-–—]*(?<content>.*)$",
        Opts | RegexOptions.IgnoreCase | RegexOptions.Singleline);

    // Aşağıdaki kalıplar Normalize() çıktısına uygulanır: küçük harf ve Türkçe karakterler ASCII'ye katlanmış
    // (ç→c, ş→s, ğ→g, ı→i, ö→o, ü→u). Böylece "aç" ile "ac", "nasıl" ile "nasil" aynı sayılır.

    // "Nasıl açarım?", "neden" vb.: bilgi isteği, eylem değil.
    private static readonly Regex HowQuestion = new(
        @"\b(nasil|neden|niye|nicin|nerede|nereden|nereye|hangi|ne\s+ise|ne\s+zaman)\b", Opts);

    private static readonly Regex ReadLastNote = new(
        @"\bson\s+not\w*\b.*\b(oku|okur\s*musun|okuyabilir\s*misin|okusana|okuyun|soyle|soyler\s*misin|soylesene|ne|neydi|nedir|goster)\b", Opts);

    private static readonly Regex CalculatorAlias = new(
        @"\b(hesap\s*makin[ea]\w*|calculator|calc)\b", Opts);

    // Emir, rica veya istek kipi. "açarım", "açılır", "açık" gibi biçimler eşleşmez.
    private static readonly Regex OpenVerb = new(
        @"\b(ac|acin|acsana|aciver|acsin|acalim|acar\s*misin|acar\s*misiniz|acabilir\s*misin|acabilir\s*misiniz|acmani\s+istiyorum|acmanizi\s+istiyorum|acman\s+lazim|baslat|baslatin|baslatsana|baslatir\s*misin|calistir|calistirin|calistirsana|calistirir\s*misin)\b", Opts);

    private static readonly Regex Definition = new(@"\b(nedir|ne\s+demek)\b", Opts);

    private static readonly Regex Yes = new(
        @"^(evet|olur|tamam|ac|acabilirsin|lutfen|tabii|tabi|elbette|he|hi\s*hi)\b", Opts);

    private static readonly Regex No = new(
        @"^(hayir|yok|istemiyorum|vazgec|gerek\s+yok|bos\s*ver|iptal)\b", Opts);

    public static ParsedCommand Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return ParsedCommand.None;
        }

        var note = AddNote.Match(text);
        if (note.Success)
        {
            var content = CleanNoteContent(note.Groups["content"].Value);
            if (content.Length == 0)
            {
                return new ParsedCommand(CommandKind.AskNoteContent);
            }

            // "Not al nasıl kullanılır?" gibi bir soru not içeriği değildir.
            if (!(content.EndsWith('?') && HowQuestion.IsMatch(Normalize(content))))
            {
                return new ParsedCommand(CommandKind.AddNote, content);
            }
        }

        var normalized = Normalize(text);

        if (HowQuestion.IsMatch(normalized))
        {
            return ParsedCommand.None;
        }

        if (ReadLastNote.IsMatch(normalized))
        {
            return new ParsedCommand(CommandKind.ReadLastNote);
        }

        if (CalculatorAlias.IsMatch(normalized))
        {
            if (OpenVerb.IsMatch(normalized))
            {
                return new ParsedCommand(CommandKind.OpenApp, KnownApps.Calculator);
            }

            if (Definition.IsMatch(normalized))
            {
                return ParsedCommand.None;
            }

            return new ParsedCommand(CommandKind.ConfirmOpenApp, KnownApps.Calculator);
        }

        return ParsedCommand.None;
    }

    public static bool IsYes(string text) => Yes.IsMatch(Normalize(text));

    public static bool IsNo(string text) => No.IsMatch(Normalize(text));

    /// <summary>
    /// Küçük harfe çevirir (Türkçe kurallarıyla), Türkçe karakterleri ASCII'ye katlar,
    /// kesme işaretlerini ve noktalamayı temizler.
    /// </summary>
    public static string Normalize(string text)
    {
        var lower = FoldTurkish(text.Trim().ToLower(Turkish));
        lower = Regex.Replace(lower, @"['’‘ʼ`´]", string.Empty);
        lower = Regex.Replace(lower, @"[^\p{L}\p{Nd}\s]", " ");
        return Regex.Replace(lower, @"\s+", " ").Trim();
    }

    private static string FoldTurkish(string text)
    {
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = chars[i] switch
            {
                'ç' => 'c',
                'ş' => 's',
                'ğ' => 'g',
                'ı' => 'i',
                'ö' => 'o',
                'ü' => 'u',
                'â' => 'a',
                'î' => 'i',
                'û' => 'u',
                _ => chars[i]
            };
        }

        // Türkçe dışı kültürde "İ".ToLower() → "i" + birleşik nokta (U+0307) olabilir.
        return new string(chars).Replace("\u0307", string.Empty);
    }

    private static string CleanNoteContent(string content) =>
        content.Trim().Trim('"', '“', '”', '\'').Trim();
}
