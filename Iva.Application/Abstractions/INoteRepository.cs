using Iva.Domain.Notes;

namespace Iva.Application.Abstractions;

/// <summary>Notların kalıcı ve yerel deposu.</summary>
public interface INoteRepository
{
    Task<Note> AddAsync(string text, CancellationToken cancellationToken = default);

    Task<Note?> GetLastAsync(CancellationToken cancellationToken = default);
}
