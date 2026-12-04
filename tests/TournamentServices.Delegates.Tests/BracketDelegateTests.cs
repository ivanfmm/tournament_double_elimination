using Moq;
using TournamentServices.Delegates;
using TournamentServices.Domain;
using TournamentServices.Domain.Brackets;
using TournamentServices.Domain.Enums;
using TournamentServices.Domain.Exceptions;
using TournamentServices.Repositories;
using TournamentServices.TestBuilders;

// Moq tambien define una clase Match; este alias fija la de Domain.
using Match = TournamentServices.Domain.Match;

namespace TournamentServices.Delegates.Tests;

public class BracketDelegateTests
{
    private readonly Mock<ITournamentRepository> _tournamentRepoMock = new();
    private readonly Mock<IGroupRepository> _groupRepoMock = new();
    private readonly Mock<IMatchRepository> _matchRepoMock = new();
    private readonly Mock<ITeamRepository> _teamRepoMock = new();
    private readonly Mock<ITeamSeeder> _seederMock = new();
    private readonly IBracketDelegate _delegate;

    // "Base de datos" de partidos para los tests: AddRangeAsync agrega aqui y
    // GetByTournamentAsync regresa una copia, como lo haria el repositorio.
    private readonly List<Match> _savedMatches = new();

    // Los torneos de doble eliminación son siempre de 32 equipos: team-01 .. team-32
    private static readonly string[] Teams32 =
        Enumerable.Range(1, TournamentFormat.DoubleEliminationTeamCount).Select(i => $"team-{i:00}").ToArray();

    public BracketDelegateTests()
    {
        // Seeder que no baraja, para que los tests sean predecibles
        _seederMock
            .Setup(s => s.Seed(It.IsAny<IReadOnlyList<string>>()))
            .Returns((IReadOnlyList<string> teamIds) => teamIds);

        _matchRepoMock
            .Setup(r => r.AddRangeAsync(It.IsAny<IEnumerable<Match>>()))
            .Callback((IEnumerable<Match> ms) => _savedMatches.AddRange(ms))
            .Returns(Task.CompletedTask);

        _matchRepoMock
            .Setup(r => r.GetByTournamentAsync(It.IsAny<string>()))
            .ReturnsAsync((string tournamentId) =>
                (IReadOnlyList<Match>)_savedMatches.Where(m => m.TournamentId == tournamentId).ToList());

        _delegate = new BracketDelegate(
            _tournamentRepoMock.Object,
            _groupRepoMock.Object,
            _matchRepoMock.Object,
            _teamRepoMock.Object,
            _seederMock.Object,
            new PassThroughTransactionRunner());
    }

    // Runner falso: solo ejecuta work (las transacciones reales se prueban contra Postgres).
    private sealed class PassThroughTransactionRunner : ITransactionRunner
    {
        public Task<T> RunAsync<T>(Func<Task<T>> work) => work();
    }

    private Tournament GivenTournament(string id = "t-1", TournamentType type = TournamentType.DoubleElimination, params string[] teamIds)
    {
        var tournament = new TournamentBuilder()
            .WithId(id)
            .WithFormat(new TournamentFormat(maxTeamsPerGroup: 16, numberOfGroups: 2, type: type))
            .Build();
        _tournamentRepoMock.Setup(r => r.GetByIdAsync(id)).ReturnsAsync(tournament);

        var group = new GroupBuilder().WithId("g-1").WithTournamentId(id);
        foreach (var teamId in teamIds)
        {
            group.WithTeam(teamId);
        }
        _groupRepoMock
            .Setup(r => r.GetByTournamentAsync(id))
            .ReturnsAsync(new List<Group> { group.Build() });

        return tournament;
    }

    private Tournament Given32TeamTournament(TournamentType type = TournamentType.DoubleElimination)
        => GivenTournament(type: type, teamIds: Teams32);

    private Match PendingMatch(string bracketKey)
        => _savedMatches.Single(m => m.BracketKey == bracketKey && !m.IsCompleted);

