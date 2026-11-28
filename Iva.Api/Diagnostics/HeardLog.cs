using System.Collections.Concurrent;

namespace Iva.Api.Diagnostics;

/// <summary>
/// Yalnızca geliştirme modunda ve arayüzden "Tanılama" açıkken: Whisper'ın duyduğu son 20 metni bellekte tutar.
/// Uyandırma kelimesinin nasıl yazıldığını görmek içindir. Diske yazılmaz, uygulama kapanınca silinir.
/// </summary>
public sealed class HeardLog
{
    private readonly ConcurrentQueue<HeardEntry> _entries = new();

    public void Add(string model, string text, string status)
    {
        _entries.Enqueue(new HeardEntry(DateTimeOffset.Now, model, text, status));
        while (_entries.Count > 20 && _entries.TryDequeue(out _))
        {
        }
    }

    public IReadOnlyList<HeardEntry> Snapshot() => _entries.ToArray();

    public void Clear() => _entries.Clear();
}

public sealed record HeardEntry(DateTimeOffset At, string Model, string Text, string Status);
