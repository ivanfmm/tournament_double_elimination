using Microsoft.EntityFrameworkCore;
using TournamentServices.Domain;

namespace TournamentServices.Repositories;

public class TeamRepository : ITeamRepository
{
    private readonly TournamentDbContext _context;

    public TeamRepository(TournamentDbContext context)
    {
        _context = context;
    }

    public async Task<Team?> GetByIdAsync(string id)
    {
        // AsNoTracking: UpdateAsync usa Update(), que adjunta la entidad de nuevo.
        return await _context.Teams.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
    }

    // deleted_at IS NULL lo pone el query filter. Se ordena solo por name: es único entre
    // filas vivas y así Postgres recorre el índice parcial team_unique_name_idx.
    public async Task<List<Team>> GetPageAsync(int skip, int take)
    {
        return await _context.Teams
            .AsNoTracking()
            .OrderBy(t => t.Name)
            .Skip(skip)
            .Take(take)
            .ToListAsync();
    }

    public async Task<Team> AddAsync(Team team)
    {
        _context.Teams.Add(team);
        await _context.SaveChangesAsync();
        return team;
    }

    public async Task UpdateAsync(Team team)
    {
        _context.Teams.Update(team);
        await _context.SaveChangesAsync();
    }

    public async Task<bool> DeleteAsync(string id)
    {
        int rowsAffected = await _context.Teams
            .Where(t => t.Id == id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(t => EF.Property<DateTime?>(t, "deleted_at"), DateTime.UtcNow));

        return rowsAffected > 0;
    }

    // deleted_at IS NULL lo pone el query filter.
    public async Task<bool> ExistsByNameAsync(string name, string? excludeId = null)
    {
        var query = _context.Teams.Where(t => t.Name == name);
        if (excludeId is not null)
        {
            query = query.Where(t => t.Id != excludeId);
        }
        return await query.AnyAsync();
    }

    public async Task<IReadOnlyList<string>> GetExistingIdsAsync(IReadOnlyCollection<string> ids)
    {
        return await _context.Teams
            .AsNoTracking()
            .Where(t => ids.Contains(t.Id))
            .Select(t => t.Id)
            .ToListAsync();
    }

    public async Task<bool> UpdateNameAsync(string id, string name)
    {
        int rowsAffected = await _context.Teams
            .Where(t => t.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.Name, name));

        return rowsAffected > 0;
    }
}
