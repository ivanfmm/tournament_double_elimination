using TournamentServices.Domain;

namespace TournamentServices.Delegates;

public interface ITeamDelegate
{
    Task<Team?> GetByIdAsync(string id);
    // Valida page >= 1 y 1 <= pageSize <= Paging.MaxPageSize (si no, DomainValidationException).
    Task<List<Team>> GetPageAsync(int page, int pageSize);
    Task<Team> CreateAsync(Team team);
    Task<Team> UpdateAsync(string id, Team team);
    Task DeleteAsync(string id);
}
