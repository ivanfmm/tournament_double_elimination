using TournamentServices.Domain.Exceptions;
using TournamentServices.Domain;
using TournamentServices.Domain.Enums;
using TournamentServices.Repositories;

namespace TournamentServices.Delegates;

public class MatchDelegate(IMatchRepository matchRepository, ITournamentRepository tournamentRepository, IGroupRepository groupRepository) : IMatchDelegate
{
    public Task<IReadOnlyList<Match>> GetByTournamentAsync(string tournamentId)
        => matchRepository.GetByTournamentAsync(tournamentId);

    public Task<Match?> GetByIdAsync(string id)
        => matchRepository.GetByIdAsync(id);

    public async Task<Match> CreateAsync(string tournamentId, string homeTeamId, string visitorTeamId, string? groupId = null)
    {
        var tournament = await tournamentRepository.GetByIdAsync(tournamentId)
            ?? throw new NotFoundException($"Torneo '{tournamentId}' no encontrado.");

        // En doble eliminacion los partidos solo los crea el bracket
        if (tournament.Format.Type == TournamentType.DoubleElimination)
        {
            throw new BusinessRuleException("En doble eliminación los partidos los genera el bracket: usa POST /tournaments/{id}/start.");
        }

        if (string.Equals(homeTeamId, visitorTeamId, StringComparison.Ordinal))
        {
            throw new BusinessRuleException("El equipo local y el visitante no pueden ser el mismo.");
        }
        var groups = await groupRepository.GetByTournamentAsync(tournamentId);

        if (groupId is not null)
        {
            var group = groups.FirstOrDefault(g => g.Id == groupId) ?? throw new BusinessRuleException($"El grupo '{groupId}' no pertenece al torneo.");

            EnsureTeamIn(group.TeamIds, homeTeamId, "local", "al grupo");
            EnsureTeamIn(group.TeamIds, visitorTeamId, "visitante", "al grupo");
        }
        else
        {
            var tournamentTeamIds = groups.SelectMany(g => g.TeamIds).ToHashSet();
            EnsureTeamIn(tournamentTeamIds, homeTeamId, "local", "al torneo");
            EnsureTeamIn(tournamentTeamIds, visitorTeamId, "visitante", "al torneo");
        }

        var match = new Match(Guid.NewGuid().ToString(), tournamentId, homeTeamId, visitorTeamId, groupId);
        return await matchRepository.AddAsync(match);
    }

    public async Task<Match> UpdateScoreAsync(string tournamentId, string matchId, int homeTeamScore, int visitorTeamScore)
    {
        var match = await GetInTournamentAsync(tournamentId, matchId);

        if (match.BracketKey is not null)
        {
            throw new BusinessRuleException("Este partido es del bracket: usa PATCH /tournaments/{id}/bracket/matches/{matchId}/score.");
        }

        match.SetScore(new Score(homeTeamScore, visitorTeamScore));

        await matchRepository.UpdateAsync(match);
        return match;
    }

    public async Task DeleteAsync(string tournamentId, string matchId)
    {
        var match = await GetInTournamentAsync(tournamentId, matchId);

        if (match.BracketKey is not null)
        {
            throw new BusinessRuleException("No se puede borrar un partido del bracket.");
        }

        var deleted = await matchRepository.DeleteAsync(matchId);
        if (!deleted)
        {
            throw new NotFoundException($"Partido '{matchId}' no encontrado.");
        }
    }

    // Una sola lectura del partido (antes la ruta lo leía y aquí se volvía a leer).
    private async Task<Match> GetInTournamentAsync(string tournamentId, string matchId)
    {
        var match = await matchRepository.GetByIdAsync(matchId);
        if (match is null || match.TournamentId != tournamentId)
        {
            throw new NotFoundException($"Partido '{matchId}' no encontrado en el torneo '{tournamentId}'.");
        }
        return match;
    }

    private static void EnsureTeamIn(IEnumerable<string> teamIds, string teamId, string role, string scope)
    {
        if (!teamIds.Contains(teamId))
        {
            throw new BusinessRuleException($"El equipo {role} '{teamId}' no pertenece {scope}.");
        }
    }
}