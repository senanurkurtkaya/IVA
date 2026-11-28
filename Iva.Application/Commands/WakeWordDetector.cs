using System.Text.RegularExpressions;

namespace Iva.Application.Commands;

/// <summary>
/// Cümlenin "IVA" ile başlayıp başlamadığını kontrol eder ve uyandırma kelimesini çıkarır.
/// Whisper ismi farklı yazabildiği için yakın biçimler (İva, Ivaa, Eva, Hiva) de kabul edilir.
/// "Hey IVA", "Merhaba IVA", "Selam IVA" gibi başlangıçlar da geçerlidir.
/// </summary>
public static class WakeWordDetector
{
    private static readonly Regex WakeWord = new(
        @"^[\s\p{P}]*(?:(?:hey|merhaba|selam|hadi)[\s\p{P}]+)?(?:[İIıi]\s?[Vv][Aa]+|[Ee][Vv][Aa]|[Hh][İIıi][Vv][Aa])(?![\p{L}])[\s\p{P}]*(?<rest>.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.Compiled);

    // Whisper'ın "IVA"yı yazabildiği yakın biçimler (ölçülen örnek: "Tv'a bugün nasılsın?").
    // Kesme işareti ve Türkçe karakterler katlanmış, küçük harfli hâlleri.
    private static readonly HashSet<string> SoundAlikes = new(StringComparer.Ordinal)
    {
        "iva", "ivaa", "iiva", "ivah", "eva", "hiva", "yiva", "iba", "ifa", "ayva", "diva", "tva", "tiva", "tivi", "ivva",
        "ewa", "eba", "ivo", "iwa", "yva", "iya", "ibah"
    };

    // "iva"ya bir harf uzaklıktaki ama gerçek kelime/isim olan biçimler.
    private static readonly HashSet<string> NotWakeWords = new(StringComparer.Ordinal)
    {
        "evan", "ivan", "iyi", "ve", "va", "ia", "ila", "ina", "isa", "iki", "ana", "ava", "ova", "eve", "evi", "eda", "ela", "ima", "ira", "iha"
    };

    private static readonly Regex FirstWord = new(
        @"^[\s\p{P}]*(?:(?:hey|merhaba|selam|hadi)[\s\p{P}]+)?(?<word>[\p{L}'’]+)(?![\p{L}])(?<rest>.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.Compiled);

    /// <summary>Uyandırma kelimesi varsa true döner; <paramref name="rest"/> kelimeden sonraki kısımdır (boş olabilir).</summary>
    public static bool TryStrip(string text, out string rest)
    {
        text ??= string.Empty;

        var match = WakeWord.Match(text);
        if (match.Success)
        {
            rest = Clean(match.Groups["rest"].Value);
            return true;
        }

        var first = FirstWord.Match(text);
        if (first.Success)
        {
            var word = CommandParser.Normalize(first.Groups["word"].Value).Replace(" ", string.Empty);
            if (!NotWakeWords.Contains(word) && (SoundAlikes.Contains(word) || IsOneEditFromIva(word)))
            {
                rest = Clean(first.Groups["rest"].Value);
                return true;
            }
        }

        rest = string.Empty;
        return false;
    }

    private static bool IsOneEditFromIva(string word)
    {
        const string target = "iva";
        if (word.Length < 2 || word.Length > 4)
        {
            return false;
        }

        // Levenshtein mesafesi <= 1
        var prev = new int[target.Length + 1];
        var curr = new int[target.Length + 1];
        for (var j = 0; j <= target.Length; j++)
        {
            prev[j] = j;
        }

        for (var i = 1; i <= word.Length; i++)
        {
            curr[0] = i;
            for (var j = 1; j <= target.Length; j++)
            {
                var cost = word[i - 1] == target[j - 1] ? 0 : 1;
                curr[j] = Math.Min(Math.Min(curr[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }

            (prev, curr) = (curr, prev);
        }

        return prev[target.Length] <= 1;
    }

    private static string Clean(string value) => value.Trim().TrimStart(',', '.', '!', ';', ':', '-', '–', ' ').Trim();
}
