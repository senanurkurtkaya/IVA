using System.Text.Json;
using Iva.Application.Abstractions;
using Iva.Domain.Notes;

namespace Iva.Infrastructure.Notes;

/// <summary>
/// Notları %LOCALAPPDATA%\IVA\notes.json dosyasında saklar. Uygulama yeniden başlatıldığında da okunur.
/// Yazma işlemi geçici dosya + taşıma ile yapılır; yarım kalmış dosya oluşmaz.
/// </summary>
public sealed class JsonFileNoteRepository : INoteRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string _filePath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public JsonFileNoteRepository(string filePath)
    {
        _filePath = filePath;
    }

    public string FilePath => _filePath;

    public async Task<Note> AddAsync(string text, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var notes = await ReadAllAsync(cancellationToken);
            var note = new Note(Guid.NewGuid(), text.Trim(), DateTimeOffset.Now);
            notes.Add(note);

            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            var temp = _filePath + ".tmp";
            await using (var stream = File.Create(temp))
            {
                await JsonSerializer.SerializeAsync(stream, notes, JsonOptions, cancellationToken);
            }

            File.Move(temp, _filePath, overwrite: true);
            return note;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<Note?> GetLastAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var notes = await ReadAllAsync(cancellationToken);
            return notes.OrderBy(n => n.CreatedAt).LastOrDefault();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<List<Note>> ReadAllAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return new List<Note>();
        }

        await using var stream = File.OpenRead(_filePath);
        return await JsonSerializer.DeserializeAsync<List<Note>>(stream, JsonOptions, cancellationToken)
               ?? new List<Note>();
    }
}
