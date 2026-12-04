using TournamentServices.Domain.Brackets;
using TournamentServices.Domain.Enums;
using TournamentServices.Domain.Exceptions;
using Xunit;

namespace TournamentServices.Domain.Tests.Brackets;

public class DoubleEliminationBracketTests
{
    private static readonly FakeTeamSeeder NoOpSeeder = new();

    [Fact]
    public void Constructor_With4Teams_CreatesTwoRound1Matches()
    {
        var teams = new List<string> { "t1", "t2", "t3", "t4" };
        var bracket = new DoubleEliminationBracket("tournament-1", teams, NoOpSeeder);

        Assert.Equal(2, bracket.PendingMatches.Count);
        Assert.False(bracket.IsCompleted);
    }

    [Fact]
    public void Constructor_WithFewerThanTwoTeams_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() =>
            new DoubleEliminationBracket("tournament-1", new List<string> { "t1" }, NoOpSeeder));
    }

    [Fact]
    public void Constructor_With3Teams_ResolvesByeInRound1()
    {
        // Bracket de 4 casillas, 1 bye: solo debe haber 1 match pendiente
        // en vez de 2 (el par con bye no genera partido).
        var teams = new List<string> { "t1", "t2", "t3" };
        var bracket = new DoubleEliminationBracket("tournament-1", teams, NoOpSeeder);

        Assert.Single(bracket.PendingMatches);
    }

    [Fact]
    public void ReportResult_UnknownMatchId_ThrowsDomainValidationException()
    {
        var bracket = new DoubleEliminationBracket(
            "tournament-1", new List<string> { "t1", "t2", "t3", "t4" }, NoOpSeeder);

        Assert.Throws<DomainValidationException>(() => bracket.ReportResult("no-existe", Winner.Home));
    }

    [Fact]
    public void ReportResult_SameMatchTwice_ThrowsDomainValidationException()
    {
        var bracket = new DoubleEliminationBracket(
            "tournament-1", new List<string> { "t1", "t2", "t3", "t4" }, NoOpSeeder);
        var matchId = bracket.PendingMatches[0].Id;

        bracket.ReportResult(matchId, Winner.Home);

        Assert.Throws<DomainValidationException>(() => bracket.ReportResult(matchId, Winner.Home));
    }

    [Fact]
    public void FullPlaythrough_4Teams_WinnersBracketChampionWinsGrandFinal_NoReset()
    {
        // t1 vs t2 -> t1 gana. t3 vs t4 -> t3 gana. WB Final: t1 vs t3 -> t1 gana.
        // Losers ronda 1: t2 vs t4 -> t2 gana. Losers final: t2 vs t3 (bajo
        // de la WB Final) -> t2 gana y pasa a la gran final contra t1.
        // t1 (invicto) gana la gran final: torneo termina SIN reset.
        var bracket = new DoubleEliminationBracket(
            "tournament-1", new List<string> { "t1", "t2", "t3", "t4" }, NoOpSeeder);

        PlayByHomeTeamId(bracket, "t1"); // wb-r1-m0: t1 vs t2 -> t1 gana
        PlayByHomeTeamId(bracket, "t3"); // wb-r1-m1: t3 vs t4 -> t3 gana

        // Se pueden jugar en paralelo: WB Final (t1 vs t3) y losers ronda 1 (t2 vs t4)
        Assert.Equal(2, bracket.PendingMatches.Count);
        PlayByHomeTeamId(bracket, "t1"); // t1 gana la WB Final, t3 baja al losers
        PlayByHomeTeamId(bracket, "t2"); // t2 elimina a t4

        var losersFinal = Assert.Single(bracket.PendingMatches);
        Assert.Contains("t3", new[] { losersFinal.HomeTeamId, losersFinal.VisitorTeamId });
        PlayByHomeTeamId(bracket, "t2"); // t2 elimina a t3, pasa a la gran final

        var grandFinal = Assert.Single(bracket.PendingMatches);
        Assert.Contains("t1", new[] { grandFinal.HomeTeamId, grandFinal.VisitorTeamId });
        Assert.Contains("t2", new[] { grandFinal.HomeTeamId, grandFinal.VisitorTeamId });

        PlayByHomeTeamId(bracket, "t1"); // el invicto gana

        Assert.True(bracket.IsCompleted);
        Assert.Equal("t1", bracket.ChampionTeamId);
        Assert.Empty(bracket.PendingMatches);
    }

    [Fact]
    public void FullPlaythrough_4Teams_LosersBracketWinsGrandFinal_TriggersReset()
    {
        var bracket = new DoubleEliminationBracket(
            "tournament-1", new List<string> { "t1", "t2", "t3", "t4" }, NoOpSeeder);

        PlayByHomeTeamId(bracket, "t1"); // t1 gana a t2
        PlayByHomeTeamId(bracket, "t3"); // t3 gana a t4
        PlayByHomeTeamId(bracket, "t1"); // WB Final: t1 gana a t3
        PlayByHomeTeamId(bracket, "t2"); // Losers ronda 1: t2 gana a t4
        PlayByHomeTeamId(bracket, "t2"); // Losers final: t2 gana a t3

        var grandFinal = bracket.PendingMatches[0];
        var loserSideChampion = grandFinal.HomeTeamId == "t1" ? grandFinal.VisitorTeamId : grandFinal.HomeTeamId;

        // El campeón del losers bracket (no el invicto) gana la gran final.
        PlayByHomeTeamId(bracket, loserSideChampion);

        Assert.False(bracket.IsCompleted); // no termina todavía, falta el reset
        var resetMatch = Assert.Single(bracket.PendingMatches);
        Assert.Equal("grand-final-reset", resetMatch.Id);

        PlayByHomeTeamId(bracket, loserSideChampion); // gana el reset también

        Assert.True(bracket.IsCompleted);
        Assert.Equal(loserSideChampion, bracket.ChampionTeamId);
    }

    [Fact]
    public void FullPlaythrough_2Teams_OnlyNeedsRematchGrandFinal()
    {
        var bracket = new DoubleEliminationBracket(
            "tournament-1", new List<string> { "t1", "t2" }, NoOpSeeder);

        PlayByHomeTeamId(bracket, "t1"); // única ronda de WB: t1 gana

        var grandFinal = Assert.Single(bracket.PendingMatches);
        Assert.Contains("t1", new[] { grandFinal.HomeTeamId, grandFinal.VisitorTeamId });
        Assert.Contains("t2", new[] { grandFinal.HomeTeamId, grandFinal.VisitorTeamId });

        PlayByHomeTeamId(bracket, "t1");

        Assert.True(bracket.IsCompleted);
        Assert.Equal("t1", bracket.ChampionTeamId);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    public void FullPlaythrough_AnyTeamCount_EveryNonChampionLosesExactlyTwice(int teamCount)
    {
        // Siempre gana el local: el campeon del winners gana la gran final (sin reset).
        var teams = Enumerable.Range(1, teamCount).Select(i => $"t{i}").ToList();
        var bracket = new DoubleEliminationBracket("tournament-1", teams, NoOpSeeder);
        var losses = teams.ToDictionary(t => t, _ => 0);
        var playedMatches = 0;

        while (!bracket.IsCompleted)
        {
            var match = bracket.PendingMatches[0];
            losses[match.VisitorTeamId]++;
            bracket.ReportResult(match.Id, Winner.Home);
            playedMatches++;
        }

        Assert.Equal(0, losses[bracket.ChampionTeamId!]);
        Assert.All(losses.Where(l => l.Key != bracket.ChampionTeamId), l => Assert.Equal(2, l.Value));
        Assert.Equal(2 * teamCount - 2, playedMatches);
    }

    [Fact]
    public void FullPlaythrough_8Teams_WinnersFinalLoserPlaysLosersFinal()
    {
        // Con 8 equipos quedan 2 sobrevivientes en el losers cuando baja el
        // perdedor de la final del winners. Primero deben jugar entre ellos y
        // el ganador enfrenta al que bajo; ese partido es la final del losers.
        var teams = Enumerable.Range(1, 8).Select(i => $"t{i}").ToList();
        var bracket = new DoubleEliminationBracket("tournament-1", teams, NoOpSeeder);
        string? winnersFinalLoser = null;
        var checkedLosersFinal = false;

        while (!bracket.IsCompleted)
        {
            var match = bracket.PendingMatches[0];
            var isWinnersFinalLoserLbMatch = winnersFinalLoser is not null
                && match.Id.StartsWith("lb")
                && match.VisitorTeamId == winnersFinalLoser;

            bracket.ReportResult(match.Id, Winner.Home);

            if (match.Id == "wb-r3-m0")
            {
                winnersFinalLoser = match.VisitorTeamId;
            }

            if (isWinnersFinalLoserLbMatch)
            {
                var next = Assert.Single(bracket.PendingMatches);
                Assert.Equal("grand-final", next.Id);
                checkedLosersFinal = true;
            }
        }

        Assert.True(checkedLosersFinal);
    }

    [Fact]
    public void Replay_WithSameResultsInSameOrder_RebuildsSameBracket()
    {
        // Juega parte del torneo, guarda los resultados en orden y reconstruye.
        var teams = Enumerable.Range(1, 6).Select(i => $"t{i}").ToList();
        var original = new DoubleEliminationBracket("tournament-1", teams, NoOpSeeder);
        var results = new List<(string, Winner)>();

        for (var i = 0; i < 5; i++)
        {
            var match = original.PendingMatches[^1];
            var winner = i % 2 == 0 ? Winner.Home : Winner.Visitor;
            original.ReportResult(match.Id, winner);
            results.Add((match.Id, winner));
        }

        var rebuilt = DoubleEliminationBracket.Replay("tournament-1", teams, results);

        Assert.Equal(
            original.PendingMatches.Select(m => (m.Id, m.HomeTeamId, m.VisitorTeamId)),
            rebuilt.PendingMatches.Select(m => (m.Id, m.HomeTeamId, m.VisitorTeamId)));
    }

    // ---------- Estructura fija del losers ----------

    [Fact]
    public void LosersRound1_PairingDoesNotDependOnReportOrder()
    {
        var teams = Enumerable.Range(1, 8).Select(i => $"t{i}").ToList();

        var inOrder = new DoubleEliminationBracket("tournament-1", teams, NoOpSeeder);
        foreach (var key in new[] { "wb-r1-m0", "wb-r1-m1", "wb-r1-m2", "wb-r1-m3" })
        {
            inOrder.ReportResult(key, Winner.Home);
        }

        var reversed = new DoubleEliminationBracket("tournament-1", teams, NoOpSeeder);
        foreach (var key in new[] { "wb-r1-m3", "wb-r1-m0", "wb-r1-m2", "wb-r1-m1" })
        {
            reversed.ReportResult(key, Winner.Home);
        }

        Assert.Equal(LosersMatches(inOrder), LosersMatches(reversed));
        // Perdedores de m0 (t2) y m1 (t4) juegan entre ellos; m2 (t6) y m3 (t8) entre ellos.
        Assert.Contains(("lb-r1-m0", "t2", "t4"), LosersMatches(inOrder));
        Assert.Contains(("lb-r1-m1", "t6", "t8"), LosersMatches(inOrder));
    }

    [Fact]
    public void LosersMatch_IsCreatedAsSoonAsBothSidesAreKnown()
    {
        // No espera a que termine toda la ronda 1 del winners.
        var teams = Enumerable.Range(1, 8).Select(i => $"t{i}").ToList();
        var bracket = new DoubleEliminationBracket("tournament-1", teams, NoOpSeeder);

        bracket.ReportResult("wb-r1-m0", Winner.Home);
        bracket.ReportResult("wb-r1-m1", Winner.Home);

        var pendingKeys = bracket.PendingMatches.Select(m => m.Id).ToList();
        Assert.Contains("lb-r1-m0", pendingKeys);
        Assert.Contains("wb-r1-m2", pendingKeys); // la ronda 1 sigue sin terminar
        Assert.Contains("wb-r1-m3", pendingKeys);
    }

    [Fact]
    public void WinnersRound2Losers_DropInReversedOrder()
    {
        // Con 8 equipos el perdedor de wb-r2-m0 baja a lb-r2-m1 (orden invertido)
        // para no cruzarse de inmediato con alguien de su misma mitad.
        var teams = Enumerable.Range(1, 8).Select(i => $"t{i}").ToList();
        var bracket = new DoubleEliminationBracket("tournament-1", teams, NoOpSeeder);
        foreach (var key in new[] { "wb-r1-m0", "wb-r1-m1", "wb-r1-m2", "wb-r1-m3", "lb-r1-m0", "lb-r1-m1" })
        {
            bracket.ReportResult(key, Winner.Home);
        }

        bracket.ReportResult("wb-r2-m0", Winner.Home); // t1 vs t3: baja t3

        var dropIn = Assert.Single(bracket.PendingMatches, m => m.Id.StartsWith("lb-r2"));
        Assert.Equal("lb-r2-m1", dropIn.Id);
        Assert.Equal("t6", dropIn.HomeTeamId);   // ganador de lb-r1-m1
        Assert.Equal("t3", dropIn.VisitorTeamId); // perdedor de wb-r2-m0
    }

    [Fact]
    public void Constructor_With3Teams_ByeInLosersAdvancesWithoutPlaying()
    {
        // 4 casillas, 1 bye: wb-r1-m0 no se juega, así que a lb-r1-m0 solo le llega
        // el perdedor de wb-r1-m1 y avanza directo al drop-in contra el que baje de la final.
        var bracket = new DoubleEliminationBracket("tournament-1", new List<string> { "t1", "t2", "t3" }, NoOpSeeder);

        bracket.ReportResult("wb-r1-m1", Winner.Home); // t2 gana, t3 baja
        bracket.ReportResult("wb-r2-m0", Winner.Home); // t1 gana, t2 baja

        var losersFinal = Assert.Single(bracket.PendingMatches, m => m.Id.StartsWith("lb"));
        Assert.Equal("lb-r2-m0", losersFinal.Id);
        Assert.Equal("t3", losersFinal.HomeTeamId);
        Assert.Equal("t2", losersFinal.VisitorTeamId);
    }

    [Fact]
    public void Replay_WithResultsInDifferentOrder_RebuildsSameBracket()
    {
        var teams = Enumerable.Range(1, 8).Select(i => $"t{i}").ToList();
        var results = new List<(string, Winner)>
        {
            ("wb-r1-m0", Winner.Home), ("wb-r1-m1", Winner.Visitor),
            ("wb-r1-m2", Winner.Home), ("wb-r1-m3", Winner.Visitor),
        };

        var a = DoubleEliminationBracket.Replay("tournament-1", teams, results);
        var b = DoubleEliminationBracket.Replay("tournament-1", teams, Enumerable.Reverse(results).ToList());

        Assert.Equal(
            a.PendingMatches.Select(m => (m.Id, m.HomeTeamId, m.VisitorTeamId)).OrderBy(x => x.Id),
            b.PendingMatches.Select(m => (m.Id, m.HomeTeamId, m.VisitorTeamId)).OrderBy(x => x.Id));
    }

    [Fact]
    public void Constructor_WithDuplicateTeamIds_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() =>
            new DoubleEliminationBracket("tournament-1", new List<string> { "t1", "t2", "t1" }, NoOpSeeder));
    }

    [Fact]
    public void Replay_DoesNotShuffleSeededTeams()
    {
        var bracket = DoubleEliminationBracket.Replay(
            "tournament-1", new List<string> { "t4", "t3", "t2", "t1" }, Array.Empty<(string, Winner)>());

        Assert.Equal("t4", bracket.PendingMatches[0].HomeTeamId);
        Assert.Equal("t3", bracket.PendingMatches[0].VisitorTeamId);
    }

    private static List<(string Id, string Home, string Visitor)> LosersMatches(DoubleEliminationBracket bracket)
        => bracket.PendingMatches
            .Where(m => m.Id.StartsWith("lb"))
            .Select(m => (m.Id, m.HomeTeamId, m.VisitorTeamId))
            .OrderBy(x => x.Id)
            .ToList();

    private static void PlayByHomeTeamId(DoubleEliminationBracket bracket, string expectedWinnerTeamId)
    {
        var match = bracket.PendingMatches.First(m =>
            m.HomeTeamId == expectedWinnerTeamId || m.VisitorTeamId == expectedWinnerTeamId);

        var winner = match.HomeTeamId == expectedWinnerTeamId
            ? Winner.Home
            : Winner.Visitor;

        bracket.ReportResult(match.Id, winner);
    }
}