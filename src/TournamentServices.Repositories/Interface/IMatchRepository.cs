using TournamentServices.Domain;

namespace TournamentServices.Repositories;

public interface IMatchRepository : IRepository<Match>
{
    Task<IReadOnlyList<Match>> GetByTournamentAsync(string tournamentId);

    // Inserta varios partidos con un solo SaveChanges.
    Task AddRangeAsync(IEnumerable<Match> matches);

    // Soft delete de todos los partidos del torneo en un solo UPDATE. Regresa las filas.
    Task<int> DeleteByTournamentAsync(string tournamentId);
}
