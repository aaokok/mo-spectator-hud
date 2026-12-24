import { describe, expect, it } from 'vitest';
import {
  computeCanvasFrames,
  computeIconGridMetrics,
  computeIdealGridBoxSize,
  createDefaultCustomLayout,
  CUSTOM_WIDGET_MAP,
  DEFAULT_EFFECT_SETTINGS,
  EFFECT_PRESETS,
  normalizeCustomLayout,
  placeWidgetFromRect,
  resolveWidgetRect,
  snapWidgetRect,
  type ControlState,
  type ScreenLayout
} from '@mo-hud/shared';
import { resolveEffectRuntime } from '../src/effects/effectStyle';

function makeScreen(width: number, height: number, sidebarW = 168): ScreenLayout {
  return {
    valid: true,
    width,
    height,
    windowed: true,
    canvas_verified: true,
    sidebar_side: 1,
    view_rect: [0, 0, width - sidebarW, height],
    sidebar_rect: [width - sidebarW, 158, sidebarW, height - 158],
    window_rect: [0, 0, width, height],
    sidebar_surface: [sidebarW, height],
    radar_rect: [width - sidebarW, 0, sidebarW, 158],
    radar_view_rect: [width - sidebarW + 4, 4, sidebarW - 8, 150],
    radar_scale: 1
  };
}

describe('custom layout anchor & bottom bar math', () => {
  it('resolves game-sidebar build queue accurately across 720p, 1080p, and 2K', () => {
    const queueWidget = CUSTOM_WIDGET_MAP['build-queue'].defaultPlacement;

    const frames720 = computeCanvasFrames(1920, 1080, makeScreen(1280, 720, 168));
    const q720 = resolveWidgetRect(queueWidget, frames720);
    // On 1280x720 scaled to 1920x1080 (k = 1.5), 168px native sidebar = 252px
    expect(Math.round(q720.width)).toBe(252);
    expect(Math.round(q720.left)).toBe(1920 - 252);

    const frames2k = computeCanvasFrames(1920, 1080, makeScreen(2560, 1440, 168));
    const q2k = resolveWidgetRect(queueWidget, frames2k);
    // On 2560x1440 scaled to 1920x1080 (k = 0.75), 168px native sidebar = 126px
    expect(Math.round(q2k.width)).toBe(126);
    expect(Math.round(q2k.left)).toBe(1920 - 126);
  });

  it('auto-docks widgets dragged into the bottom bar and switches to horizontal orientation', () => {
    const frames = computeCanvasFrames(1920, 1080, makeScreen(1920, 1080, 168));
    const leftUnits = CUSTOM_WIDGET_MAP['unit-rail-left'].defaultPlacement;

    const placed = placeWidgetFromRect(leftUnits, 120, frames.bottomBar.y + 16, frames);
    expect(placed.dock).toBe('bottom-bar');
    expect(placed.anchor).toBe('bottom-left');
    expect(placed.w).toBe(CUSTOM_WIDGET_MAP['unit-rail-left'].defaultHorizontalSize.w);
    expect(placed.h).toBe(CUSTOM_WIDGET_MAP['unit-rail-left'].defaultHorizontalSize.h);

    const resolved = resolveWidgetRect(placed, frames);
    expect(resolved.orientation).toBe('horizontal');
    expect(resolved.inBottomBar).toBe(true);
    // Stays cleanly inside playfield, never overlapping native right sidebar
    expect(resolved.left + resolved.effWidth).toBeLessThanOrEqual(frames.playfield.x + frames.playfield.w);
  });

  it('keeps right-anchored widgets aligned to playfield edge on 21:9 ultrawide and clamps tiny viewports', () => {
    const rightUnits = CUSTOM_WIDGET_MAP['unit-rail-right'].defaultPlacement;
    const ultraFrames = computeCanvasFrames(2560, 1080, makeScreen(2560, 1080, 168));
    const ultraRect = resolveWidgetRect(rightUnits, ultraFrames);
    expect(ultraRect.left + ultraRect.effWidth).toBe(2560 - 168 - 14);

    const tinyFrames = computeCanvasFrames(640, 480, makeScreen(640, 480, 168));
    const tinyRect = resolveWidgetRect(rightUnits, tinyFrames);
    expect(tinyRect.left).toBeGreaterThanOrEqual(0);
    expect(tinyRect.top).toBeGreaterThanOrEqual(0);
    expect(tinyRect.left + tinyRect.effWidth).toBeLessThanOrEqual(640);
  });

  it('deduplicates widgets and strips unknown ids on normalizeCustomLayout', () => {
    const def = createDefaultCustomLayout('floating');
    const normalized = normalizeCustomLayout({
      schema_version: 1,
      base_variant: 'floating',
      widgets: [
        def.widgets[0],
        def.widgets[0],
        { ...def.widgets[1], id: 'unknown-widget' as never }
      ]
    });
    expect(normalized.base_variant).toBe('floating');
    expect(normalized.widgets).toHaveLength(1);
    expect(normalized.widgets[0].id).toBe('top-scoreboard');
  });

  it('snaps magnetically to playfield center, margins, bottom bar, and neighbor widgets', () => {
    const frames = computeCanvasFrames(1920, 1080, makeScreen(1920, 1080, 168));
    const scoreW = 320;
    const scoreH = 68;
    const pfCenterX = frames.playfield.x + frames.playfield.w / 2;

    // 靠近战场水平中线（偏差 7px）-> 精准磁吸居中并输出参考线
    const centered = snapWidgetRect(pfCenterX - scoreW / 2 + 7, 10, scoreW, scoreH, frames, [], 12);
    expect(centered.left).toBe(pfCenterX - scoreW / 2);
    expect(centered.top).toBe(8);
    expect(centered.guides.some(g => g.axis === 'x' && g.kind === 'center')).toBe(true);

    // 靠近相邻组件右缘 + 12px 间距与顶对齐 / 底对齐 -> 精确磁吸贴靠
    const neighbor = { id: 'cash-left' as const, left: 14, top: 8, effWidth: 230, effHeight: 62 };
    const topAligned = snapWidgetRect(14 + 230 + 12 + 5, 9, 210, 58, frames, [neighbor], 12);
    expect(topAligned.left).toBe(14 + 230 + 12);
    expect(topAligned.top).toBe(8);
    expect(topAligned.guides.some(g => g.axis === 'x' && g.kind === 'widget')).toBe(true);

    const bottomAligned = snapWidgetRect(14 + 230 + 12 + 5, 13, 210, 58, frames, [neighbor], 12);
    expect(bottomAligned.top).toBe(12);
  });

  it('supports standalone top-bar modules (score center, cash, power) with horizontal bottom bar docking', () => {
    const frames = computeCanvasFrames(1920, 1080, makeScreen(1920, 1080, 168));
    const cashLeft = CUSTOM_WIDGET_MAP['cash-left'].defaultPlacement;
    const powerRight = CUSTOM_WIDGET_MAP['power-right'].defaultPlacement;
    const scoreCenter = CUSTOM_WIDGET_MAP['match-score-center'].defaultPlacement;

    expect(resolveWidgetRect(scoreCenter, frames).orientation).toBe('horizontal');
    const dockedCash = placeWidgetFromRect(cashLeft, 40, frames.bottomBar.y + 18, frames);
    expect(dockedCash.dock).toBe('bottom-bar');
    expect(resolveWidgetRect(dockedCash, frames).orientation).toBe('horizontal');
    expect(resolveWidgetRect(powerRight, frames).left).toBeGreaterThan(1000);
  });

  it('fits two full 60x48 icon rows in horizontal bottom bar and honors max_items/grid limits', () => {
    const superDef = CUSTOM_WIDGET_MAP['super-bar-left'].defaultPlacement;
    const superMetrics = computeIconGridMetrics({
      orientation: 'horizontal',
      widthPx: superDef.w,
      heightPx: superDef.h,
      playerCount: 1,
      gridRows: superDef.grid_rows
    });
    expect(superMetrics.rows).toBe(2);
    expect(superMetrics.cols).toBe(4);
    expect(superMetrics.capacity).toBe(8);
    expect(superMetrics.effectiveMax).toBe(8);

    // 限制每人最多显示 6 个单位（纵排 2 列 × 6 行 = 12 格容量，被 maxItems 截断到 6）
    const capped = computeIconGridMetrics({
      orientation: 'vertical',
      widthPx: 152,
      heightPx: 560,
      playerCount: 1,
      gridCols: 2,
      maxItems: 6
    });
    expect(capped.cols).toBe(2);
    expect(capped.effectiveMax).toBe(6);

    // 理想尺寸反算：横排 5 列 × 2 行无玩家名头，应正好容纳 5×2 = 10 格
    const ideal = computeIdealGridBoxSize({ orientation: 'horizontal', cols: 5, rows: 2, playerCount: 1 });
    const roundTrip = computeIconGridMetrics({
      orientation: 'horizontal',
      widthPx: ideal.w,
      heightPx: ideal.h,
      playerCount: 1
    });
    expect(roundTrip.cols).toBe(5);
    expect(roundTrip.rows).toBe(2);
  });
});

