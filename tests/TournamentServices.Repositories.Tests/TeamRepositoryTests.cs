using Microsoft.EntityFrameworkCore;
using TournamentServices.Domain;
using TournamentServices.TestBuilders;

namespace TournamentServices.Repositories.Tests;

public class TeamRepositoryTests
{
    private static TournamentDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<TournamentDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TournamentDbContext(options);
    }

    [Fact]
    public async Task AddAsync_GuardaEquipoCorrectamente()
    {
        var context = CreateContext();
        var repository = new TeamRepository(context);
        var team = new TeamBuilder().WithId("team-1").WithName("Real Madrid").Build();

        await repository.AddAsync(team);

        var saved = await context.Teams.FirstOrDefaultAsync(t => t.Id == "team-1");
        Assert.NotNull(saved);
        Assert.Equal("Real Madrid", saved.Name);
    }

    [Fact]
    public async Task GetByIdAsync_RegresaEquipoCuandoExiste()
    {
        var context = CreateContext();
        var repository = new TeamRepository(context);
        var team = new TeamBuilder().WithId("team-1").WithName("Barcelona").Build();
        context.Teams.Add(team);
        await context.SaveChangesAsync();

        var result = await repository.GetByIdAsync("team-1");

        Assert.NotNull(result);
        Assert.Equal("Barcelona", result.Name);
    }

    [Fact]
    public async Task GetByIdAsync_RegresaNullCuandoNoExiste()
    {
        var context = CreateContext();
        var repository = new TeamRepository(context);

        var result = await repository.GetByIdAsync("no-existe");

        Assert.Null(result);
    }

    [Fact]
    public async Task GetPageAsync_RegresaListaVaciaSiNoHayEquipos()
    {
        var context = CreateContext();
        var repository = new TeamRepository(context);

        var result = await repository.GetPageAsync(0, 50);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetPageAsync_RegresaTodosLosEquiposSiCabenEnLaPagina()
    {
        var context = CreateContext();
        var repository = new TeamRepository(context);
        context.Teams.Add(new TeamBuilder().WithId("team-1").WithName("Equipo A").Build());
        context.Teams.Add(new TeamBuilder().WithId("team-2").WithName("Equipo B").Build());
        await context.SaveChangesAsync();

        var result = await repository.GetPageAsync(0, 50);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public async Task GetPageAsync_OrdenaPorNombreYAplicaSkipTake()
    {
        var context = CreateContext();
        var repository = new TeamRepository(context);
        context.Teams.Add(new TeamBuilder().WithId("team-1").WithName("Delta").Build());
        context.Teams.Add(new TeamBuilder().WithId("team-2").WithName("Alfa").Build());
        context.Teams.Add(new TeamBuilder().WithId("team-3").WithName("Charlie").Build());
        context.Teams.Add(new TeamBuilder().WithId("team-4").WithName("Bravo").Build());
        await context.SaveChangesAsync();

        var result = await repository.GetPageAsync(1, 2);

        Assert.Equal(new[] { "Bravo", "Charlie" }, result.Select(t => t.Name));
    }

    [Fact]
    public async Task GetPageAsync_NoIncluyeEquiposBorrados()
    {
        var context = CreateContext();
        var repository = new TeamRepository(context);
        context.Teams.Add(new TeamBuilder().WithId("team-1").WithName("Vivo").Build());
        context.Teams.Add(new TeamBuilder().WithId("team-2").WithName("Borrado").Build());
        await context.SaveChangesAsync();
        context.Entry(await context.Teams.SingleAsync(t => t.Id == "team-2"))
            .Property("deleted_at").CurrentValue = DateTime.UtcNow;
        await context.SaveChangesAsync();

        var result = await repository.GetPageAsync(0, 50);

        Assert.Equal("Vivo", Assert.Single(result).Name);
    }

    [Fact]
    public async Task UpdateAsync_ActualizaNombreDelEquipo()
    {
        var context = CreateContext();
        var repository = new TeamRepository(context);
        var team = new TeamBuilder().WithId("team-1").WithName("Nombre Viejo").Build();
        context.Teams.Add(team);
        await context.SaveChangesAsync();

        team.Name = "Nombre Nuevo";
        await repository.UpdateAsync(team);

        var updated = await context.Teams.FirstOrDefaultAsync(t => t.Id == "team-1");
        Assert.Equal("Nombre Nuevo", updated!.Name);
    }

    [Fact]
    public async Task ExistsByNameAsync_RegresaTrueSiElNombreYaExiste()
    {
        var context = CreateContext();
        var repository = new TeamRepository(context);
        context.Teams.Add(new TeamBuilder().WithId("team-1").WithName("Chivas").Build());
        await context.SaveChangesAsync();

        var result = await repository.ExistsByNameAsync("Chivas");

        Assert.True(result);
    }

    [Fact]
    public async Task ExistsByNameAsync_RegresaFalseSiElNombreNoExiste()
    {
        var context = CreateContext();
        var repository = new TeamRepository(context);

        var result = await repository.ExistsByNameAsync("No Existe FC");

        Assert.False(result);
    }
}
