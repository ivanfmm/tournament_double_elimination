using TournamentServices.Domain.Enums;
using TournamentServices.Domain.Exceptions;

namespace TournamentServices.Domain.Brackets;

// Bracket de doble eliminación con estructura FIJA: al sortear se arman todos los
// partidos (winners, losers y gran final) y cada uno sabe de dónde salen sus dos
// lados. Un partido se vuelve "pendiente" en cuanto se conocen sus dos equipos, sin
// esperar a que termine la ronda completa. Por eso el resultado del bracket no
// depende del orden en que se capturen los marcadores.
//
// Llaves de los partidos:
//   wb-r{ronda}-m{indice}   winners (ronda 1..k)
//   lb-r{ronda}-m{indice}   losers  (ronda 1..2k-2)
//   grand-final, grand-final-reset
//
// Estructura del losers con k rondas de winners (2^k casillas):
//   LB 1:              perdedores de WB R1, por parejas (m0 vs m1, m2 vs m3...)
//   LB 2(r-1), r>=2:   "drop-in": ganador del LB anterior vs perdedor de WB Rr
//   LB 2r-1,  2<=r<k:  ganadores del drop-in anterior, por parejas
// La ultima ronda del losers es la final de losers; su ganador va a la gran final.
//
// IMPORTANTE: wwwroot/js/bracket-layout.js replica esta estructura para dibujarla.
// Si cambias algo aquí, cámbialo también allá.
public class DoubleEliminationBracket
{
    public const string GrandFinalKey = "grand-final";
    public const string GrandFinalResetKey = "grand-final-reset";

    private readonly string _tournamentId;
    private readonly Dictionary<string, Node> _nodes = new();
    private readonly List<Match> _pendingMatches = new();
    private readonly Node _grandFinal;

    public IReadOnlyList<Match> PendingMatches => _pendingMatches.AsReadOnly();
    public bool IsCompleted { get; private set; }
    public string? ChampionTeamId { get; private set; }

    public DoubleEliminationBracket(string tournamentId, IReadOnlyList<string> teamIds, ITeamSeeder seeder)
    {
        if (string.IsNullOrWhiteSpace(tournamentId))
        {
            throw new DomainValidationException("El id del torneo es requerido.");
        }

        if (teamIds is null || teamIds.Count < 2)
        {
            throw new DomainValidationException("Se necesitan al menos 2 equipos para armar el bracket.");
        }

        if (seeder is null)
        {
            throw new DomainValidationException("Se requiere un ITeamSeeder para armar el bracket.");
        }

        if (teamIds.Distinct().Count() != teamIds.Count)
        {
            throw new DomainValidationException("La lista de equipos del bracket tiene ids repetidos.");
        }

        _tournamentId = tournamentId;

        var seeded = seeder.Seed(teamIds);
        var bracketSize = new BracketSize(seeded.Count);
        var initialSlots = BuildInitialSlots(seeded, bracketSize);

        _grandFinal = AddNode(GrandFinalKey, BracketSide.GrandFinal);
        var winnersRound1 = BuildStructure(bracketSize.TotalSlots, bracketSize.Rounds);

        // Se alimenta la ronda 1 con el sorteo; los byes se resuelven solos en cascada.
        for (var i = 0; i < winnersRound1.Length; i++)
        {
            Feed(winnersRound1[i], 0, initialSlots[i * 2].TeamId);
            Feed(winnersRound1[i], 1, initialSlots[i * 2 + 1].TeamId);
        }
    }

    // ----------------------------------------------------------------
    // Construcción de la estructura fija
    // ----------------------------------------------------------------

    private static BracketSlot[] BuildInitialSlots(IReadOnlyList<string> seededTeams, BracketSize bracketSize)
    {
        var slots = new BracketSlot[bracketSize.TotalSlots];
        var pairCount = bracketSize.TotalSlots / 2;
        var byeCount = bracketSize.ByeCount;
        var teamIndex = 0;

        // Los byes van en los primeros `byeCount` pares. Como ByeCount siempre es
        // menor a la mitad de las casillas, nunca queda un par "bye contra bye".
        for (var pair = 0; pair < pairCount; pair++)
        {
            slots[pair * 2] = BracketSlot.ForTeam(seededTeams[teamIndex++]);
            slots[pair * 2 + 1] = pair < byeCount
                ? BracketSlot.Bye()
                : BracketSlot.ForTeam(seededTeams[teamIndex++]);
        }

        return slots;
    }

