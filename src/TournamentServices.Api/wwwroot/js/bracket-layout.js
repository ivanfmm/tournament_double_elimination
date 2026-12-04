// La API solo crea un partido cuando ya conoce a sus dos equipos. Para dibujar las casillas
// futuras, aquí se arma la misma estructura FIJA de Domain/Brackets/DoubleEliminationBracket.cs:
// qué partidos existen y de dónde sale cada lado depende solo del número de equipos, no de quién
// gane ni del orden de los resultados. Si cambia esa estructura en el backend, este archivo
// tiene que cambiar igual.

export function layoutFor(teamCount) {
  if (!Number.isInteger(teamCount) || teamCount < 2) throw new Error('Se necesitan al menos 2 equipos.');
  return new Structure(teamCount).toLayout();
}

// Fuentes de un lado de un partido:
//   { kind: 'seed', seedIndex }   equipo del sorteo (solo ronda 1 del winners)
//   { kind: 'bye' }               casilla vacía
//   { kind: 'winner', key }       ganador del partido `key`
//   { kind: 'loser', key }        perdedor del partido `key`
class Structure {
  constructor(n) {
    let total = 1;
    while (total < n) total *= 2;
    this.n = n;
    this.totalSlots = total;
    this.rounds = Math.log2(total);
    this.byeCount = total - n;
    this.lbRoundCount = Math.max(0, 2 * this.rounds - 2);
    this.nodes = new Map();

    this.buildWinners();
    this.buildLosers();
    this.resolveByes();
  }

  add(key, side, round, index, sources) {
    const node = { key, side, round, index, sources, kind: 'match' };
    this.nodes.set(key, node);
    return node;
  }

  buildWinners() {
    // Ronda 1: los primeros byeCount pares tienen bye; el sorteo se reparte en orden.
    let seed = 0;
    for (let i = 0; i < this.totalSlots / 2; i++) {
      const home = { kind: 'seed', seedIndex: seed++ };
      const visitor = i < this.byeCount ? { kind: 'bye' } : { kind: 'seed', seedIndex: seed++ };
      this.add(`wb-r1-m${i}`, 'W', 1, i, [home, visitor]);
    }
    for (let r = 2; r <= this.rounds; r++) {
      for (let i = 0; i < this.totalSlots >> r; i++) {
        this.add(`wb-r${r}-m${i}`, 'W', r, i, [
          { kind: 'winner', key: `wb-r${r - 1}-m${i * 2}` },
          { kind: 'winner', key: `wb-r${r - 1}-m${i * 2 + 1}` },
        ]);
      }
    }
  }

  losersRoundSize(l) {
    return this.totalSlots >> (Math.floor((l + 1) / 2) + 1);
  }

  buildLosers() {
    for (let l = 1; l <= this.lbRoundCount; l++) {
      const size = this.losersRoundSize(l);
      for (let i = 0; i < size; i++) {
        let sources;
        if (l === 1) {
          sources = [{ kind: 'loser', key: `wb-r1-m${i * 2}` }, { kind: 'loser', key: `wb-r1-m${i * 2 + 1}` }];
        } else if (l % 2 === 0) {
          // Drop-in: el ganador del losers anterior (local) contra el que baja de WB ronda r.
          // En rondas pares de winners el orden de bajada va invertido, igual que en el backend.
          const r = l / 2 + 1;
          const wbIndex = r % 2 === 0 ? size - 1 - i : i;
          sources = [{ kind: 'winner', key: `lb-r${l - 1}-m${i}` }, { kind: 'loser', key: `wb-r${r}-m${wbIndex}` }];
        } else {
          sources = [{ kind: 'winner', key: `lb-r${l - 1}-m${i * 2}` }, { kind: 'winner', key: `lb-r${l - 1}-m${i * 2 + 1}` }];
        }
        this.add(`lb-r${l}-m${i}`, 'L', l, i, sources);
      }
    }
  }

  // Marca qué partidos no se juegan porque les llega un bye. Los nodos se crearon en orden
  // de dependencia (winners, luego losers por ronda), así que basta una pasada.
  resolveByes() {
    for (const node of this.nodes.values()) {
      const byes = node.sources.map((s) => this.isBye(s));
      if (byes[0] && byes[1]) node.kind = 'void';
      else if (byes[0] || byes[1]) node.kind = node.side === 'W' ? 'bye' : 'carry';
    }
  }

  // ¿Esta fuente nunca va a traer un equipo?
  isBye(source) {
    if (source.kind === 'bye') return true;
    if (source.kind === 'seed') return false;
    const node = this.nodes.get(source.key);
    if (source.kind === 'loser') return node.kind !== 'match';
    return node.kind === 'void';
  }

