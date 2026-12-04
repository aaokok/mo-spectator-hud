import { getFactionCn, getFlagUrl, rgbToHex } from './gameData';
import type { HudSnapshot, PlayerSnapshot } from './types';

export interface PlayerView extends PlayerSnapshot {
  displayName: string;
  factionCn: string;
  flagUrl: string;
  colorHex: string;
  powerCap: number;
  powerUsed: number;
  lowPower: boolean;
  defeated: boolean;
  teamKey: 'A' | 'B';
}

export interface TeamColumn {
  key: 'A' | 'B';
  name: string;
  players: PlayerView[];
}

export interface MatchViewModel {
  ok: boolean;
  phase: string;
  mapName: string;
  elapsedSec: number;
  paused: boolean;
  menuOpen: boolean;
  ffa: boolean;
  perTeam: number;
  teamSizes: readonly [number, number];
  teams: [TeamColumn, TeamColumn];
}

function bitSet(mask: number, index: number): boolean {
  return index >= 0 && index < 32 && ((mask >>> index) & 1) === 1;
}

/**
 * 按 HouseClass.ArrayIndex 互置位并查集分队（team 字段游戏内恒 0 不可用）。
 */
export function groupPlayersByAlliance(roster: PlayerSnapshot[]): PlayerSnapshot[][] {
  const players = [...roster].sort((a, b) => a.index - b.index);
  const parent = players.map((_, i) => i);
  const find = (i: number): number => {
    let cur = i;
    while (parent[cur] !== cur) {
      parent[cur] = parent[parent[cur]];
      cur = parent[cur];
    }
    return cur;
  };
  const union = (a: number, b: number) => {
    const ra = find(a);
    const rb = find(b);
    if (ra !== rb) parent[rb] = ra;
  };

  for (let i = 0; i < players.length; i++) {
    for (let j = i + 1; j < players.length; j++) {
      const a = players[i];
      const b = players[j];
      if (bitSet(a.allies_mask, b.index) && bitSet(b.allies_mask, a.index)) {
        union(i, j);
      }
    }
  }

  const buckets = new Map<number, PlayerSnapshot[]>();
  players.forEach((p, idx) => {
    const root = find(idx);
    const arr = buckets.get(root) ?? [];
    arr.push(p);
    buckets.set(root, arr);
  });
  return Array.from(buckets.values());
}

export function packIntoTwoColumns(groups: PlayerSnapshot[][]): { columns: [PlayerSnapshot[], PlayerSnapshot[]]; ffa: boolean } {
  if (groups.length <= 2) {
    return {
      columns: [groups[0] ?? [], groups[1] ?? []],
      ffa: false
    };
  }
  const sorted = [...groups].sort((a, b) => b.length - a.length || a[0].index - b[0].index);
  const cols: [PlayerSnapshot[], PlayerSnapshot[]] = [[], []];
  for (const g of sorted) {
    const target = cols[0].length <= cols[1].length ? 0 : 1;
    cols[target].push(...g);
  }
  return { columns: cols, ffa: true };
}

function toPlayerView(p: PlayerSnapshot, teamKey: 'A' | 'B'): PlayerView {
  const powerCap = p.power?.[0] ?? 0;
  const powerUsed = p.power?.[1] ?? 0;
  const rawName = (p.uiname || '').trim() || (p.name || '').trim();
  const displayName = rawName && rawName !== '<human player>' ? rawName : (p.human ? '玩家' : '电脑');
  return {
    ...p,
    displayName,
    factionCn: getFactionCn(p.country, p.faction),
    flagUrl: getFlagUrl(p.country, p.faction),
    colorHex: rgbToHex(p.color),
    powerCap,
    powerUsed,
    lowPower: powerUsed > powerCap,
    defeated: Boolean(p.flags?.defeated),
    teamKey
  };
}

/** Keep the broadcast sides assigned at the start of a match, including vacant slots. */
export class MatchRoster {
  private readonly sides = new Map<number, 0 | 1>();
  private ffa = false;

  reset() {
    this.sides.clear();
    this.ffa = false;
  }

  assign(groups: PlayerSnapshot[][]) {
    if (this.sides.size === 0) {
      const packed = packIntoTwoColumns(groups);
      for (const p of packed.columns[0]) this.sides.set(p.index, 0);
      for (const p of packed.columns[1]) this.sides.set(p.index, 1);
      this.ffa = packed.ffa;
    }
    const columns: [PlayerSnapshot[], PlayerSnapshot[]] = [[], []];
    const sizes: [number, number] = [0, 0];
    for (const side of this.sides.values()) sizes[side]++;
    if (groups.some(group => group.some(player => !this.sides.has(player.index)))) this.ffa ||= groups.length > 2;
    for (const group of groups) {
      const votes = [0, 0];
      for (const player of group) {
        const side = this.sides.get(player.index);
        if (side !== undefined) votes[side]++;
      }
      const preferred = votes[0] === votes[1] ? (sizes[0] <= sizes[1] ? 0 : 1) : (votes[0] > votes[1] ? 0 : 1);
      for (const player of group) {
        let side = this.sides.get(player.index);
        if (side === undefined) {
          side = preferred;
          this.sides.set(player.index, side);
          sizes[side]++;
        }
        columns[side].push(player);
      }
    }
    for (const col of columns) col.sort((a, b) => a.index - b.index);
    return { columns, ffa: this.ffa, sizes };
  }
}

export function buildMatchViewModel(snapshot: HudSnapshot, displayRoster = new MatchRoster()): MatchViewModel {
  const roster = (snapshot.players ?? []).filter(p => !p.is_observer_house);
  const groups = groupPlayersByAlliance(roster);
  const { columns, ffa, sizes } = displayRoster.assign(groups);

  const teamA: TeamColumn = {
    key: 'A',
    name: '分队 A',
    players: columns[0].map(p => toPlayerView(p, 'A'))
  };
  const teamB: TeamColumn = {
    key: 'B',
    name: '分队 B',
    players: columns[1].map(p => toPlayerView(p, 'B'))
  };

  const perTeam = Math.max(1, ...sizes);
  const mapName = (snapshot.map_uiname || '').trim()
    || (snapshot.map || '').trim()
    || (snapshot.map_file || '').trim()
    || '未知地图';

  return {
    ok: snapshot.ok,
    phase: snapshot.phase,
    mapName,
    elapsedSec: snapshot.elapsed_sec || 0,
    paused: Boolean(snapshot.paused),
    menuOpen: Boolean(snapshot.menu_open),
    ffa,
    perTeam,
    teamSizes: sizes,
    teams: [teamA, teamB]
  };
}