describe('resolveEffectRuntime', () => {
  const baseControl = {
    enable_unit_effects: true,
    effect_settings: { ...DEFAULT_EFFECT_SETTINGS }
  } as ControlState;

  it('maps subtle, vivid, and off presets to CSS custom properties and flags', () => {
    const subtle = resolveEffectRuntime(baseControl);
    expect(subtle.dynamicEnabled).toBe(true);
    expect(subtle.flipEnabled).toBe(true);
    expect(subtle.flipDurationMs).toBe(260);
    expect((subtle.cssVars as Record<string, string>)['--fx-cnt-inc-scale']).toBe('1.160');

    const vivid = resolveEffectRuntime({
      ...baseControl,
      effect_settings: { ...EFFECT_PRESETS.vivid }
    });
    expect(Number((vivid.cssVars as Record<string, string>)['--fx-cnt-inc-scale'])).toBeGreaterThan(1.2);
    expect(vivid.heroKoMs).toBe(1100);

    const off = resolveEffectRuntime({
      ...baseControl,
      effect_settings: { ...EFFECT_PRESETS.off }
    });
    expect(off.dynamicEnabled).toBe(false);
    expect(off.flipEnabled).toBe(false);
    expect(off.countDeltaEnabled).toBe(false);
    expect(off.queueFinishEnabled).toBe(false);
  });
});
