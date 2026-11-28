namespace Iva.Application.Abstractions;

/// <summary>Yerel konuşma tanıma. 16 kHz mono WAV ses alır, Türkçe metin döndürür.</summary>
public interface ISpeechToText
{
    Task<string> TranscribeAsync(Stream wavAudio, CancellationToken cancellationToken = default);

    /// <summary>
    /// Uyandırma kelimesi kontrolü için küçük ve hızlı modelle çevirir.
    /// Motor başka bir işle meşgulse beklemez, null döner (arka plan sesleri kuyruk oluşturmasın).
    /// </summary>
    Task<string?> TryTranscribeQuickAsync(Stream wavAudio, CancellationToken cancellationToken = default);
}