    // Juega con victoria del local todo lo que no sea gran final, hasta que aparezca la gran final.
    // Con el sorteo sin barajar, el campeón del winners es team-01.
    private async Task<Match> PlayUntilGrandFinalAsync()
    {
        while (true)
        {
            var grandFinal = _savedMatches.FirstOrDefault(m => m.BracketKey == "grand-final");
            if (grandFinal is not null)
            {
                return grandFinal;
            }

            var next = _savedMatches.First(m => !m.IsCompleted);
            await _delegate.ReportScoreAsync("t-1", next.Id, 1, 0);
        }
    }

    // ---------- StartAsync ----------

    [Fact]
    public async Task StartAsync_With32Teams_CreatesRound1MatchesAndStartsTournament()
    {
        var tournament = Given32TeamTournament();

        var result = await _delegate.StartAsync("t-1");

        Assert.Equal(TournamentStatus.InProgress, result.Status);
        Assert.Equal(Teams32, result.SeededTeamIds);
        Assert.Equal(16, _savedMatches.Count);
        Assert.All(_savedMatches, m => Assert.StartsWith("wb-r1-", m.BracketKey));
        Assert.All(_savedMatches, m => Assert.False(Guid.Parse(m.Id) == Guid.Empty));
        _tournamentRepoMock.Verify(r => r.UpdateAsync(tournament), Times.Once);
    }

    [Fact]
    public async Task StartAsync_SavesNewMatchesWithOneAddRangeCall()
    {
        Given32TeamTournament();

        await _delegate.StartAsync("t-1");

        _matchRepoMock.Verify(
            r => r.AddRangeAsync(It.Is<IEnumerable<Match>>(ms => ms.Count() == 16)),
            Times.Once);
        _matchRepoMock.Verify(r => r.AddRangeAsync(It.IsAny<IEnumerable<Match>>()), Times.Once);
        _matchRepoMock.Verify(r => r.AddAsync(It.IsAny<Match>()), Times.Never);
    }

    [Fact]
    public async Task StartAsync_RunsInsideTheTransactionRunner()
    {
        Given32TeamTournament();
        var runner = new Mock<ITransactionRunner>();
        runner
            .Setup(r => r.RunAsync(It.IsAny<Func<Task<Tournament>>>()))
            .Returns((Func<Task<Tournament>> work) => work());
        var sut = new BracketDelegate(
            _tournamentRepoMock.Object, _groupRepoMock.Object, _matchRepoMock.Object,
            _teamRepoMock.Object, _seederMock.Object, runner.Object);

        await sut.StartAsync("t-1");

        runner.Verify(r => r.RunAsync(It.IsAny<Func<Task<Tournament>>>()), Times.Once);
    }

    [Fact]
    public async Task StartAsync_TomaElCandadoDelTorneoAntesDeLeerlo()
    {
        var tournament = Given32TeamTournament();
        var orden = new List<string>();
        _tournamentRepoMock.Setup(r => r.LockAsync("t-1")).Callback(() => orden.Add("lock")).Returns(Task.CompletedTask);
        _tournamentRepoMock.Setup(r => r.GetByIdAsync("t-1")).Callback(() => orden.Add("get")).ReturnsAsync(tournament);

        await _delegate.StartAsync("t-1");

        Assert.Equal("lock", orden.First());
        _tournamentRepoMock.Verify(r => r.LockAsync("t-1"), Times.Once);
    }

