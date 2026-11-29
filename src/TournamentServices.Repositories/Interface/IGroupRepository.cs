using TournamentServices.Domain;

namespace TournamentServices.Repositories;
public interface IGroupRepository : IRepository<Group>
{
    Task<IReadOnlyList<Group>> GetByTournamentAsync(string tournamentId);
    Task<bool> ExistsByNameInTournamentAsync(string tournamentId, string name);

    // Solo inserta filas en group_teams (un SaveChanges); no vuelve a guardar el grupo.
    Task AddTeamsAsync(string groupId, IReadOnlyCollection<string> teamIds);

    // Soft delete de todos los grupos del torneo en un solo UPDATE. Regresa las filas.
    Task<int> DeleteByTournamentAsync(string tournamentId);
}
