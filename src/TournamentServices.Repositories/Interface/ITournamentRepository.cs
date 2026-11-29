using TournamentServices.Domain;
namespace TournamentServices.Repositories;

public interface ITournamentRepository : IRepository<Tournament>
{
    // Página de torneos vivos ordenados por nombre (sin grupos ni partidos).
    Task<IReadOnlyList<Tournament>> GetPageAsync(int skip, int take);
    Task<Tournament?> GetByIdWithDetailsAsync(string id);
    Task<bool> ExistsByNameAsync(string name);
}