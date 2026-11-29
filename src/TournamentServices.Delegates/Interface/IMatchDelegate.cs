using TournamentServices.Domain;

namespace TournamentServices.Delegates;

public interface IMatchDelegate
{
    Task<IReadOnlyList<Match>> GetByTournamentAsync(string tournamentId);
    Task<Match?> GetByIdAsync(string id);
    Task<Match> CreateAsync(string tournamentId, string homeTeamId, string visitorTeamId, string? groupId = null);
    // tournamentId: el partido debe ser de ese torneo (404 si no).
    Task<Match> UpdateScoreAsync(string tournamentId, string matchId, int homeTeamScore, int visitorTeamScore);
    Task DeleteAsync(string tournamentId, string matchId);
}