    [Fact]
    public async Task StartAsync_NotDoubleElimination_ThrowsBusinessRuleException()
    {
        Given32TeamTournament(type: TournamentType.RoundRobin);

        await Assert.ThrowsAsync<BusinessRuleException>(() => _delegate.StartAsync("t-1"));
        _matchRepoMock.Verify(r => r.AddRangeAsync(It.IsAny<IEnumerable<Match>>()), Times.Never);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(31)]
    [InlineData(33)]
    public async Task StartAsync_WithoutExactly32Teams_ThrowsBusinessRuleException(int teamCount)
    {
        GivenTournament(teamIds: Enumerable.Range(1, teamCount).Select(i => $"team-{i:00}").ToArray());

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => _delegate.StartAsync("t-1"));
        Assert.Contains("32", error.Message);
        _tournamentRepoMock.Verify(r => r.UpdateAsync(It.IsAny<Tournament>()), Times.Never);
        _matchRepoMock.Verify(r => r.AddRangeAsync(It.IsAny<IEnumerable<Match>>()), Times.Never);
    }

    [Fact]
    public async Task StartAsync_Twice_ThrowsBusinessRuleException()
    {
        Given32TeamTournament();
        await _delegate.StartAsync("t-1");

        await Assert.ThrowsAsync<BusinessRuleException>(() => _delegate.StartAsync("t-1"));
        Assert.Equal(16, _savedMatches.Count);
    }

    [Fact]
    public async Task StartAsync_TournamentDoesNotExist_ThrowsNotFoundException()
    {
        _tournamentRepoMock.Setup(r => r.GetByIdAsync("no-existe")).ReturnsAsync((Tournament?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _delegate.StartAsync("no-existe"));
    }

    // ---------- ReportScoreAsync ----------

    [Fact]
    public async Task ReportScoreAsync_Tie_ThrowsBusinessRuleException()
    {
        Given32TeamTournament();
        await _delegate.StartAsync("t-1");
        var match = PendingMatch("wb-r1-m0");

        await Assert.ThrowsAsync<BusinessRuleException>(() => _delegate.ReportScoreAsync("t-1", match.Id, 2, 2));
        Assert.False(match.IsCompleted);
    }

    [Fact]
    public async Task ReportScoreAsync_MatchAlreadyCompleted_ThrowsBusinessRuleException()
    {
        Given32TeamTournament();
        await _delegate.StartAsync("t-1");
        var match = PendingMatch("wb-r1-m0");
        await _delegate.ReportScoreAsync("t-1", match.Id, 1, 0);

        await Assert.ThrowsAsync<BusinessRuleException>(() => _delegate.ReportScoreAsync("t-1", match.Id, 0, 1));
        Assert.Equal(Winner.Home, match.Winner);
    }

    [Fact]
    public async Task ReportScoreAsync_TournamentNotStarted_ThrowsBusinessRuleException()
    {
        Given32TeamTournament();

        await Assert.ThrowsAsync<BusinessRuleException>(() => _delegate.ReportScoreAsync("t-1", "m-1", 1, 0));
    }

    [Fact]
    public async Task ReportScoreAsync_MatchNotFound_ThrowsNotFoundException()
    {
        Given32TeamTournament();
        await _delegate.StartAsync("t-1");

        await Assert.ThrowsAsync<NotFoundException>(() => _delegate.ReportScoreAsync("t-1", "no-existe", 1, 0));
    }

    [Fact]
    public async Task ReportScoreAsync_SetsResultOrderAndCreatesNextMatches()
    {
        // wb-r1-m0: team-01 vs team-02, wb-r1-m1: team-03 vs team-04
        Given32TeamTournament();
        await _delegate.StartAsync("t-1");
        var first = PendingMatch("wb-r1-m0");
        var second = PendingMatch("wb-r1-m1");

        await _delegate.ReportScoreAsync("t-1", first.Id, 3, 1);  // gana team-01, baja team-02
        await _delegate.ReportScoreAsync("t-1", second.Id, 0, 2); // gana team-04, baja team-03

        Assert.Equal(1, first.ResultOrder);
        Assert.Equal(2, second.ResultOrder);

        var winners = PendingMatch("wb-r2-m0");
        Assert.Equal(("team-01", "team-04"), (winners.HomeTeamId, winners.VisitorTeamId));

        // El partido de losers se crea sin esperar a que termine toda la ronda 1
        var losers = PendingMatch("lb-r1-m0");
        Assert.Equal(("team-02", "team-03"), (losers.HomeTeamId, losers.VisitorTeamId));
        _matchRepoMock.Verify(r => r.UpdateAsync(first), Times.Once);
    }

    [Fact]
    public async Task ReportScoreAsync_GrandFinalWonByUnbeatenTeam_FinishesTournament()
    {
        var tournament = Given32TeamTournament();
        await _delegate.StartAsync("t-1");

        var grandFinal = await PlayUntilGrandFinalAsync();
        Assert.Equal("team-01", grandFinal.HomeTeamId); // invicto del winners
        await _delegate.ReportScoreAsync("t-1", grandFinal.Id, 1, 0);

        Assert.Equal(TournamentStatus.Finished, tournament.Status);
        Assert.Equal("team-01", tournament.ChampionTeamId);
        Assert.Equal(62, _savedMatches.Count); // 2n - 2
    }

    [Fact]
    public async Task ReportScoreAsync_LosersChampionWinsGrandFinal_CreatesReset()
    {
        var tournament = Given32TeamTournament();
        await _delegate.StartAsync("t-1");

        var grandFinal = await PlayUntilGrandFinalAsync();
        var losersChampion = grandFinal.VisitorTeamId;
        await _delegate.ReportScoreAsync("t-1", grandFinal.Id, 0, 1); // gana el de losers: desempate

        Assert.Equal(TournamentStatus.InProgress, tournament.Status);
        var reset = PendingMatch("grand-final-reset");
        Assert.Equal(losersChampion, reset.HomeTeamId);

        await _delegate.ReportScoreAsync("t-1", reset.Id, 2, 0); // vuelve a ganar el de losers

        Assert.Equal(TournamentStatus.Finished, tournament.Status);
        Assert.Equal(losersChampion, tournament.ChampionTeamId);
        Assert.Equal(63, _savedMatches.Count); // 2n - 1
    }

    [Fact]
    public async Task FullTournament_EndsWithChampionAndEveryoneElseEliminated()
    {
        var tournament = Given32TeamTournament();
        await _delegate.StartAsync("t-1");

        // Siempre gana el visitante, para cubrir una ruta distinta a la de Domain
        while (tournament.Status == TournamentStatus.InProgress)
        {
            var next = _savedMatches.First(m => !m.IsCompleted);
            await _delegate.ReportScoreAsync("t-1", next.Id, 0, 1);
        }

        var losses = Teams32.ToDictionary(t => t, _ => 0);
        foreach (var m in _savedMatches)
        {
            losses[m.Winner == Winner.Home ? m.VisitorTeamId : m.HomeTeamId]++;
        }

        Assert.NotNull(tournament.ChampionTeamId);
        Assert.True(losses[tournament.ChampionTeamId!] <= 1);
        Assert.All(losses.Where(l => l.Key != tournament.ChampionTeamId), l => Assert.Equal(2, l.Value));
        Assert.Equal(
            Enumerable.Range(1, _savedMatches.Count).Cast<int?>(),
            _savedMatches.Select(m => m.ResultOrder).OrderBy(o => o));
    }

    // ---------- GetChampionAsync ----------

    [Fact]
    public async Task GetChampionAsync_NotFinished_ThrowsBusinessRuleException()
    {
        Given32TeamTournament();

        await Assert.ThrowsAsync<BusinessRuleException>(() => _delegate.GetChampionAsync("t-1"));
    }

    [Fact]
    public async Task GetChampionAsync_Finished_ReturnsChampionTeam()
    {
        Given32TeamTournament();
        _teamRepoMock.Setup(r => r.GetByIdAsync("team-01")).ReturnsAsync(new TeamBuilder().WithId("team-01").WithName("Pumas").Build());
        await _delegate.StartAsync("t-1");
        var grandFinal = await PlayUntilGrandFinalAsync();
        await _delegate.ReportScoreAsync("t-1", grandFinal.Id, 1, 0);

        var champion = await _delegate.GetChampionAsync("t-1");

        Assert.Equal("Pumas", champion.Name);
    }
}
