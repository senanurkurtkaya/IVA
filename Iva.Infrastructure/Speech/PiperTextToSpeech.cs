using System.Diagnostics;
using System.Text;
using Iva.Application.Abstractions;
using Iva.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Iva.Infrastructure.Speech;

/// <summary>
/// Piper'ı sabit argümanlarla ayrı bir süreç olarak çalıştırır. Metin komut satırına değil,
/// standart girdiye yazılır; böylece metin hiçbir zaman komut olarak yorumlanmaz.
/// </summary>
public sealed class PiperTextToSpeech : ITextToSpeech
{
    private readonly PiperOptions _options;
    private readonly ILogger<PiperTextToSpeech> _logger;

    public PiperTextToSpeech(IOptions<PiperOptions> options, ILogger<PiperTextToSpeech> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public string ResolvedExecutablePath => IvaPaths.Resolve(_options.ExecutablePath);

    public string ResolvedVoicePath => IvaPaths.Resolve(_options.VoiceModelPath);

    public async Task<byte[]> SynthesizeAsync(string text, CancellationToken cancellationToken = default)
    {
        var exe = ResolvedExecutablePath;
        var voice = ResolvedVoicePath;

        if (!File.Exists(exe))
        {
            throw new AssistantUnavailableException(
                $"Piper bulunamadı: {exe}. README'deki \"Piper'ı indir\" adımını uygula veya Piper__ExecutablePath ayarını düzelt.");
        }

        if (!File.Exists(voice) || !File.Exists(voice + ".json"))
        {
            throw new AssistantUnavailableException(
                $"Türkçe ses modeli eksik: {voice} (ve yanındaki .onnx.json). README'deki \"Türkçe sesi indir\" adımını uygula.");
        }

        var outputFile = Path.Combine(Path.GetTempPath(), $"iva-tts-{Guid.NewGuid():N}.wav");

        var startInfo = new ProcessStartInfo
        {
            FileName = exe,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardErrorEncoding = Encoding.UTF8,
            StandardOutputEncoding = Encoding.UTF8
        };
        startInfo.ArgumentList.Add("--model");
        startInfo.ArgumentList.Add(voice);
        startInfo.ArgumentList.Add("--output_file");
        startInfo.ArgumentList.Add(outputFile);

        try
        {
            using var process = new Process { StartInfo = startInfo };
            process.Start();

            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);

            // Piper her satırı ayrı bir cümle grubu olarak işler; tek satıra indiriyoruz.
            var singleLine = text.ReplaceLineEndings(" ").Trim();
            await process.StandardInput.WriteLineAsync(singleLine.AsMemory(), cancellationToken);
            process.StandardInput.Close();

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                TryKill(process);
                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                throw new AssistantUnavailableException(
                    $"Sesli yanıt {_options.TimeoutSeconds} saniyede oluşturulamadı.");
            }

            var stderr = await stderrTask;
            await stdoutTask;

            if (process.ExitCode != 0 || !File.Exists(outputFile))
            {
                _logger.LogWarning("Piper başarısız oldu ({Code}): {Error}", process.ExitCode, stderr);
                throw new AssistantUnavailableException(
                    $"Piper sesli yanıtı oluşturamadı (çıkış kodu {process.ExitCode}). Ayrıntı: {Tail(stderr, 300)}");
            }

            return await File.ReadAllBytesAsync(outputFile, cancellationToken);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new AssistantUnavailableException($"Piper başlatılamadı: {ex.Message}", ex);
        }
        finally
        {
            try
            {
                if (File.Exists(outputFile))
                {
                    File.Delete(outputFile);
                }
            }
            catch (IOException)
            {
                // Geçici dosya silinemezse sorun değil.
            }
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static string Tail(string value, int max) =>
        value.Length <= max ? value.Trim() : "…" + value[^max..].Trim();
}
