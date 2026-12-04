using TournamentServices.Domain.Enums;
using TournamentServices.Domain.Exceptions;

namespace TournamentServices.Domain;

public record TournamentFormat
{
    // Los torneos de doble eliminación son SIEMPRE de 32 equipos.
    public const int DoubleEliminationTeamCount = 32;

    public int MaxTeamsPerGroup { get; }
    public int NumberOfGroups { get; }
    public TournamentType Type { get; }

    public TournamentFormat(int maxTeamsPerGroup, int numberOfGroups, TournamentType type)
    {
        if (maxTeamsPerGroup <= 0)
        {
            throw new DomainValidationException("maxTeamsPerGroup debe ser mayor a cero.");
        }

        if (numberOfGroups <= 0)
        {
            throw new DomainValidationException("numberOfGroups debe ser mayor a cero.");
        }

        MaxTeamsPerGroup = maxTeamsPerGroup;
        NumberOfGroups = numberOfGroups;
        Type = type;
    }

    // Cuántos equipos caben en total en los grupos
    public int Capacity => MaxTeamsPerGroup * NumberOfGroups;
}