    // Crea todos los nodos y los conecta. Regresa los nodos de la ronda 1 del winners.
    private Node[] BuildStructure(int totalSlots, int rounds)
    {
        // Winners: ronda r (1..k) tiene totalSlots / 2^r partidos
        var wb = new Node[rounds + 1][];
        for (var r = 1; r <= rounds; r++)
        {
            wb[r] = new Node[totalSlots >> r];
            for (var i = 0; i < wb[r].Length; i++)
            {
                wb[r][i] = AddNode($"wb-r{r}-m{i}", BracketSide.Winners);
            }
        }

        // Losers: 2k-2 rondas (con 2 equipos no hay losers)
        var lbRounds = Math.Max(0, 2 * rounds - 2);
        var lb = new Node[lbRounds + 1][];
        for (var l = 1; l <= lbRounds; l++)
        {
            lb[l] = new Node[LosersRoundSize(totalSlots, l)];
            for (var i = 0; i < lb[l].Length; i++)
            {
                lb[l][i] = AddNode($"lb-r{l}-m{i}", BracketSide.Losers);
            }
        }

        // --- Conexiones del winners ---
        for (var r = 1; r <= rounds; r++)
        {
            for (var i = 0; i < wb[r].Length; i++)
            {
                var node = wb[r][i];

                // Ganador: siguiente ronda del winners, o gran final (lado local)
                node.WinnerTo = r == rounds ? (_grandFinal, 0) : (wb[r + 1][i / 2], i % 2);

                // Perdedor: baja al losers
                if (rounds == 1)
                {
                    node.LoserTo = (_grandFinal, 1); // con 2 equipos el que pierde va directo a la gran final
                }
                else if (r == 1)
                {
                    node.LoserTo = (lb[1][i / 2], i % 2);
                }
                else
                {
                    // Drop-in: entra como visitante. Se invierte el orden en rondas pares
                    // para que no se repita tan pronto un cruce que ya se jugó.
                    var dropIn = lb[2 * (r - 1)];
                    var target = r % 2 == 0 ? dropIn.Length - 1 - i : i;
                    node.LoserTo = (dropIn[target], 1);
                }
            }
        }

        // --- Conexiones del losers (el perdedor queda eliminado) ---
        for (var l = 1; l <= lbRounds; l++)
        {
            for (var i = 0; i < lb[l].Length; i++)
            {
                var node = lb[l][i];

                if (l == lbRounds)
                {
                    node.WinnerTo = (_grandFinal, 1); // final de losers -> gran final (lado visitante)
                }
                else if (l % 2 == 1)
                {
                    node.WinnerTo = (lb[l + 1][i], 0); // ronda "entre ellos" -> drop-in, como local
                }
                else
                {
                    node.WinnerTo = (lb[l + 1][i / 2], i % 2); // drop-in -> siguiente ronda "entre ellos"
                }
            }
        }

        return wb[1];
    }

    // LB 1 y LB 2 tienen totalSlots/4 partidos; cada par de rondas siguiente, la mitad.
    private static int LosersRoundSize(int totalSlots, int losersRound)
        => totalSlots >> ((losersRound + 1) / 2 + 1);

    private Node AddNode(string key, BracketSide side)
    {
        var node = new Node(key, side);
        _nodes[key] = node;
        return node;
    }

    // ----------------------------------------------------------------
    // Avance: un lado de un partido queda definido (equipo o bye)
    // ----------------------------------------------------------------

