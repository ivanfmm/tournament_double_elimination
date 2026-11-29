using TournamentServices.Domain;

namespace TournamentServices.Repositories;


public interface ITeamRepository : IRepository<Team>
{
    // Página de equipos vivos ordenados por nombre.
    Task<List<Team>> GetPageAsync(int skip, int take);
    Task<bool> ExistsByNameAsync(string name);
}
