import { describe, expect, it } from 'vitest';
import type { ControlState, HudSnapshot, UnitCatalog } from '@mo-hud/shared';
import { resolveUnitEffects } from '../src/effects/unitEffects';
import { resolveEffectiveCanvasSize } from '../src/layouts/DefaultEsportsLayout';
import { sortAndFilterUnits } from '../src/widgets/UnitRail';
import { UnitOrderStabilizer } from '../src/widgets/unitOrderStabilizer';

const mockCatalog: UnitCatalog = {
  base: {
    VOLKOV: 'byid/VOLKOV.png',
    KINGS: 'byid/KINGS.png',
    LIBRC: 'byid/LIBRA.png',
    E1: 'byid/E1.png',
    APOC: 'byid/APOC.png'
  },
  alt: {},
  sync: { KINGS: 'KNIGHT' },
  cats: {
    VOLKOV: 'inf:sv:hero:one',
    KINGS: 'inf:gen:sync',
    LIBRC: 'inf:ep:clone',
    E1: 'inf:al',
    APOC: 'veh:sv:one'
  },
  heroes: ['VOLKOV']
};

const baseControl: ControlState = {
  show_score: true,
  show_units: true,
  show_queues: true,
  show_supers: true,
  observer_gate: false,
  match_name: '',
  score_l: 0,
  score_r: 0,
  mode_label: '',
  layout_id: 'esports-default',
  yield_top_left: false,
  auto_hide_on_blur: true,
  cursor_indicator: false,
  cursor_only_when_covered: true,
  show_wait_hint: true,
  hide_queue_on_menu: true,
  enable_unit_effects: true,
  hidden_count_mode: 'keep',
  unit_priority: ['hero', 'one', 'cnt'],
  pinned_units: [],
  hidden_units: [],
  hidden_tags: [],
  unit_icon_overrides: {},
  super_priority: [],
  hidden_supers: []
};

