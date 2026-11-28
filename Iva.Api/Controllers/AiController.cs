using Iva.Api.Contracts;
using Iva.Api.Diagnostics;
using Iva.Application.Abstractions;
using Iva.Application.Commands;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Iva.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace Iva.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AiController : ControllerBase
{
    private readonly IAssistantService _assistant;
    private readonly ISpeechToText _speechToText;
    private readonly ITextToSpeech _textToSpeech;
    private readonly ILogger<AiController> _logger;
    private readonly HeardLog _heardLog;
    private readonly IWebHostEnvironment _environment;

    public AiController(
        IAssistantService assistant,
        ISpeechToText speechToText,
        ITextToSpeech textToSpeech,
        ILogger<AiController> logger,
        HeardLog heardLog,
        IWebHostEnvironment environment)
    {
        _heardLog = heardLog;
        _environment = environment;
        _assistant = assistant;
        _speechToText = speechToText;
        _textToSpeech = textToSpeech;
        _logger = logger;
    }

    /// <summary>Yazılı sohbet. sessionId boşsa yeni bir oturum açılır ve yanıtla döner.</summary>
    [HttpPost("chat")]
    public async Task<IActionResult> Chat(
        [FromBody] ChatRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
        {
            return BadRequest(new ErrorResponse("Mesaj boş olamaz."));
        }

        var sessionId = NormalizeSessionId(request.SessionId);

        try
        {
            var watch = Stopwatch.StartNew();
            var reply = await _assistant.HandleAsync(sessionId, request.Message, cancellationToken);
            return Ok(new ChatResponse(sessionId, reply.Reply, reply.Action, reply.ActionSucceeded, watch.ElapsedMilliseconds));
        }
        catch (AssistantUnavailableException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new ErrorResponse(ex.Message));
        }
    }

    private static readonly JsonSerializerOptions StreamJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// Akışlı sohbet (NDJSON). Model yanıtı ürettikçe tamamlanan her cümle hemen seslendirilip gönderilir;
    /// böylece IVA tüm yanıtı beklemeden konuşmaya başlar. Olaylar:
    /// {"type":"start"} → {"type":"sentence","text","audioBase64"}… → {"type":"done",…} veya {"type":"error","error"}.
    /// </summary>
    [HttpPost("chat/stream")]
    public async Task ChatStream([FromBody] ChatStreamRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            await Response.WriteAsJsonAsync(new ErrorResponse("Mesaj boş olamaz."), cancellationToken);
            return;
        }

        var sessionId = NormalizeSessionId(request.SessionId);
        var watch = Stopwatch.StartNew();
        var sentences = Channel.CreateUnbounded<string>();
        AssistantReply? final = null;
        string? error = null;

        // Üretici: modelden gelen parçaları cümlelere böler. Tüketici (aşağıda) her cümleyi seslendirip yazar.
        // Yanıta yalnızca tüketici yazar; böylece aynı anda iki yazma olmaz.
        var producer = Task.Run(async () =>
        {
            var buffer = new StringBuilder();
            try
            {
                await foreach (var chunk in _assistant.HandleStreamAsync(sessionId, request.Message, cancellationToken))
                {
                    buffer.Append(chunk.Delta);
                    foreach (var sentence in SentenceSplitter.TakeComplete(buffer))
                    {
                        await sentences.Writer.WriteAsync(sentence, cancellationToken);
                    }

                    if (chunk.Final is not null)
                    {
                        final = chunk.Final;
                    }
                }

                var rest = buffer.ToString().Trim();
                if (rest.Length > 0)
                {
                    await sentences.Writer.WriteAsync(rest, cancellationToken);
                }
            }
            catch (AssistantUnavailableException ex)
            {
                error = ex.Message;
            }
            finally
            {
                sentences.Writer.TryComplete();
            }
        }, cancellationToken);

        Response.ContentType = "application/x-ndjson; charset=utf-8";
        Response.Headers.CacheControl = "no-cache";
        await WriteEventAsync(new { type = "start", sessionId }, cancellationToken);

        long firstSentenceMs = 0;
        await foreach (var sentence in sentences.Reader.ReadAllAsync(cancellationToken))
        {
            string? audio = null;
            string? speechError = null;
            if (request.Speak)
            {
                (audio, speechError) = await TrySynthesizeAsync(sentence, cancellationToken);
            }

            if (firstSentenceMs == 0)
            {
                firstSentenceMs = watch.ElapsedMilliseconds;
            }

            await WriteEventAsync(new { type = "sentence", text = sentence, audioBase64 = audio, speechError }, cancellationToken);
        }

        await producer;

        if (error is not null)
        {
            await WriteEventAsync(new { type = "error", error }, cancellationToken);
            return;
        }

        _logger.LogInformation("Akışlı yanıt: ilk cümle {First} ms, toplam {Total} ms", firstSentenceMs, watch.ElapsedMilliseconds);

        await WriteEventAsync(new
        {
            type = "done",
            sessionId,
            reply = final?.Reply,
            action = final?.Action,
            actionSucceeded = final?.ActionSucceeded,
            firstSentenceMs,
            replyMs = watch.ElapsedMilliseconds
        }, cancellationToken);
    }

    private async Task WriteEventAsync(object payload, CancellationToken cancellationToken)
    {
        await Response.WriteAsync(JsonSerializer.Serialize(payload, StreamJson) + "\n", cancellationToken);
        await Response.Body.FlushAsync(cancellationToken);
    }

    /// <summary>
    /// Sesli sohbet: 16 kHz mono WAV kaydı alır → Whisper ile metne çevirir → yanıt üretir → Piper ile seslendirir.
    /// Seslendirme başarısız olsa bile metin yanıtı döner (SpeechError alanında neden yazar).
    /// </summary>
    [HttpPost("voice")]
    [RequestSizeLimit(50_000_000)]
    public async Task<IActionResult> Voice(
        IFormFile audio,
        [FromForm] string? sessionId,
        CancellationToken cancellationToken)
    {
        if (audio is null || audio.Length == 0)
        {
            return BadRequest(new ErrorResponse("Ses kaydı boş."));
        }

        var id = NormalizeSessionId(sessionId);

        string transcript;
        var watch = Stopwatch.StartNew();
        try
        {
            await using var stream = audio.OpenReadStream();
            transcript = await _speechToText.TranscribeAsync(stream, cancellationToken);
        }
        catch (AssistantUnavailableException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new ErrorResponse(ex.Message));
        }

        var sttMs = watch.ElapsedMilliseconds;

        if (IsEmptyTranscript(transcript))
        {
            return Ok(new VoiceResponse(id, transcript, "Seni duyamadım, bir daha söyler misin?", null, null, null, null, sttMs));
        }

        AssistantReply reply;
        watch.Restart();
        try
        {
            reply = await _assistant.HandleAsync(id, transcript, cancellationToken);
        }
        catch (AssistantUnavailableException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new VoiceResponse(id, transcript, null, null, null, null, ex.Message, sttMs, watch.ElapsedMilliseconds));
        }

        var replyMs = watch.ElapsedMilliseconds;
        watch.Restart();
        var (audioBase64, speechError) = await TrySynthesizeAsync(reply.Reply, cancellationToken);
        var ttsMs = watch.ElapsedMilliseconds;

        _logger.LogInformation(
            "Sesli istek süreleri: ses→metin {Stt} ms, yanıt {Reply} ms, seslendirme {Tts} ms, ses uzunluğu {Bytes} bayt",
            sttMs, replyMs, ttsMs, audio.Length);

        return Ok(new VoiceResponse(id, transcript, reply.Reply, reply.Action, reply.ActionSucceeded,
            audioBase64, speechError, sttMs, replyMs, ttsMs));
    }

    /// <summary>
    /// "IVA" uyandırma kelimesiyle sürekli dinleme. Arayüz konuşma bölümlerini (16 kHz WAV) gönderir.
    /// awake=false: önce hızlı modelle yalnızca "IVA" denip denmediğine bakılır; denmediyse metin kaydedilmeden atılır.
    ///              Denmişse aynı ses doğru metin için ana modelle tekrar çevrilir.
    /// awake=true : (IVA az önce uyandı veya soru sordu) cümle doğrudan ana modelle çevrilir.
    /// respond=false: yalnızca metni döndürür (status "heard"); yanıtı arayüz /chat ile ister. Böylece
    ///                kullanıcı söylediğini hemen ekranda görür.
    /// </summary>
    [HttpPost("listen")]
    [RequestSizeLimit(50_000_000)]
    public async Task<IActionResult> Listen(
        IFormFile audio,
        [FromForm] string? sessionId,
        [FromForm] bool awake,
        [FromForm] bool respond = true,
        [FromForm] bool debug = false,
        CancellationToken cancellationToken = default)
    {
        var diagnostics = debug && _environment.IsDevelopment();
        if (audio is null || audio.Length == 0)
        {
            return BadRequest(new ErrorResponse("Ses kaydı boş."));
        }

        var id = NormalizeSessionId(sessionId);
        var watch = Stopwatch.StartNew();
        string message;
        string heard;
        string? quickRest = null;

        try
        {
            if (!awake)
            {
                string? quick;
                await using (var quickStream = audio.OpenReadStream())
                {
                    quick = await _speechToText.TryTranscribeQuickAsync(quickStream, cancellationToken);
                }

                if (quick is null)
                {
                    return Ok(new ListenResponse(id, "busy", SpeechToTextMs: watch.ElapsedMilliseconds));
                }

                var hasWake = WakeWordDetector.TryStrip(quick, out var rest);
                if (diagnostics)
                {
                    _heardLog.Add("hızlı", quick, hasWake ? "IVA bulundu" : "yok sayıldı");
                }

                if (!hasWake)
                {
                    // Uyandırma kelimesi yok: metni döndürme, kaydetme (tanılama kapalıyken hiçbir yere yazılmaz).
                    return Ok(new ListenResponse(id, "ignored",
                        Transcript: diagnostics ? quick : null,
                        SpeechToTextMs: watch.ElapsedMilliseconds));
                }

                // Hızlı model yalnızca "IVA"yı duyduysa, sorunun devamı kaçmasın diye ana modelle yine de bakılır.
                quickRest = IsEmptyTranscript(rest) ? null : rest;
            }

            await using (var stream = audio.OpenReadStream())
            {
                heard = (await _speechToText.TranscribeAsync(stream, cancellationToken)).Trim();
            }

            if (IsEmptyTranscript(heard))
            {
                heard = string.Empty;
            }

            if (diagnostics)
            {
                _heardLog.Add("ana", heard, "çevrildi");
            }

            if (WakeWordDetector.TryStrip(heard, out var mainRest))
            {
                message = mainRest;
            }
            else
            {
                // Ana model ismi farklı yazdıysa hızlı modelin bulduğu kalanı kullan.
                message = quickRest ?? heard;
            }
        }
        catch (AssistantUnavailableException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new ErrorResponse(ex.Message));
        }

        var sttMs = watch.ElapsedMilliseconds;

        // Hızlı model yalnızca "IVA" duyduysa ve ana model de tek bir kelimeden fazlasını duymadıysa: sadece uyandırma.
        var onlyWake = !awake && quickRest is null && WordCount(message) <= 1;
        if (IsEmptyTranscript(message) || onlyWake)
        {
            return Ok(new ListenResponse(id, awake ? "empty" : "wake", heard, SpeechToTextMs: sttMs));
        }

        if (!respond)
        {
            return Ok(new ListenResponse(id, "heard", message, SpeechToTextMs: sttMs));
        }

        AssistantReply reply;
        watch.Restart();
        try
        {
            reply = await _assistant.HandleAsync(id, message, cancellationToken);
        }
        catch (AssistantUnavailableException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new ListenResponse(id, "error", message, SpeechError: ex.Message, SpeechToTextMs: sttMs));
        }

        var replyMs = watch.ElapsedMilliseconds;
        watch.Restart();
        var (audioBase64, speechError) = await TrySynthesizeAsync(reply.Reply, cancellationToken);

        return Ok(new ListenResponse(id, "reply", message, reply.Reply, reply.Action, reply.ActionSucceeded,
            audioBase64, speechError, sttMs, replyMs, watch.ElapsedMilliseconds));
    }

    /// <summary>Verilen metni Türkçe seslendirir ve WAV döndürür.</summary>
    [HttpPost("speak")]
    public async Task<IActionResult> Speak([FromBody] SpeakRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
        {
            return BadRequest(new ErrorResponse("Metin boş olamaz."));
        }

        try
        {
            var wav = await _textToSpeech.SynthesizeAsync(request.Text, cancellationToken);
            return File(wav, "audio/wav");
        }
        catch (AssistantUnavailableException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new ErrorResponse(ex.Message));
        }
    }

    /// <summary>Oturumun sohbet geçmişini siler.</summary>
    [HttpDelete("session/{sessionId}")]
    public IActionResult ResetSession(string sessionId)
    {
        _assistant.ResetSession(sessionId);
        return NoContent();
    }

    private async Task<(string? AudioBase64, string? Error)> TrySynthesizeAsync(string text, CancellationToken cancellationToken)
    {
        try
        {
            var wav = await _textToSpeech.SynthesizeAsync(text, cancellationToken);
            return (Convert.ToBase64String(wav), null);
        }
        catch (AssistantUnavailableException ex)
        {
            _logger.LogWarning("Seslendirme yapılamadı: {Message}", ex.Message);
            return (null, ex.Message);
        }
    }

    /// <summary>
    /// Whisper sessizlikte veya gürültüde "[BLANK_AUDIO]", "(müzik)" gibi işaretler ya da altyazı kalıpları
    /// ("Altyazı M.K.", "İzlediğiniz için teşekkürler") uydurabilir. Bunlar boş sayılır.
    /// </summary>
    private static bool IsEmptyTranscript(string transcript)
    {
        var cleaned = System.Text.RegularExpressions.Regex.Replace(transcript ?? string.Empty, @"\[[^\]]*\]|\([^)]*\)|\*[^*]*\*", string.Empty).Trim();
        if (cleaned.Length == 0)
        {
            return true;
        }

        var normalized = CommandParser.Normalize(cleaned);
        if (normalized.Replace(" ", string.Empty).Length < 2)
        {
            return true;
        }

        return HallucinationPatterns.IsMatch(normalized) || IsDialogueNoise(cleaned);
    }

    private static readonly System.Text.RegularExpressions.Regex HallucinationPatterns = new(
        @"^(altyazi\b.*|izlediginiz icin tesekkur.*|abone ol.*|begenmeyi unutmayin.*|muzik|alkis|gulme sesi)$",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>"-Horlu. -Horlu." gibi tire ile başlayan tekrarlar Whisper'ın gürültüde ürettiği altyazı kalıbıdır.</summary>
    private static bool IsDialogueNoise(string text)
    {
        var trimmed = text.TrimStart();
        if (!trimmed.StartsWith('-') && !trimmed.StartsWith('–'))
        {
            return false;
        }

        var parts = trimmed.Split(new[] { '-', '–' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => CommandParser.Normalize(p))
            .Where(p => p.Length > 0)
            .ToList();

        return parts.Count == 0 || parts.Distinct().Count() == 1 || parts.All(p => !p.Contains(' '));
    }

    /// <summary>Geliştirme modunda, tanılama açıkken duyulan son metinler.</summary>
    [HttpGet("debug/heard")]
    public IActionResult DebugHeard()
    {
        if (!_environment.IsDevelopment())
        {
            return NotFound();
        }

        return Ok(_heardLog.Snapshot());
    }

    private static int WordCount(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    private static string NormalizeSessionId(string? sessionId) =>
        string.IsNullOrWhiteSpace(sessionId) ? Guid.NewGuid().ToString("N") : sessionId.Trim();
}
