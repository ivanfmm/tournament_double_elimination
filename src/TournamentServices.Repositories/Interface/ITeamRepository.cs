using TournamentServices.Domain;

namespace TournamentServices.Repositories;


public interface ITeamRepository : IRepository<Team>
{
    // Página de equipos vivos ordenados por nombre.
    Task<List<Team>> GetPageAsync(int skip, int take);
    // excludeId: para el PUT, que el propio equipo no cuente como duplicado.
    Task<bool> ExistsByNameAsync(string name, string? excludeId = null);

    // De los ids dados, regresa los que sí existen (una sola consulta).
    Task<IReadOnlyList<string>> GetExistingIdsAsync(IReadOnlyCollection<string> ids);

    // UPDATE solo del nombre, sin leer antes. false = no existe.
    Task<bool> UpdateNameAsync(string id, string name);
}