    private void Feed(Node node, int side, string? teamId)
    {
        if (node.Resolved[side])
        {
            throw new InvalidOperationException($"El lado {side} del partido '{node.Key}' ya estaba definido.");
        }

        node.Teams[side] = teamId;
        node.Resolved[side] = true;

        if (!node.Resolved[0] || !node.Resolved[1])
        {
            return; // falta conocer al rival
        }

        var home = node.Teams[0];
        var visitor = node.Teams[1];

        if (home is not null && visitor is not null)
        {
            var match = new Match(node.Key, _tournamentId, home, visitor);
            node.Match = match;
            _pendingMatches.Add(match);
            return;
        }

        // Hay al menos un bye: el equipo que exista avanza sin jugar y no hay perdedor.
        Advance(node, winnerTeamId: home ?? visitor, loserTeamId: null);
    }

    private void Advance(Node node, string? winnerTeamId, string? loserTeamId)
    {
        node.IsDone = true;

        if (node.WinnerTo is { } winnerTo)
        {
            Feed(winnerTo.Node, winnerTo.Side, winnerTeamId);
        }

        if (node.LoserTo is { } loserTo)
        {
            Feed(loserTo.Node, loserTo.Side, loserTeamId);
        }
    }

    // ----------------------------------------------------------------
    // Reconstrucción desde la base de datos
    // ----------------------------------------------------------------

    /// <summary>
    /// Arma el bracket con el orden ya sorteado y vuelve a aplicar los resultados
    /// guardados. Con la estructura fija el orden de los resultados no cambia el
    /// bracket, pero cada partido debe venir después de los que lo alimentan
    /// (el orden en que se reportaron siempre cumple eso).
    /// </summary>
    public static DoubleEliminationBracket Replay(
        string tournamentId,
        IReadOnlyList<string> seededTeamIds,
        IEnumerable<(string MatchKey, Winner Winner)> results)
    {
        var bracket = new DoubleEliminationBracket(tournamentId, seededTeamIds, new KeepOrderSeeder());

        foreach (var (matchKey, winner) in results)
        {
            bracket.ReportResult(matchKey, winner);
        }

        return bracket;
    }

    // No baraja: el orden ya se sorteó al iniciar el torneo
    private sealed class KeepOrderSeeder : ITeamSeeder
    {
        public IReadOnlyList<string> Seed(IReadOnlyList<string> teamIds) => teamIds;
    }

    // ----------------------------------------------------------------
    // API pública: reportar resultados
    // ----------------------------------------------------------------

    public void ReportResult(string matchId, Winner winner)
    {
        if (!_nodes.TryGetValue(matchId, out var node) || node.Match is null || node.IsDone)
        {
            throw new DomainValidationException($"No hay un partido pendiente con id '{matchId}'.");
        }

        var match = node.Match;
        var winnerTeamId = winner == Winner.Home ? match.HomeTeamId : match.VisitorTeamId;
        var loserTeamId = winner == Winner.Home ? match.VisitorTeamId : match.HomeTeamId;

        _pendingMatches.Remove(match);

        switch (node.Side)
        {
            case BracketSide.GrandFinal:
                node.IsDone = true;
                // Lado 0 = campeón del winners (invicto). Si gana, se acaba; si no, desempate.
                if (winnerTeamId == node.Teams[0])
                {
                    Finish(winnerTeamId);
                }
                else
                {
                    var reset = AddNode(GrandFinalResetKey, BracketSide.GrandFinalReset);
                    Feed(reset, 0, winnerTeamId);
                    Feed(reset, 1, loserTeamId);
                }
                break;

            case BracketSide.GrandFinalReset:
                node.IsDone = true;
                Finish(winnerTeamId);
                break;

            default:
                Advance(node, winnerTeamId, loserTeamId);
                break;
        }
    }

    private void Finish(string championTeamId)
    {
        IsCompleted = true;
        ChampionTeamId = championTeamId;
    }

    // Un partido del bracket: sus dos lados (equipo o bye) y a dónde van ganador y perdedor.
    private sealed class Node(string key, BracketSide side)
    {
        public string Key { get; } = key;
        public BracketSide Side { get; } = side;
        public string?[] Teams { get; } = new string?[2];
        public bool[] Resolved { get; } = new bool[2];
        public (Node Node, int Side)? WinnerTo { get; set; }
        public (Node Node, int Side)? LoserTo { get; set; }
        public Match? Match { get; set; }
        public bool IsDone { get; set; }
    }
}