  toLayout() {
    const nodes = [...this.nodes.values()];

    const winners = [];
    for (let r = 1; r <= this.rounds; r++) {
      const slots = nodes.filter((n) => n.side === 'W' && n.round === r).map((n) => ({
        key: n.key,
        index: n.index,
        kind: n.kind === 'match' ? 'match' : 'bye',
        // En un par con bye el equipo del sorteo (lado local) pasa directo.
        byeSeedIndex: n.kind === 'match' ? null : n.sources[0].seedIndex,
        sources: n.sources,
      }));
      winners.push({ id: `wb-r${r}`, title: winnersTitle(r, this.rounds), slots });
    }

    // Una ronda de losers sin ningún partido real (solo pases libres) no se dibuja.
    const losers = [];
    for (let l = 1; l <= this.lbRoundCount; l++) {
      const roundNodes = nodes.filter((n) => n.side === 'L' && n.round === l);
      if (!roundNodes.some((n) => n.kind === 'match')) continue;
      const isDropIn = l % 2 === 0;
      losers.push({
        id: `lb-r${l}`,
        title: l === this.lbRoundCount ? 'Final de losers' : `Losers ${l}`,
        note: isDropIn ? `Entran los que pierden la ronda ${l / 2 + 1} de winners` : null,
        slots: roundNodes.filter((n) => n.kind !== 'void').map((n) => ({
          key: n.key, index: n.index, kind: n.kind, sources: n.sources,
        })),
      });
    }

    const lbChampion = this.lbRoundCount === 0
      ? { kind: 'loser', key: 'wb-r1-m0' }
      : { kind: 'winner', key: `lb-r${this.lbRoundCount}-m0` };
    const gfSources = [{ kind: 'winner', key: `wb-r${this.rounds}-m0` }, lbChampion];

    const final = [
      { id: 'grand-final', title: 'Gran final', slots: [{ key: 'grand-final', index: 0, kind: 'match', sources: gfSources }] },
      { id: 'grand-final-reset', title: 'Final de desempate', slots: [{ key: 'grand-final-reset', index: 0, kind: 'reset' }] },
    ];

    const matchKeys = nodes.filter((n) => n.kind === 'match').map((n) => n.key);
    const keys = new Set([...matchKeys, 'grand-final', 'grand-final-reset']);
    return {
      teamCount: this.n,
      byeCount: this.byeCount,
      rounds: this.rounds,
      winners,
      losers,
      final,
      keys,
      nodes: this.nodes,
      baseMatchCount: matchKeys.length + 1,
    };
  }
}

function winnersTitle(round, rounds) {
  const fromEnd = rounds - round;
  if (fromEnd === 0) return 'Final de winners';
  if (fromEnd === 1) return 'Semifinal';
  if (fromEnd === 2) return 'Cuartos de final';
  return `Ronda ${round}`;
}

// Los partidos sin bracketKey no son del bracket. Si llega una clave que el cálculo no conoce,
// el partido se muestra aparte para no perderlo.
export function placeMatches(layout, matches) {
  const byKey = new Map();
  const others = [];
  for (const match of matches) {
    if (!match.bracketKey) continue;
    if (layout.keys.has(match.bracketKey)) byKey.set(match.bracketKey, match);
    else others.push(match);
  }
  if (others.length) console.warn('Partidos con bracketKey fuera del layout:', others.map((m) => m.bracketKey));
  return { byKey, others };
}

function describeKey(key) {
  const wb = /^wb-r(\d+)-m(\d+)$/.exec(key);
  if (wb) return `W${wb[1]} P${Number(wb[2]) + 1}`;
  const lb = /^lb-r(\d+)-m(\d+)$/.exec(key);
  if (lb) return `L${lb[1]} P${Number(lb[2]) + 1}`;
  return key;
}

// Resuelve el equipo que trae una fuente, si ya se sabe. Los partidos que no se juegan
// (por bye) se atraviesan hasta llegar al equipo que avanza sin jugar.
function resolveSource(layout, source, byKey, seededTeamIds) {
  if (source.kind === 'seed') return { teamId: seededTeamIds?.[source.seedIndex] ?? null, from: 'Sorteo' };
  if (source.kind === 'bye') return { teamId: null, from: 'Sin rival' };

  const node = layout.nodes.get(source.key);
  if (node && node.kind !== 'match') {
    if (source.kind === 'loser' || node.kind === 'void') return { teamId: null, from: 'Sin rival' };
    const real = node.sources.find((s) => s.kind !== 'bye' && !(s.kind !== 'seed' && isVoidSource(layout, s)));
    return real ? resolveSource(layout, real, byKey, seededTeamIds) : { teamId: null, from: 'Sin rival' };
  }

  const match = byKey.get(source.key);
  if (match?.isCompleted && match.winner) {
    const homeWon = match.winner === 'HOME';
    const wantsWinner = source.kind === 'winner';
    const teamId = wantsWinner === homeWon ? match.homeTeamId : match.visitorTeamId;
    return { teamId, from: null };
  }
  return { teamId: null, from: `${source.kind === 'winner' ? 'Ganador' : 'Perdedor'} de ${describeKey(source.key)}` };
}

function isVoidSource(layout, source) {
  const node = layout.nodes.get(source.key);
  if (!node) return false;
  if (source.kind === 'loser') return node.kind !== 'match';
  return node.kind === 'void';
}

// Para dibujar una casilla que todavía no tiene partido: de dónde sale cada lado.
export function slotFeeders(layout, slot, byKey, seededTeamIds) {
  if (!slot.sources) return null;
  return slot.sources.map((source) => resolveSource(layout, source, byKey, seededTeamIds));
}

// Se conserva por compatibilidad con la vista del winners.
export function winnersFeeders(layout, round, index, byKey, seededTeamIds) {
  if (round === 1) return null;
  return slotFeeders(layout, layout.winners[round - 1].slots[index], byKey, seededTeamIds);
}