describe('unitEffects plugin registry', () => {
  it.each([['ARCH', 'ARCHW'], ['ARCHW', 'ARCH'], ['ARCH2', 'archw']])(
    'matches a unit effect for %s when the extension rule names %s', (unit, rule) => {
      const fx = resolveUnitEffects({ id: unit, count: 1, hp: 100, maxhp: 100, veterancy: 0 }, mockCatalog, {
        enabled: true,
        extraRules: [
          { id: 'forms', unitIds: [rule], wrapperClass: 'fx-form' },
          { id: 'other', unitIds: ['ROBO'], wrapperClass: 'fx-other-unit' },
        ],
      });
      expect(fx.wrapperClasses).toContain('fx-form');
      expect(fx.wrapperClasses).not.toContain('fx-other-unit');
    }
  );

  it('applies hero gold aura (no star text overlay), nano sync badge & clone tag', () => {
    const heroRes = resolveUnitEffects(
      { id: 'VOLKOV', count: 1, hp: 500, maxhp: 500, veterancy: 2 },
      mockCatalog,
      { enabled: true }
    );
    expect(heroRes.wrapperClasses).toContain('fx-hero-aura');
    expect(heroRes.badges).toHaveLength(0);

    const syncRes = resolveUnitEffects(
      { id: 'KINGS', count: 2, hp: 400, maxhp: 400, veterancy: 0 },
      mockCatalog,
      { enabled: true }
    );
    expect(syncRes.wrapperClasses).toContain('fx-sync-ring');
    expect(syncRes.badges.some(b => b.iconUrl === '/icons/fsncicon.png')).toBe(true);

    const cloneRes = resolveUnitEffects(
      { id: 'LIBRC', count: 3, hp: 300, maxhp: 300, veterancy: 0 },
      mockCatalog,
      { enabled: true }
    );
    expect(cloneRes.wrapperClasses).toContain('fx-clone-unit');
    expect(cloneRes.badges.some(b => b.text === '复制')).toBe(true);
  });

  it('supports custom extra rules without shaking unit icons on spawn', () => {
    const res = resolveUnitEffects(
      { id: 'E1', count: 5, hp: 100, maxhp: 500, veterancy: 0 },
      mockCatalog,
      {
        enabled: true,
        isSpawnPulsing: true,
        extraRules: [{ id: 'custom-e1', unitIds: ['E1'], wrapperClass: 'fx-custom-gi' }]
      }
    );
    expect(res.wrapperClasses).not.toContain('fx-spawn-pulse');
    expect(res.wrapperClasses).toContain('fx-custom-gi');
  });

  it('retains semantic badges (sync/clone/hero border) when fancy effects are disabled', () => {
    const syncRes = resolveUnitEffects(
      { id: 'KINGS', count: 1, hp: 50, maxhp: 500, veterancy: 0 },
      mockCatalog,
      { enabled: false, isSpawnPulsing: true }
    );
    expect(syncRes.wrapperClasses).toHaveLength(0);
    expect(syncRes.badges.some(b => b.iconUrl === '/icons/fsncicon.png')).toBe(true);
  });

  it('orders pinned_units ahead of rule tiers and respects hidden filters', () => {
    const units = [
      { id: 'E1', count: 12, hp: 100, maxhp: 100, veterancy: 0 },
      { id: 'VOLKOV', count: 1, hp: 500, maxhp: 500, veterancy: 0 },
      { id: 'APOC', count: 1, hp: 800, maxhp: 800, veterancy: 0 },
      { id: 'KINGS', count: 2, hp: 400, maxhp: 400, veterancy: 0 }
    ];
    const ctrl: ControlState = {
      ...baseControl,
      pinned_units: ['KINGS', 'E1'],
      hidden_units: ['APOC']
    };
    const { visible, hiddenCount } = sortAndFilterUnits(units, ctrl, mockCatalog);
    expect(hiddenCount).toBe(1);
    expect(visible.map(u => u.id)).toEqual(['KINGS', 'E1', 'VOLKOV']);
  });

  it('honors the resolved priority tiers after a rule change during cooldown', () => {
    const units = [
      { id: 'VOLKOV', count: 1, hp: 500, maxhp: 500, veterancy: 0 },
      { id: 'E1', count: 12, hp: 100, maxhp: 100, veterancy: 0 }
    ];
    const published = new UnitOrderStabilizer();
    const run = (s: UnitOrderStabilizer, order: string[], now: number) => {
      const { visible, tierById } = sortAndFilterUnits(units, { ...baseControl, unit_priority: order }, mockCatalog);
      return s.stabilize('player', visible, { tierById, configSig: order.join(','), now }).map(u => u.id);
    };
    expect(run(published, ['hero', 'cnt'], 100)).toEqual(['VOLKOV', 'E1']);
    const draft = published.fork();
    expect(run(draft, ['cnt', 'hero'], 101)).toEqual(['E1', 'VOLKOV']);
    expect(run(draft, ['cnt', 'hero'], 102)).toEqual(['E1', 'VOLKOV']);
    expect(run(published, ['hero', 'cnt'], 102)).toEqual(['VOLKOV', 'E1']);
  });

  it('corrects windowed 1080p canvas dimensions when PrimarySurface reports 2K desktop size', () => {
    const screen: HudSnapshot['screen'] = {
      valid: true,
      width: 2560,
      height: 1440,
      windowed: true,
      sidebar_side: 1,
      view_rect: [0, 0, 1752, 1048],
      sidebar_rect: [1752, 158, 168, 922],
      window_rect: [0, 0, 1920, 1080],
      sidebar_surface: [168, 1080],
      radar_rect: [18, 49, 132, 108],
      radar_view_rect: [0, 0, 0, 0],
      radar_scale: 1
    };
    expect(resolveEffectiveCanvasSize(screen)).toEqual({ valid: true, width: 1920, height: 1080 });
  });
});
