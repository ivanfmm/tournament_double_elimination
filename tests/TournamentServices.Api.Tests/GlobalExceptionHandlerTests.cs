using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using TournamentServices.Api.Handlers;

namespace TournamentServices.Api.Tests;

// Se prueba el handler directo (sin levantar la API): qué código regresa por tipo de error.
public class GlobalExceptionHandlerTests
{
    private static async Task<int> HandleAsync(Exception exception)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().BuildServiceProvider()
        };
        context.Response.Body = new MemoryStream();

        var handler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);
        await handler.TryHandleAsync(context, exception, CancellationToken.None);

        return context.Response.StatusCode;
    }

    [Fact]
    public async Task NpgsqlException_Regresa503()
    {
        // Así llega "The connection pool has been exhausted"
        var status = await HandleAsync(new InvalidOperationException("envoltura", new NpgsqlException("pool agotado")));

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, status);
    }

    [Fact]
    public async Task TimeoutException_Regresa503()
    {
        var status = await HandleAsync(new NpgsqlException("timeout", new TimeoutException()));

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, status);
    }

    [Fact]
    public async Task DbUpdateException_Regresa409AunqueTraigaNpgsqlException()
    {
        // El caso 409 se evalúa antes que el 503
        var status = await HandleAsync(new DbUpdateException("choque", new NpgsqlException("x")));

        Assert.Equal(StatusCodes.Status409Conflict, status);
    }

    [Fact]
    public async Task PostgresException_NoSeTomaComoSaturacion()
    {
        // Error del servidor (ej. sintaxis): sigue siendo 500
        var status = await HandleAsync(new PostgresException("error", "ERROR", "ERROR", "42601"));

        Assert.Equal(StatusCodes.Status500InternalServerError, status);
    }
}
