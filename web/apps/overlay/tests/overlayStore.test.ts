import { beforeEach, describe, expect, it } from 'vitest';
import type { HudSnapshot, PlayerSnapshot } from '@mo-hud/shared';
import { useOverlayStore } from '../src/store/useOverlayStore';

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

function snapshot(player: PlayerSnapshot, overrides: Partial<HudSnapshot> = {}): HudSnapshot {
  return {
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
    players: [player],
    ...overrides
  };
}

const hero = { id: 'VOLKOV', count: 1, hp: 500, maxhp: 500, veterancy: 0 };
const player = (pct: number, withHero: boolean) => makePlayer({
  unit_types: withHero ? [hero] : [],
  queues: { vehicle: { id: 'APOC', pct, suspended: false, next: [] } }
});
const state = useOverlayStore.getState;
const publish = (p: PlayerSnapshot, overrides: Partial<HudSnapshot> = {}) => {
  state().setSnapshot(snapshot(p, { match_id: 'match-1', ...overrides }));
};

beforeEach(() => {
  useOverlayStore.setState(useOverlayStore.getInitialState(), true);
  state().setCatalogs({ base: {}, alt: {}, cats: {}, sync: {}, heroes: ['VOLKOV'] }, { items: [], cond: {} });
});

describe('overlay snapshot transitions', () => {
  it('resets on a new identity or a frame rollback on the same map', () => {
    publish(player(70, true));
    const revision = state().matchRevision;
    publish(player(100, false), { match_id: 'match-2', frame: 200 });
    expect(state().matchRevision).toBe(revision + 1);
    expect(state().dyingHeroes).toEqual({});
    expect(state().finishedQueues).toEqual({});
    publish(player(70, true), { match_id: 'match-2', frame: 201 });
    publish(player(100, false), { match_id: 'match-2', frame: 5 });
    expect(state().matchRevision).toBe(revision + 2);
    expect(state().dyingHeroes).toEqual({});
    expect(state().finishedQueues).toEqual({});
  });

  it('ignores a duplicate paused frame and recognizes zero-to-live and observed completion', () => {
    publish(player(70, true));
    publish(player(100, false), { paused: true });
    expect(state().finishedQueues).toEqual({});
    expect(state().dyingHeroes).toEqual({});
    publish(player(100, false), { frame: 101 });
    expect(state().finishedQueues['0:vehicle']).toBeGreaterThan(0);
    expect(state().dyingHeroes['0:VOLKOV']?.unit.count).toBe(0);
    publish(player(1, true), { frame: 102 });
    expect(state().unitDeltas['0:VOLKOV']?.dir).toBe('inc');
    expect(state().dyingHeroes['0:VOLKOV']).toBeUndefined();
  });

  it('triggers finish flash for units and mock queues that roll over without lingering at 100%', () => {
    publish(player(88, false), { frame: 200 });
    expect(state().finishedQueues).toEqual({});
    // 实机单位或 Mock (% 100) 完工直接切回低进度或清空队列
    publish(player(4, false), { frame: 201 });
    expect(state().finishedQueues['0:vehicle']).toBeGreaterThan(0);
  });
});
