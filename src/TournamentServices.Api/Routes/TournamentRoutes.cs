using TournamentServices.Api.Filters;
using TournamentServices.Delegates;
using TournamentServices.Domain;

namespace TournamentServices.Api.Routes;

public static class TournamentRoutes
{
    public static IEndpointRouteBuilder MapTournamentRoutes(this IEndpointRouteBuilder app)
    {
        var tournaments = app.MapGroup("/tournaments").AddEndpointFilter<ValidateIdFilter>();

        // GET /tournaments?page=1&pageSize=50. Sigue regresando un arreglo JSON.
        tournaments.MapGet("/", async (int? page, int? pageSize, ITournamentDelegate d) =>
            Results.Ok(await d.GetPageAsync(page ?? Paging.DefaultPage, pageSize ?? Paging.DefaultPageSize)));

        tournaments.MapGet("/{id}", async (string id, ITournamentDelegate d) =>
            Results.Ok(await d.GetByIdAsync(id)));

        tournaments.MapPost("/", async (Tournament tournament, ITournamentDelegate d) =>
        {
            var created = await d.CreateAsync(tournament);
            return Results.Created($"/tournaments/{created.Id}", created);
        });

        tournaments.MapPut("/{id}", async (string id, Tournament tournament, ITournamentDelegate d) =>
        {
            tournament.Id = id;
            return Results.Ok(await d.UpdateAsync(tournament));
        });

        tournaments.MapPatch("/{id}", async (string id, TournamentPatch patch, ITournamentDelegate d) =>
            Results.Ok(await d.PatchAsync(id, patch)));

        tournaments.MapDelete("/{id}", async (string id, ITournamentDelegate d) =>
        {
            await d.DeleteAsync(id);
            return Results.NoContent();
        });

        return app;
    }
}