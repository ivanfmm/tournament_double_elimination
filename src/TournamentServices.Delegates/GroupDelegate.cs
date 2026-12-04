using TournamentServices.Domain.Exceptions;
using TournamentServices.Domain;
using TournamentServices.Domain.Enums;
using TournamentServices.Repositories;

namespace TournamentServices.Delegates;

public class GroupDelegate(IGroupRepository groupRepository,ITournamentRepository tournamentRepository, ITeamRepository teamRepository) : IGroupDelegate
{
    public async Task<IReadOnlyList<Group>> GetByTournamentAsync(string tournamentId)
    {
        _ = await tournamentRepository.GetByIdAsync(tournamentId)
            ?? throw new NotFoundException($"Torneo '{tournamentId}' no encontrado.");

        return await groupRepository.GetByTournamentAsync(tournamentId);
    }

    public async Task<Group?> GetByIdAsync(string tournamentId, string groupId)
    {
        var group = await groupRepository.GetByIdAsync(groupId);

        return group is not null && group.TournamentId == tournamentId ? group : null;
    }

        public async Task<Group> CreateAsync(string tournamentId, string name)
    {
        var tournament = await tournamentRepository.GetByIdAsync(tournamentId)
            ?? throw new NotFoundException($"Torneo '{tournamentId}' no encontrado.");

        EnsureNotStarted(tournament);
 
        var group = new Group(Guid.NewGuid().ToString(), tournamentId, name);

        // Los grupos actuales se leen una vez y el nombre repetido se revisa en memoria.
        var currentGroups = await groupRepository.GetByTournamentAsync(tournamentId);
        if (currentGroups.Any(g => string.Equals(g.Name, group.Name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new BusinessRuleException($"Ya existe un grupo '{group.Name}' en este torneo.");
        }

        if (currentGroups.Count >= tournament.Format.NumberOfGroups)
        {
            throw new BusinessRuleException($"El torneo ya alcanzó el máximo de {tournament.Format.NumberOfGroups} grupos.");
 
        }
        return await groupRepository.AddAsync(group);
    }

    public async Task<Group> UpdateAsync(string tournamentId, string groupId, string name)
    {
        var group = await GetExistingGroupAsync(tournamentId, groupId);

        var newName = new Group { Name = name }.Name;

        var nameChanged = !string.Equals(group.Name, newName, StringComparison.OrdinalIgnoreCase);
        if (nameChanged && await groupRepository.ExistsByNameInTournamentAsync(tournamentId, newName))
        {
            throw new BusinessRuleException($"Ya existe un grupo '{newName}' en este torneo.");
        }

        group.Name = newName;
        await groupRepository.UpdateAsync(group);
        return group;
    }

    public async Task DeleteAsync(string tournamentId, string groupId)
    {
        await GetExistingGroupAsync(tournamentId, groupId);

        var deleted = await groupRepository.DeleteAsync(groupId);
        if (!deleted)
        {
            throw new NotFoundException($"Grupo '{groupId}' no encontrado.");
        }
    }

    public async Task AssignTeamsAsync(string tournamentId, string groupId, IReadOnlyList<string> teamIds)
    {
        var tournament = await tournamentRepository.GetByIdAsync(tournamentId)
            ?? throw new NotFoundException($"Torneo '{tournamentId}' no encontrado.");

        EnsureNotStarted(tournament);

        // Una sola lectura de los grupos del torneo: de ahí sale el grupo destino
        // y se revisa si algún equipo ya está asignado.
        var tournamentGroups = await groupRepository.GetByTournamentAsync(tournamentId);
        var group = tournamentGroups.FirstOrDefault(g => g.Id == groupId)
            ?? throw GroupNotFound(tournamentId, groupId);

        if (teamIds.Count == 0)
        {
            throw new DomainValidationException("La lista de equipos no puede venir vacía.");
        }

        if (teamIds.Count != teamIds.Distinct().Count())
        {
            throw new BusinessRuleException("La lista de equipos contiene IDs duplicados.");            
        }

        // Una consulta para todos los equipos; el error nombra el primero que no existe.
        var existingIds = (await teamRepository.GetExistingIdsAsync(teamIds)).ToHashSet();
        var missing = teamIds.FirstOrDefault(id => !existingIds.Contains(id));
        if (missing is not null)
        {
            throw new BusinessRuleException($"El equipo '{missing}' no existe.");
        }

        foreach (var teamId in teamIds)
        {
            if (tournamentGroups.Any(g => g.TeamIds.Contains(teamId)))
            {
                throw new BusinessRuleException($"El equipo '{teamId}' ya está asignado a un grupo de este torneo.");   
            }
        }

        var max = tournament.Format.MaxTeamsPerGroup;
        if (group.TeamIds.Count + teamIds.Count > max)
        {
            throw new BusinessRuleException($"No se pueden asignar los equipos. El grupo '{group.Name}' ya tiene {group.TeamIds.Count} equipos y el máximo permitido es {max}.");   
        }

        // AddTeam en memoria valida cada id; luego solo se insertan las filas nuevas.
        foreach (var teamId in teamIds)
        {
            group.AddTeam(teamId);
        }

        await groupRepository.AddTeamsAsync(groupId, teamIds);
    }

    // Una vez iniciado el torneo, los equipos inscritos ya no pueden cambiar
    private static void EnsureNotStarted(Tournament tournament)
    {
        if (tournament.Status != TournamentStatus.Created)
        {
            throw new BusinessRuleException("El torneo ya inició; no se pueden cambiar grupos ni equipos.");
        }
    }

    private async Task<Group> GetExistingGroupAsync(string tournamentId, string groupId)
    {
        var group = await groupRepository.GetByIdAsync(groupId);
        if (group is null || group.TournamentId != tournamentId)
        {
            throw GroupNotFound(tournamentId, groupId);
        }
        return group;
    }

    private static NotFoundException GroupNotFound(string tournamentId, string groupId)
        => new($"Grupo '{groupId}' no encontrado en el torneo '{tournamentId}'.");
}