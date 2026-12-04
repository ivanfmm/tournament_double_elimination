using TournamentServices.Domain.Exceptions;
using TournamentServices.Domain;
using TournamentServices.Domain.Enums;
using TournamentServices.Repositories;

namespace TournamentServices.Delegates;

public class TournamentDelegate(ITournamentRepository tournamentRepository, IGroupRepository groupRepository, IMatchRepository matchRepository, ITransactionRunner transactionRunner) : ITournamentDelegate
{
    public async Task<Tournament> GetByIdAsync(string id)
        => await tournamentRepository.GetByIdWithDetailsAsync(id)
           ?? throw new NotFoundException($"Torneo '{id}' no encontrado.");

    public async Task<IReadOnlyList<Tournament>> GetPageAsync(int page, int pageSize)
    {
        Paging.Validate(page, pageSize);
        var skip = Paging.Skip(page, pageSize);
        return skip is null ? Array.Empty<Tournament>() : await tournamentRepository.GetPageAsync(skip.Value, pageSize);
    }

    public async Task<Tournament> CreateAsync(Tournament tournament)
    {
        EnsureNameAndFormat(tournament);

        if (await tournamentRepository.ExistsByNameAsync(tournament.Name))
        {
            throw new DuplicateNameException($"Ya existe un torneo con el nombre '{tournament.Name}'.");
        }

        tournament.Id = Guid.NewGuid().ToString();

        tournament.Groups.Clear();
        tournament.Matches.Clear();

        return await tournamentRepository.AddAsync(tournament);
    }

    // PUT y PATCH solo leen el torneo; los grupos se cargan solo si cambia el formato
    // (los partidos ya no se leen: no hacen falta para validar).
    public async Task<Tournament> UpdateAsync(Tournament tournament)
    {
        var existing = await GetWithoutDetailsAsync(tournament.Id);

        EnsureNameAndFormat(tournament);
        if (existing.Format != tournament.Format)
        {
            EnsureNotStarted(existing);
            await EnsureFormatFitsExistingGroupsAsync(existing, tournament.Format);
        }

        if (existing.Name != tournament.Name && await tournamentRepository.ExistsByNameAsync(tournament.Name))
        {
            throw new DuplicateNameException($"Ya existe un torneo con el nombre '{tournament.Name}'.");
        }

        existing.Name = tournament.Name;
        existing.Format = tournament.Format;

        await tournamentRepository.UpdateAsync(existing);
        return existing;
    }

    public async Task<Tournament> PatchAsync(string id, TournamentPatch patch)
    {
        var existing = await GetWithoutDetailsAsync(id);

        var newName = patch.Name is null ? existing.Name : new Tournament { Name = patch.Name }.Name;

        var newFormat = existing.Format;
        if (patch.HasFormatChanges)
        {
            EnsureNotStarted(existing);
            newFormat = new TournamentFormat(patch.MaxTeamsPerGroup ?? existing.Format.MaxTeamsPerGroup, patch.NumberOfGroups ?? existing.Format.NumberOfGroups, patch.Type ?? existing.Format.Type);
            EnsureDoubleEliminationCapacity(newFormat);
            await EnsureFormatFitsExistingGroupsAsync(existing, newFormat);
        }

        existing.Name = newName;
        existing.Format = newFormat;

        await tournamentRepository.UpdateAsync(existing);
        return existing;
    }

    // Borrado en bloque: 3 UPDATE (torneo, grupos, partidos) en una transacción.
    // Si el torneo no existe se lanza 404 y no se toca nada más.
    public async Task DeleteAsync(string id)
    {
        await transactionRunner.RunAsync(async () =>
        {
            if (!await tournamentRepository.DeleteAsync(id))
            {
                throw new NotFoundException($"Torneo '{id}' no encontrado.");
            }

            await groupRepository.DeleteByTournamentAsync(id);
            await matchRepository.DeleteByTournamentAsync(id);
            return true;
        });
    }

    private async Task<Tournament> GetWithoutDetailsAsync(string id)
        => await tournamentRepository.GetByIdAsync(id)
           ?? throw new NotFoundException($"Torneo '{id}' no encontrado.");

    // El formato no puede cambiar una vez iniciado el torneo
    private static void EnsureNotStarted(Tournament tournament)
    {
        if (tournament.Status != TournamentStatus.Created)
        {
            throw new BusinessRuleException("El torneo ya inició; no se puede cambiar el formato.");
        }
    }

    private static void EnsureNameAndFormat(Tournament tournament)
    {
        if (string.IsNullOrWhiteSpace(tournament.Name))
            throw new DomainValidationException("El nombre del torneo no puede estar vacío.");

        if (tournament.Format is null)
            throw new DomainValidationException("El formato del torneo es requerido.");

        EnsureDoubleEliminationCapacity(tournament.Format);
    }

    // Doble eliminación es forzosamente de 32 equipos: los grupos deben sumar 32 lugares
    private static void EnsureDoubleEliminationCapacity(TournamentFormat format)
    {
        const int required = TournamentFormat.DoubleEliminationTeamCount;
        if (format.Type == TournamentType.DoubleElimination && format.Capacity != required)
        {
            throw new DomainValidationException(
                $"Un torneo de doble eliminación es de {required} equipos: numberOfGroups × maxTeamsPerGroup " +
                $"debe dar {required} (por ejemplo 4 grupos de 8) y da {format.Capacity}.");
        }
    }

    // Carga los grupos, valida el formato contra ellos y los deja en la respuesta.
    private async Task EnsureFormatFitsExistingGroupsAsync(Tournament existing, TournamentFormat format)
    {
        var groups = await groupRepository.GetByTournamentAsync(existing.Id);
        EnsureFormatFitsExistingGroups(groups, format);
        existing.Groups.AddRange(groups);
    }

    private static void EnsureFormatFitsExistingGroups(IReadOnlyList<Group> groups, TournamentFormat format)
    {
        if (groups.Count > format.NumberOfGroups)
        {
            throw new BusinessRuleException($"El torneo ya tiene {groups.Count} grupos; no se puede reducir a {format.NumberOfGroups}.");
        }

        var biggest = groups.Count == 0 ? 0 : groups.Max(g => g.TeamIds.Count);
        if (biggest > format.MaxTeamsPerGroup)
        {
             throw new BusinessRuleException($"Hay un grupo con {biggest} equipos; no se puede reducir el máximo a {format.MaxTeamsPerGroup}.");
        }
    }
}