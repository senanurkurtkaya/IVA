using System.Text;

namespace Iva.Application.Services;

/// <summary>
/// Akış hâlinde gelen metinden tamamlanmış cümleleri ayırır; her cümle hazır olur olmaz seslendirilebilsin.
/// Çok kısa parçalar ("Evet.") bir sonraki cümleyle birleştirilir, böylece ses kesik kesik olmaz.
/// </summary>
public static class SentenceSplitter
{
    public static IReadOnlyList<string> TakeComplete(StringBuilder buffer, int minLength = 12)
    {
        var result = new List<string>();
        var text = buffer.ToString();
        var start = 0;

        for (var i = 0; i < text.Length - 1; i++)
        {
            var c = text[i];
            if ((c is '.' or '!' or '?' or '…' or '\n') && char.IsWhiteSpace(text[i + 1]))
            {
                var sentence = text[start..(i + 1)].Trim();
                if (sentence.Length >= minLength)
                {
                    result.Add(sentence);
                    start = i + 1;
                }
            }
        }

        if (start > 0)
        {
            buffer.Remove(0, start);
        }

        return result;
    }
}
