namespace Iva.Application.Abstractions;

/// <summary>Yerel Türkçe ses sentezi. WAV baytları döndürür.</summary>
public interface ITextToSpeech
{
    Task<byte[]> SynthesizeAsync(string text, CancellationToken cancellationToken = default);
}
