using Microsoft.EntityFrameworkCore;

namespace TournamentServices.Repositories;

// Los repositorios comparten el mismo TournamentDbContext (Scoped), así que cada
// SaveChanges que hagan dentro de work entra en esta transacción.
public class TransactionRunner(TournamentDbContext context) : ITransactionRunner
{
    public async Task<T> RunAsync<T>(Func<Task<T>> work)
    {
        // InMemory (pruebas) no soporta transacciones: se ejecuta tal cual.
        // Si ya hay una transacción abierta, work se une a ella.
        if (!context.Database.IsRelational() || context.Database.CurrentTransaction is not null)
        {
            return await work();
        }

        await using var transaction = await context.Database.BeginTransactionAsync();
        try
        {
            var result = await work();
            await transaction.CommitAsync();
            return result;
        }
        catch
        {
            await RollbackQuietlyAsync(transaction);
            throw;
        }
    }

    // Si el rollback también falla (por ejemplo, se cayó la conexión) se conserva la
    // excepción original; al cerrarse la conexión Postgres descarta la transacción.
    private static async Task RollbackQuietlyAsync(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync();
        }
        catch
        {
            // Se ignora a propósito: ver arriba.
        }
    }
}
