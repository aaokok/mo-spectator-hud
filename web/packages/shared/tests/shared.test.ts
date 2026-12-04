import { describe, expect, it } from 'vitest';
import {
  buildMatchViewModel,
  groupPlayersByAlliance,
  MatchRoster,
  getFactionCn,
  getFlagUrl,
  getStolenTechLevel,
  MO_FACTIONS,
  resolveUnitIconUrl,
  STOLEN_TECH_SIDES,
  type HudSnapshot,
  type PlayerSnapshot,
  type UnitCatalog
} from '../src/index';

function makePlayer(overrides: Partial<PlayerSnapshot>): PlayerSnapshot {
  return {
    slot: 0,
    index: 0,
    name: 'P',
    uiname: 'P',
    faction: 'USSR',
    country: 'USSR',
    side: 1,
    ai_diff: 0,
    color: [255, 0, 0],
    team: 0,
    allies_mask: 1,
    human: true,
    in_control: true,
    is_observer_house: false,
    cash: 10000,
    spent: 0,
    harvested: 0,
    stolen: 0,
    storage: 0,
    power: [500, 300, 200],
    kills: 0,
    kills_units: 0,
    kills_buildings: 0,
    lost: 0,
    lost_units: 0,
    lost_buildings: 0,
    score: 0,
    spawn: 0,
    flags: { win: 0, lose: 0, defeated: 0, gameover: 0, resigned: 0, gaveup: 0, lostconn: 0 },
    infiltration: { side0: 0, side1: 0, side2: 0, barracks: 0, war_factory: 0, stolen_tech: 0, stolen_tech_ok: true },
    supers: [],
    queues: {},
    unit_types: [],
    ...overrides
  };
}

describe('@mo-hud/shared', () => {
  it('contains all 12 MO 3.3.6 sub-factions with valid flags', () => {
    expect(Object.keys(MO_FACTIONS)).toHaveLength(12);
    expect(getFactionCn('PsiCorps')).toBe('心灵军团');
    expect(getFactionCn('Guild3')).toBe('最后堡垒');
    expect(getFlagUrl('Europeans')).toBe('/flags/euro.png');
  });

  it('groups 2v2 players by mutual allies_mask and filters observer houses', () => {
    const snap: HudSnapshot = {
      schema: 2,
      ok: true,
      pid: 1,
      ts: 1,
      phase: 'match',
      client_running: true,
      frame: 100,
      elapsed_sec: 6,
      paused: false,
      menu_open: false,
      menu: { dialogs: 0, owner_draw: 0 },
      game_mode: 3,
      players_in_session: 4,
      players_max: 4,
      out_of_sync: false,
      map: 'TestMap',
      map_uiname: '测试图',
      map_file: '',
      session_file: '',
      options: { money: 10000, speed: 6, ai: 0, ai_diff: 0, shortgame: 1, stolen_tech: true },
      observer: { is_observer: true, observer_mode: 1 },
      uagg_dropped: 0,
      uagg_skipped: 0,
      screen: {
        valid: false, width: 0, height: 0, windowed: true, sidebar_side: 1,
        view_rect: [0, 0, 0, 0], sidebar_rect: [0, 0, 0, 0], window_rect: [0, 0, 0, 0],
        sidebar_surface: [0, 0], radar_rect: [0, 0, 0, 0], radar_view_rect: [0, 0, 0, 0], radar_scale: 0
      },
      node_names: [],
      players: [
        makePlayer({ index: 0, uiname: 'A1', allies_mask: (1 << 0) | (1 << 1) }),
        makePlayer({ index: 1, uiname: 'A2', allies_mask: (1 << 0) | (1 << 1) }),
        makePlayer({ index: 2, uiname: 'B1', allies_mask: (1 << 2) | (1 << 3) }),
        makePlayer({ index: 3, uiname: 'B2', allies_mask: (1 << 2) | (1 << 3) }),
        makePlayer({ index: 4, uiname: 'OBS', is_observer_house: true })
      ]
    };

    const vm = buildMatchViewModel(snap);
    expect(vm.perTeam).toBe(2);
    expect(vm.ffa).toBe(false);
    expect(vm.teams[0].players.map(p => p.displayName)).toEqual(['A1', 'A2']);
    expect(vm.teams[1].players.map(p => p.displayName)).toEqual(['B1', 'B2']);
  });

  it('keeps FFA sides deterministic across reordered packets and departures', () => {
    const players = [0, 1, 2, 3, 4].map(index => makePlayer({ index, allies_mask: 1 << index }));
    players[0].allies_mask |= 1 << 1; // unilateral alliance must not merge the players
    const roster = new MatchRoster();
    const groups = groupPlayersByAlliance(players);
    expect(groups).toHaveLength(5);
    const indices = (r: ReturnType<MatchRoster['assign']>) => r.columns.map(col => col.map(p => p.index));
    const first = roster.assign(groups);
    expect(first.ffa).toBe(true);
    expect(indices(first)).toEqual([[0, 2, 4], [1, 3]]);
    expect(indices(new MatchRoster().assign(groupPlayersByAlliance([...players].reverse())))).toEqual(indices(first));
    const departed = roster.assign(groupPlayersByAlliance(players.slice(2).reverse()));
    expect(departed.ffa).toBe(true);
    expect(departed.sizes).toEqual([3, 2]);
    expect(indices(departed)).toEqual([[2, 4], [3]]);
  });

  it('decodes Ares 32-bit StolenTech pairs accurately', () => {
    const mask = (1 << 1) | (1 << 11) | (1 << 2); // 盟军整对(2) + 苏军半套(1)
    expect(getStolenTechLevel(mask, STOLEN_TECH_SIDES[0].bits)).toBe(2);
    expect(getStolenTechLevel(mask, STOLEN_TECH_SIDES[1].bits)).toBe(1);
    expect(getStolenTechLevel(mask, STOLEN_TECH_SIDES[2].bits)).toBe(0);
  });

  it('resolves base, alt cameo and custom overrides', () => {
    const catalog: UnitCatalog = {
      base: { APOC: 'byid/APOC.png' },
      alt: { APOC: 'apocuico.png' },
      sync: {},
      cats: {},
      heroes: ['VOLKOV']
    };
    expect(resolveUnitIconUrl('APOC', catalog)).toBe('/icons/byid/APOC.png');
    expect(resolveUnitIconUrl('APOC', catalog, { useAlt: true })).toBe('/icons/apocuico.png');
    expect(resolveUnitIconUrl('APOC', catalog, { overrides: { APOC: 'custom/my_apoc.png' } })).toBe('/custom_icons/my_apoc.png');
  });
});
