import { createElement } from 'react';
import { renderToStaticMarkup } from 'react-dom/server';
import catalog from '../../../../assets/data/unit_catalog.json';
import { BuildQueueColumn } from '../src/widgets/BuildQueueColumn';
import { WingEsportsLayout } from '../src/layouts/DefaultEsportsLayout';
import { sortAndFilterUnits, UnitRail } from '../src/widgets/UnitRail';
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

  it('keeps a single stable slot without delta animations across canonicalized transition frames', () => {
    for (let frame = 1; frame <= 6; frame++) {
      publish(makePlayer({ unit_types: [{ id: 'ROBO', count: 8, hp: 2428, maxhp: 4000, veterancy: 2 }] }), { frame });
      expect(state().prevUnitCounts).toEqual({ '0:ROBO': 8 });
      expect(state().unitDeltas).toEqual({});
    }
  });

  it('uses canonical controls without rewriting or merging raw replay items', () => {
    const units = ['VOLKOV', 'ROBOW', 'ROBO'].map(id => ({ ...hero, id }));
    const control = { ...state().control, pinned_units: ['ROBO'] };
    const { visible, tierById } = sortAndFilterUnits(units, control, catalog);
    expect(visible.map(u => u.id)).toEqual(['ROBO', 'ROBOW', 'VOLKOV']);
    expect(tierById.get('ROBOW')).toBe(tierById.get('ROBO'));
    for (const filter of [{ hidden_units: ['ROBO'] }, { hidden_tags: ['veh'] }]) {
      const result = sortAndFilterUnits(units, { ...control, ...filter }, catalog);
      expect(result.visible.map(u => u.id)).toEqual(['VOLKOV']);
      expect(result.hiddenCount).toBe(2);
    }
    expect(units.map(u => u.id)).toEqual(['VOLKOV', 'ROBOW', 'ROBO']);
  });

  it('does not reintroduce a hidden hero through its defeat effect', () => {
    publish(player(70, true));
    publish(player(70, false), { frame: 101 });
    const render = (hidden_units: string[], hidden_tags: string[]) => renderToStaticMarkup(createElement(UnitRail, {
      players: state().model!.teams[0].players, side: 'left', perTeam: 1, variant: 'wing', catalog,
      control: { ...state().control, hidden_units, hidden_tags, show_supers: false },
      superCatalog: null, dyingHeroes: state().dyingHeroes, unitDeltas: {},
      leftPx: 0, topPx: 0, widthPx: 180, heightPx: 500
    }));
    expect(render([], [])).toContain('fx-hero-ko');
    expect(render(['VOLKOV'], [])).not.toContain('fx-hero-ko');
    expect(render([], ['inf'])).not.toContain('fx-hero-ko');
  });

  it('anchors both rails to the viewport and leaves the native sidebar clear without geometry', () => {
    const first = player(50, true);
    publish(first, { players: [first, makePlayer({ index: 1, slot: 1, name: 'P2', allies_mask: 2 })] });
    for (const designW of [1920, 2054]) {
      const html = renderToStaticMarkup(createElement(WingEsportsLayout, {
        snapshot: state().snapshot!, model: state().model!, control: { ...state().control, show_supers: true },
        unitCatalog: catalog, superCatalog: null, dyingHeroes: {}, unitDeltas: {}, finishedQueues: {},
        designW, designH: 1080
      }));
      const rails = Array.from(html.matchAll(/<aside [^>]*style="left:([0-9.]+)px/g), match => Number(match[1]));
      const sidebar = designW - Math.round(designW * 0.0875);
      expect(rails).toEqual([6, sidebar - 152 - 6]);
      expect(html).toContain('left:' + sidebar + 'px');
    }
  });

  it.each([
    [1024, 768], [1280, 720], [1280, 800], [1366, 768], [1440, 900], [1600, 900],
    [1680, 1050], [1920, 1080], [1920, 1200], [2560, 1080], [2560, 1440],
    [2560, 1600], [3440, 1440], [3840, 2160], [2560, 1440, 1.5], [3840, 2160, 2],
    [960, 600, 1, 2], [1280, 720, 1, 2], [1720, 720, 1, 2], [1280, 720, 1, 3]
  ])('aligns queue and rails in frame %ix%i (case %#)', (width, height, scale = 1, zoom = 1) => {
    const w = 168 * scale;
    const x = width - w;
    const top = Math.round(166 * scale);
    const bottom = Math.round((227 + Math.floor((height / scale - 227 - 33) / 50) * 50) * scale);
    const first = player(50, true);
    publish(first, {
      players: [first, makePlayer({ index: 1, slot: 1, name: 'P2', allies_mask: 2 })],
      screen: {
        ...snapshot(first).screen!, valid: true, canvas_verified: true, width, height,
        view_rect: [0, 0, x, height - 32 * scale], sidebar_rect: [x, 0, w, height],
        radar_rect: [x + 16 * scale, 49 * scale, 140 * scale, 108 * scale],
        queue_rect: [x, top, w, bottom - top]
      }
    });
    for (const dpi of [1, 1.25, 1.5]) {
      const vw = width * zoom / dpi;
      const vh = height * zoom / dpi;
      const u = Math.min(vw / 1920, vh / 1080);
      const html = renderToStaticMarkup(createElement(WingEsportsLayout, {
        snapshot: state().snapshot!, model: state().model!, control: { ...state().control, show_supers: true },
        unitCatalog: catalog, superCatalog: null, dyingHeroes: {}, unitDeltas: {}, finishedQueues: {},
        designW: vw / u, designH: vh / u, localWindow: true
      }));
      const match = html.match(/<section [^>]*style="left:([\d.]+)px;top:([\d.]+)px;width:([\d.]+)px;height:([\d.]+)px/);
      expect(match).toBeTruthy();
      const [l, t, qw, qh] = match!.slice(1).map(n => Number(n) * u * dpi);
      for (const diff of [l - x * zoom, t - top * zoom, l + qw - width * zoom, t + qh - bottom * zoom]) {
        expect(Math.abs(diff)).toBeLessThan(1);
      }
      const rails = Array.from(html.matchAll(/<aside [^>]*style="left:([0-9.]+)px/g), m => Number(m[1]));
      expect(rails[0]).toBe(6);
      expect(rails[1] + 152 + 6).toBeCloseTo(l / (u * dpi));
    }
  });

  it('hides just the queue on Esc and restores it even on the same tick', () => {
    function render(menu_open: boolean, hide_queue_on_menu = true) {
      publish(player(50, true), { menu_open, paused: true });
      const model = state().model!;
      const common = {
        players: model.teams[0].players, perTeam: 1, variant: 'wing' as const, catalog,
        control: { ...state().control, hide_queue_on_menu }, leftPx: 0, topPx: 0, widthPx: 180, heightPx: 500
      };
      const rail = renderToStaticMarkup(createElement(UnitRail, {
        ...common, side: 'left', superCatalog: null, dyingHeroes: {}, unitDeltas: {}
      }));
      expect(rail).toContain('VOLKOV');
      return renderToStaticMarkup(createElement(BuildQueueColumn, {
        ...common, menuOpen: model.menuOpen, stolenTechEnabled: false, finishedQueues: {}
      }));
    }
    expect(render(false)).toContain('APOC');
    expect(render(true)).toBe('');
    expect(render(true, false)).toContain('APOC');
    expect(render(false)).toContain('APOC');
  });

  it('applies the same settings to queue heads, following items and chosen icons', () => {
    publish(makePlayer({ queues: { vehicle: { id: 'ROBOW', pct: 50, suspended: false, next: ['ARCHW', 'APOC'] } } }));
    const render = (hidden_units: string[]) => renderToStaticMarkup(createElement(BuildQueueColumn, {
      players: state().model!.teams[0].players, perTeam: 1, variant: 'wing', catalog,
      control: { ...state().control, hidden_units, unit_icon_overrides: { ROBO: 'ARCH2' } },
      menuOpen: false, stolenTechEnabled: false, finishedQueues: {}, leftPx: 0, topPx: 0, widthPx: 180, heightPx: 500
    }));
    const visible = render(['ARCH']);
    expect(visible).toContain('/icons/byid/ARCH2.png');
    expect(visible).toContain('后续 1 项');
    expect(render(['ROBO'])).toContain('已隐藏单位');
  });
});
