using Moq;
using TournamentServices.Domain;
using TournamentServices.Domain.Exceptions;
using TournamentServices.Repositories;
using TournamentServices.TestBuilders;

namespace TournamentServices.Delegates.Tests;

public class TeamDelegateTests
{
    private readonly Mock<ITeamRepository> _repoMock;
    private readonly ITeamDelegate _delegate;

    public TeamDelegateTests()
    {
        _repoMock = new Mock<ITeamRepository>();
        _delegate = new TeamDelegate(_repoMock.Object);
    }

    [Fact]
    public async Task GetByIdAsync_RegresaEquipoCuandoExiste()
    {
        var team = new TeamBuilder().WithId("team-1").WithName("Pumas").Build();
        _repoMock.Setup(r => r.GetByIdAsync("team-1")).ReturnsAsync(team);

        var result = await _delegate.GetByIdAsync("team-1");

        Assert.NotNull(result);
        Assert.Equal("Pumas", result.Name);
    }

    [Fact]
    public async Task GetByIdAsync_RegresaNullCuandoNoExiste()
    {
        _repoMock.Setup(r => r.GetByIdAsync("no-existe")).ReturnsAsync((Team?)null);

        var result = await _delegate.GetByIdAsync("no-existe");

        Assert.Null(result);
    }

    [Fact]
    public async Task GetPageAsync_RegresaListaVacia()
    {
        _repoMock.Setup(r => r.GetPageAsync(0, 50)).ReturnsAsync(new List<Team>());

        var result = await _delegate.GetPageAsync(1, 50);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetPageAsync_RegresaMultiplesEquipos()
    {
        var teams = new List<Team>
        {
            new TeamBuilder().WithId("team-1").WithName("Equipo A").Build(),
            new TeamBuilder().WithId("team-2").WithName("Equipo B").Build()
        };
        _repoMock.Setup(r => r.GetPageAsync(0, 50)).ReturnsAsync(teams);

        var result = await _delegate.GetPageAsync(1, 50);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public async Task GetPageAsync_CalculaSkipConPageYPageSize()
    {
        _repoMock.Setup(r => r.GetPageAsync(It.IsAny<int>(), It.IsAny<int>())).ReturnsAsync(new List<Team>());

        await _delegate.GetPageAsync(3, 20);

        _repoMock.Verify(r => r.GetPageAsync(40, 20), Times.Once);
    }

    [Theory]
    [InlineData(0, 50)]
    [InlineData(-1, 50)]
    [InlineData(1, 0)]
    [InlineData(1, 201)]
    public async Task GetPageAsync_FueraDeRango_LanzaDomainValidationException(int page, int pageSize)
    {
        await Assert.ThrowsAsync<DomainValidationException>(() => _delegate.GetPageAsync(page, pageSize));
        _repoMock.Verify(r => r.GetPageAsync(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task GetPageAsync_PaginaMasAllaDeIntMax_RegresaVaciaSinIrALaBase()
    {
        var result = await _delegate.GetPageAsync(int.MaxValue, 200);

        Assert.Empty(result);
        _repoMock.Verify(r => r.GetPageAsync(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_GuardaEquipoCuandoNombreEsUnico()
    {
        var team = new TeamBuilder().WithId("team-1").WithName("Nuevo Equipo").Build();
        _repoMock.Setup(r => r.ExistsByNameAsync("Nuevo Equipo", null)).ReturnsAsync(false);
        _repoMock.Setup(r => r.AddAsync(It.IsAny<Team>())).ReturnsAsync((Team t) => t);

        var result = await _delegate.CreateAsync(team);

        Assert.Equal("Nuevo Equipo", result.Name);
        _repoMock.Verify(r => r.AddAsync(team), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_LanzaExcepcionSiNombreYaExiste()
    {
        var team = new TeamBuilder().WithId("team-1").WithName("Repetido").Build();
        _repoMock.Setup(r => r.ExistsByNameAsync("Repetido", null)).ReturnsAsync(true);

        await Assert.ThrowsAsync<DuplicateNameException>(() => _delegate.CreateAsync(team));
        _repoMock.Verify(r => r.AddAsync(It.IsAny<Team>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_ActualizaCuandoExisteYNombreEsValido()
    {
        var updated = new TeamBuilder().WithId("team-1").WithName("Nombre Nuevo").Build();
        _repoMock.Setup(r => r.ExistsByNameAsync("Nombre Nuevo", "team-1")).ReturnsAsync(false);
        _repoMock.Setup(r => r.UpdateNameAsync("team-1", "Nombre Nuevo")).ReturnsAsync(true);

        var result = await _delegate.UpdateAsync("team-1", updated);

        Assert.Equal("team-1", result.Id);
        Assert.Equal("Nombre Nuevo", result.Name);
        // Sin leer el equipo antes: solo UPDATE del nombre
        _repoMock.Verify(r => r.UpdateNameAsync("team-1", "Nombre Nuevo"), Times.Once);
        _repoMock.Verify(r => r.GetByIdAsync(It.IsAny<string>()), Times.Never);
        _repoMock.Verify(r => r.UpdateAsync(It.IsAny<Team>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_LanzaNotFoundSiNoExiste()
    {
        var team = new TeamBuilder().WithId("no-existe").WithName("Cualquiera").Build();
        _repoMock.Setup(r => r.UpdateNameAsync("no-existe", "Cualquiera")).ReturnsAsync(false);

        await Assert.ThrowsAsync<NotFoundException>(() => _delegate.UpdateAsync("no-existe", team));
    }

    [Fact]
    public async Task UpdateAsync_LanzaDuplicateNameSiNuevoNombreYaExisteEnOtroEquipo()
    {
        var updated = new TeamBuilder().WithId("team-1").WithName("Nombre De Otro Equipo").Build();
        _repoMock.Setup(r => r.ExistsByNameAsync("Nombre De Otro Equipo", "team-1")).ReturnsAsync(true);

        await Assert.ThrowsAsync<DuplicateNameException>(() => _delegate.UpdateAsync("team-1", updated));
        _repoMock.Verify(r => r.UpdateNameAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_ConSuMismoNombre_NoEsDuplicado()
    {
        var same = new TeamBuilder().WithId("team-1").WithName("Pumas").Build();
        // El repo excluye al propio equipo (excludeId), así que no cuenta como duplicado
        _repoMock.Setup(r => r.ExistsByNameAsync("Pumas", "team-1")).ReturnsAsync(false);
        _repoMock.Setup(r => r.UpdateNameAsync("team-1", "Pumas")).ReturnsAsync(true);

        var result = await _delegate.UpdateAsync("team-1", same);

        Assert.Equal("Pumas", result.Name);
        _repoMock.Verify(r => r.ExistsByNameAsync("Pumas", "team-1"), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_EliminaCuandoExiste()
    {
        var team = new TeamBuilder().WithId("team-1").WithName("A Borrar").Build();
        _repoMock.Setup(r => r.GetByIdAsync("team-1")).ReturnsAsync(team);
        _repoMock.Setup(r => r.DeleteAsync("team-1")).ReturnsAsync(true);

        await _delegate.DeleteAsync("team-1");

        _repoMock.Verify(r => r.DeleteAsync("team-1"), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_LanzaNotFoundSiNoExiste()
    {
        _repoMock.Setup(r => r.GetByIdAsync("no-existe")).ReturnsAsync((Team?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _delegate.DeleteAsync("no-existe"));
    }
}
