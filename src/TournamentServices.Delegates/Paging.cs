using TournamentServices.Domain.Exceptions;

namespace TournamentServices.Delegates;

// Reglas de paginación de GET /teams y GET /tournaments.
// Fuera de rango -> DomainValidationException (400 en GlobalExceptionHandler).
public static class Paging
{
    public const int DefaultPage = 1;
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 200;

    public static void Validate(int page, int pageSize)
    {
        if (page < 1)
        {
            throw new DomainValidationException("page debe ser mayor o igual a 1.");
        }
        if (pageSize < 1 || pageSize > MaxPageSize)
        {
            throw new DomainValidationException($"pageSize debe estar entre 1 y {MaxPageSize}.");
        }
    }

    // Filas a saltar. Null si la página queda más allá de lo que cabe en un int
    // (no puede haber tantas filas, así que la página va vacía sin ir a la base).
    public static int? Skip(int page, int pageSize)
    {
        var skip = (long)(page - 1) * pageSize;
        return skip > int.MaxValue ? null : (int)skip;
    }
}
