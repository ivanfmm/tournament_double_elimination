namespace TournamentServices.Repositories;

// Ejecuta varias operaciones de repositorio como una sola transacción:
// o se guarda todo o no se guarda nada.
public interface ITransactionRunner
{
    Task<T> RunAsync<T>(Func<Task<T>> work);
}
