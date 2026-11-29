using TournamentServices.Domain;
namespace TournamentServices.Delegates;

public interface ITournamentDelegate
{
    Task<Tournament> GetByIdAsync(string id);
    // Valida page >= 1 y 1 <= pageSize <= Paging.MaxPageSize (si no, DomainValidationException).
    Task<IReadOnlyList<Tournament>> GetPageAsync(int page, int pageSize);
    Task<Tournament> CreateAsync(Tournament tournament);
    Task<Tournament> UpdateAsync(Tournament tournament);
    Task<Tournament> PatchAsync(string id, TournamentPatch patch);
    Task DeleteAsync(string id);
}