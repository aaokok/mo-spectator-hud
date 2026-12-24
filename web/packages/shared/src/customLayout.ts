import type {
  CustomLayoutConfig,
  CustomWidgetId,
  CustomWidgetPlacement,
  EffectPresetId,
  HudEffectSettings,
  HudSnapshot,
  PlayerSnapshot,
  ScreenLayout,
  WidgetAnchor,
  WidgetDock
} from './types';

export type CustomWidgetCategory = 'topbar' | 'combat' | 'queue';

export interface CustomWidgetMeta {
  id: CustomWidgetId;
  category: CustomWidgetCategory;
  name: string;
  shortName: string;
  description: string;
  includedInDefault: boolean;
  supportsBottomBar: boolean;
  supportsGameSidebar: boolean;
  defaultVerticalSize: { w: number; h: number };
  defaultHorizontalSize: { w: number; h: number };
  defaultPlacement: CustomWidgetPlacement;
}

export const CUSTOM_WIDGET_CATALOG: readonly CustomWidgetMeta[] = [
  {
    id: 'top-scoreboard',
    category: 'topbar',
    name: '完整总比分表',
    shortName: '总比分',
    description: '一体化顶栏：包含双方选手、资金、电力与中央局分计时',
    includedInDefault: true,
    supportsBottomBar: true,
    supportsGameSidebar: false,
    defaultVerticalSize: { w: 1752, h: 84 },
    defaultHorizontalSize: { w: 1724, h: 84 },
    defaultPlacement: {
      id: 'top-scoreboard',
      anchor: 'top-center',
      dock: 'free',
      x: 0,
      y: 0,
      w: 1752,
      h: 84,
      scale: 1,
      orientation: 'horizontal',
      variant: 'inherit'
    }
  },
  {
    id: 'match-score-center',
    category: 'topbar',
    name: '局分与计时舱',
    shortName: '局分计时',
    description: '独立中央比分模块：赛事标题、左右局分、模式标签与对局计时',
    includedInDefault: false,
    supportsBottomBar: true,
    supportsGameSidebar: false,
    defaultVerticalSize: { w: 320, h: 68 },
    defaultHorizontalSize: { w: 320, h: 68 },
    defaultPlacement: {
      id: 'match-score-center',
      anchor: 'top-center',
      dock: 'free',
      x: 0,
      y: 8,
      w: 320,
      h: 68,
      scale: 1,
      orientation: 'horizontal',
      variant: 'inherit'
    }
  },
  {
    id: 'cash-left',
    category: 'topbar',
    name: '左队资金卡',
    shortName: '左队资金',
    description: '独立左队选手国旗、名称与实时滚动金额（支持竖排/横排）',
    includedInDefault: false,
    supportsBottomBar: true,
    supportsGameSidebar: false,
    defaultVerticalSize: { w: 230, h: 62 },
    defaultHorizontalSize: { w: 320, h: 58 },
    defaultPlacement: {
      id: 'cash-left',
      anchor: 'top-left',
      dock: 'free',
      x: 14,
      y: 8,
      w: 230,
      h: 62,
      scale: 1,
      orientation: 'auto',
      variant: 'inherit'
    }
  },
  {
    id: 'cash-right',
    category: 'topbar',
    name: '右队资金卡',
    shortName: '右队资金',
    description: '独立右队选手国旗、名称与实时滚动金额（支持竖排/横排）',
    includedInDefault: false,
    supportsBottomBar: true,
    supportsGameSidebar: false,
    defaultVerticalSize: { w: 230, h: 62 },
    defaultHorizontalSize: { w: 320, h: 58 },
    defaultPlacement: {
      id: 'cash-right',
      anchor: 'top-right',
      dock: 'free',
      x: 14,
      y: 8,
      w: 230,
      h: 62,
      scale: 1,
      orientation: 'auto',
      variant: 'inherit'
    }
  },
  {
    id: 'power-left',
    category: 'topbar',
    name: '左队电力卡',
    shortName: '左队电力',
    description: '独立左队选手电力产出/消耗监控，含低电红警高亮',
    includedInDefault: false,
    supportsBottomBar: true,
    supportsGameSidebar: false,
    defaultVerticalSize: { w: 210, h: 58 },
    defaultHorizontalSize: { w: 290, h: 54 },
    defaultPlacement: {
      id: 'power-left',
      anchor: 'top-left',
      dock: 'free',
      x: 256,
      y: 8,
      w: 210,
      h: 58,
      scale: 1,
      orientation: 'auto',
      variant: 'inherit'
    }
  },
  {
    id: 'power-right',
    category: 'topbar',
    name: '右队电力卡',
    shortName: '右队电力',
    description: '独立右队选手电力产出/消耗监控，含低电红警高亮',
    includedInDefault: false,
    supportsBottomBar: true,
    supportsGameSidebar: false,
    defaultVerticalSize: { w: 210, h: 58 },
    defaultHorizontalSize: { w: 290, h: 54 },
    defaultPlacement: {
      id: 'power-right',
      anchor: 'top-right',
      dock: 'free',
      x: 256,
      y: 8,
      w: 210,
      h: 58,
      scale: 1,
      orientation: 'auto',
      variant: 'inherit'
    }
  },
  {
    id: 'unit-rail-left',
    category: 'combat',
    name: '左队单位栏',
    shortName: '左单位',
    description: '左队在场单位图标、星级数量、FLIP 换位与英雄特效',
    includedInDefault: true,
    supportsBottomBar: true,
    supportsGameSidebar: false,
    defaultVerticalSize: { w: 152, h: 560 },
    defaultHorizontalSize: { w: 400, h: 118 },
    defaultPlacement: {
      id: 'unit-rail-left',
      anchor: 'top-left',
      dock: 'free',
      x: 14,
      y: 98,
      w: 152,
      h: 560,
      scale: 1,
      orientation: 'auto',
      variant: 'inherit',
      max_items: 0,
      grid_cols: 0,
      grid_rows: 0,
      show_overflow: true
    }
  },
  {
    id: 'unit-rail-right',
    category: 'combat',
    name: '右队单位栏',
    shortName: '右单位',
    description: '右队在场单位图标、星级数量、FLIP 换位与英雄特效',
    includedInDefault: true,
    supportsBottomBar: true,
    supportsGameSidebar: false,
    defaultVerticalSize: { w: 152, h: 560 },
    defaultHorizontalSize: { w: 400, h: 118 },
    defaultPlacement: {
      id: 'unit-rail-right',
      anchor: 'top-right',
      dock: 'free',
      x: 14,
      y: 98,
      w: 152,
      h: 560,
      scale: 1,
      orientation: 'auto',
      variant: 'inherit',
      max_items: 0,
      grid_cols: 0,
      grid_rows: 0,
      show_overflow: true
    }
  },
  {
    id: 'super-bar-left',
    category: 'combat',
    name: '左队支援技能',
    shortName: '左支援',
    description: '左队超武/支援技能充能进度、倒计时与资金/电力告警',
    includedInDefault: true,
    supportsBottomBar: true,
    supportsGameSidebar: false,
    defaultVerticalSize: { w: 152, h: 250 },
    defaultHorizontalSize: { w: 272, h: 118 },
    defaultPlacement: {
      id: 'super-bar-left',
      anchor: 'bottom-left',
      dock: 'bottom-bar',
      x: 14,
      y: 14,
      w: 272,
      h: 118,
      scale: 1,
      orientation: 'auto',
      variant: 'inherit',
      max_items: 0,
      grid_cols: 0,
      grid_rows: 2,
      show_overflow: true
    }
  },
  {
    id: 'super-bar-right',
    category: 'combat',
    name: '右队支援技能',
    shortName: '右支援',
    description: '右队超武/支援技能充能进度、倒计时与资金/电力告警',
    includedInDefault: true,
    supportsBottomBar: true,
    supportsGameSidebar: false,
    defaultVerticalSize: { w: 152, h: 250 },
    defaultHorizontalSize: { w: 272, h: 118 },
    defaultPlacement: {
      id: 'super-bar-right',
      anchor: 'bottom-right',
      dock: 'bottom-bar',
      x: 14,
      y: 14,
      w: 272,
      h: 118,
      scale: 1,
      orientation: 'auto',
      variant: 'inherit',
      max_items: 0,
      grid_cols: 0,
      grid_rows: 2,
      show_overflow: true
    }
  },
  {
    id: 'build-queue',
    category: 'queue',
    name: '生产队列栏',
    shortName: '生产队列',
    description: '6 通道建造队列 + 老兵渗透与 Ares 四阵营偷科技进度',
    includedInDefault: true,
    supportsBottomBar: true,
    supportsGameSidebar: true,
    defaultVerticalSize: { w: 168, h: 890 },
    defaultHorizontalSize: { w: 680, h: 122 },
    defaultPlacement: {
      id: 'build-queue',
      anchor: 'game-sidebar',
      dock: 'game-sidebar',
      x: 0,
      y: 0,
      w: 168,
      h: 890,
      scale: 1,
      orientation: 'auto',
      variant: 'inherit'
    }
  }
];

export const CUSTOM_WIDGET_MAP: Readonly<Record<CustomWidgetId, CustomWidgetMeta>> = Object.fromEntries(
  CUSTOM_WIDGET_CATALOG.map(m => [m.id, m])
) as Record<CustomWidgetId, CustomWidgetMeta>;

export const DEFAULT_EFFECT_SETTINGS: HudEffectSettings = {
  preset: 'subtle',
  hero_glow_intensity: 1.0,
  hero_sheen_period_sec: 6.5,
  hero_ko_ms: 750,
  count_delta_scale: 1.0,
  count_delta_ms: 520,
  flip_enabled: true,
  flip_duration_ms: 260,
  epic_glow_intensity: 1.0,
  queue_finish_enabled: true,
  queue_finish_intensity: 1.0,
  queue_finish_ms: 660
};

export const EFFECT_PRESETS: Readonly<Record<Exclude<EffectPresetId, 'custom'>, HudEffectSettings>> = {
  off: {
    preset: 'off',
    hero_glow_intensity: 0,
    hero_sheen_period_sec: 0,
    hero_ko_ms: 0,
    count_delta_scale: 0,
    count_delta_ms: 520,
    flip_enabled: false,
    flip_duration_ms: 260,
    epic_glow_intensity: 0,
    queue_finish_enabled: false,
    queue_finish_intensity: 0,
    queue_finish_ms: 660
  },
  subtle: { ...DEFAULT_EFFECT_SETTINGS, preset: 'subtle' },
  vivid: {
    preset: 'vivid',
    hero_glow_intensity: 1.65,
    hero_sheen_period_sec: 3.6,
    hero_ko_ms: 1100,
    count_delta_scale: 1.65,
    count_delta_ms: 620,
    flip_enabled: true,
    flip_duration_ms: 320,
    epic_glow_intensity: 1.65,
    queue_finish_enabled: true,
    queue_finish_intensity: 1.55,
    queue_finish_ms: 820
  }
};

export function normalizeEffectSettings(
  settings: Partial<HudEffectSettings> | undefined,
  enableUnitEffects = true
): HudEffectSettings {
  if (!enableUnitEffects) {
    return { ...EFFECT_PRESETS.off };
  }
  const merged = { ...DEFAULT_EFFECT_SETTINGS, ...(settings ?? {}) };
  if (merged.preset === 'off') {
    return { ...EFFECT_PRESETS.off };
  }
  return {
    preset: merged.preset === 'subtle' || merged.preset === 'vivid' || merged.preset === 'custom' ? merged.preset : 'subtle',
    hero_glow_intensity: clampNum(merged.hero_glow_intensity, 0, 2, 1),
    hero_sheen_period_sec: merged.hero_sheen_period_sec <= 0 ? 0 : clampNum(merged.hero_sheen_period_sec, 2, 12, 6.5),
    hero_ko_ms: merged.hero_ko_ms <= 0 ? 0 : Math.round(clampNum(merged.hero_ko_ms, 300, 1500, 750)),
    count_delta_scale: clampNum(merged.count_delta_scale, 0, 2, 1),
    count_delta_ms: Math.round(clampNum(merged.count_delta_ms, 200, 1000, 520)),
    flip_enabled: Boolean(merged.flip_enabled),
    flip_duration_ms: Math.round(clampNum(merged.flip_duration_ms, 100, 600, 260)),
    epic_glow_intensity: clampNum(merged.epic_glow_intensity, 0, 2, 1),
    queue_finish_enabled: Boolean(merged.queue_finish_enabled),
    queue_finish_intensity: clampNum(merged.queue_finish_intensity, 0, 2, 1),
    queue_finish_ms: Math.round(clampNum(merged.queue_finish_ms, 300, 1200, 660))
  };
}

export function createDefaultCustomLayout(baseVariant: 'wing' | 'floating' | 'classic' = 'wing'): CustomLayoutConfig {
  return {
    schema_version: 1,
    base_variant: baseVariant,
    widgets: CUSTOM_WIDGET_CATALOG.filter(m => m.includedInDefault).map(m => ({ ...m.defaultPlacement }))
  };
}

export function normalizeCustomLayout(layout: CustomLayoutConfig | undefined | null): CustomLayoutConfig {
  if (!layout || !Array.isArray(layout.widgets)) {
    return createDefaultCustomLayout();
  }
  const base_variant =
    layout.base_variant === 'floating' || layout.base_variant === 'classic' ? layout.base_variant : 'wing';
  const seen = new Set<CustomWidgetId>();
  const widgets: CustomWidgetPlacement[] = [];
  for (const w of layout.widgets) {
    if (!w || !(w.id in CUSTOM_WIDGET_MAP) || seen.has(w.id)) continue;
    seen.add(w.id);
    const meta = CUSTOM_WIDGET_MAP[w.id];
    const dock: WidgetDock =
      w.anchor === 'game-sidebar'
        ? 'game-sidebar'
        : w.dock === 'bottom-bar' || w.dock === 'game-sidebar'
          ? w.dock
          : 'free';
    const anchor: WidgetAnchor =
      dock === 'game-sidebar'
        ? 'game-sidebar'
        : isValidAnchor(w.anchor)
          ? w.anchor
          : meta.defaultPlacement.anchor;
    widgets.push({
      id: w.id,
      anchor,
      dock,
      x: clampNum(w.x, -1920, 1920, meta.defaultPlacement.x),
      y: clampNum(w.y, -1080, 1080, meta.defaultPlacement.y),
      w: clampNum(w.w, 64, 1920, meta.defaultPlacement.w),
      h: clampNum(w.h, 48, 1080, meta.defaultPlacement.h),
      scale: clampNum(w.scale, 0.6, 1.4, 1),
      orientation: w.orientation === 'vertical' || w.orientation === 'horizontal' ? w.orientation : 'auto',
      variant: w.variant === 'wing' || w.variant === 'floating' || w.variant === 'classic' ? w.variant : 'inherit',
      max_items: Math.round(clampNum(w.max_items ?? 0, 0, 36, 0)),
      grid_cols: Math.round(clampNum(w.grid_cols ?? 0, 0, 12, 0)),
      grid_rows: Math.round(clampNum(w.grid_rows ?? 0, 0, 12, 0)),
      show_overflow: w.show_overflow !== false
    });
  }
  return {
    schema_version: Math.max(1, layout.schema_version || 1),
    base_variant,
    widgets
  };
}

export interface RectBox {
  x: number;
  y: number;
  w: number;
  h: number;
}

export interface CanvasGeometryFrames {
  designW: number;
  designH: number;
  game: RectBox;
  /** 主战场区域（不含右侧原生建造栏） */
  playfield: RectBox;
  /** 右侧原生建造栏区域（小地图下方） */
  sidebar: RectBox;
  /** 右上角小地图安全区 */
  radar: RectBox;
  /** 左上角游戏播报消息安全区 */
  topLeftSafe: RectBox;
  /** 下边栏可放置停靠区（横向铺开空间，自动避开右侧建造栏） */
  bottomBar: RectBox;
}

export interface ResolvedWidgetRect {
  left: number;
  top: number;
  width: number;
  height: number;
  effWidth: number;
  effHeight: number;
  scale: number;
  orientation: 'vertical' | 'horizontal';
  inBottomBar: boolean;
}

function clampNum(v: number, min: number, max: number, fallback: number): number {
  return Number.isFinite(v) ? Math.min(max, Math.max(min, v)) : fallback;
}

function isValidAnchor(a: string): a is WidgetAnchor {
  return (
    a === 'top-left' ||
    a === 'top-center' ||
    a === 'top-right' ||
    a === 'bottom-left' ||
    a === 'bottom-center' ||
    a === 'bottom-right' ||
    a === 'game-sidebar'
  );
}

function fitRect(areaW: number, areaH: number, aspect: number): RectBox {
  let w = areaW;
  let h = w / aspect;
  if (h > areaH) {
    h = areaH;
    w = h * aspect;
  }
  return {
    x: (areaW - w) / 2,
    y: (areaH - h) / 2,
    w,
    h
  };
}

export function resolveEffectiveCanvasDimensions(screen: ScreenLayout | undefined): {
  valid: boolean;
  width: number;
  height: number;
} {
  if (!screen?.valid) return { valid: false, width: 0, height: 0 };
  const validDim = (w: number, h: number) => w >= 640 && h >= 480 && w <= 8192 && h <= 8192;
  if (screen.canvas_verified && validDim(screen.width, screen.height)) {
    return { valid: true, width: screen.width, height: screen.height };
  }
  const vr = screen.view_rect;
  const sr = screen.sidebar_rect;
  const wr = screen.window_rect;
  const ss = screen.sidebar_surface;

  const layoutW =
    sr && sr.length >= 4 && sr[2] > 0
      ? Math.max(vr && vr.length >= 4 ? vr[0] + vr[2] : 0, sr[0] + sr[2])
      : 0;
  const layoutH =
    ss && ss.length >= 2 && ss[1] >= 480 && ss[1] <= 8192
      ? ss[1]
      : sr && sr.length >= 4 && sr[3] > 0
        ? sr[1] + sr[3]
        : 0;

  const winW = wr && wr.length >= 4 ? wr[2] : 0;
  const winH = wr && wr.length >= 4 ? wr[3] : 0;

  if (validDim(layoutW, layoutH)) {
    if (validDim(winW, winH) && Math.abs(winW - layoutW) <= 8 && Math.abs(winH - layoutH) <= 8) {
      return { valid: true, width: winW, height: winH };
    }
    if (
      !validDim(screen.width, screen.height) ||
      Math.abs(screen.width - layoutW) > 8 ||
      Math.abs(screen.height - layoutH) > 8
    ) {
      return { valid: true, width: layoutW, height: layoutH };
    }
  }
  if (validDim(winW, winH)) return { valid: true, width: winW, height: winH };
  if (validDim(screen.width, screen.height)) return { valid: true, width: screen.width, height: screen.height };
  return { valid: false, width: 0, height: 0 };
}

/**
 * 统一推导游戏画布、主战场、原版右侧建造栏、小地图与下边栏停靠区矩形。
 * 同时供真实浮层渲染与控制台可视化编辑器复用，确保像素级一致。
 */
export function computeCanvasFrames(
  designW: number,
  designH: number,
  screen?: ScreenLayout
): CanvasGeometryFrames {
  const canvas = resolveEffectiveCanvasDimensions(screen);
  const hasGeom = canvas.valid;
  const aspect = hasGeom ? canvas.width / canvas.height : 16 / 9;
  const game = fitRect(designW, designH, aspect);

  let viewLeft = game.x;
  let viewW = game.w - Math.round(game.w * 0.0875);
  let qLeft = game.x + viewW;
  let qTop = game.y + 164;
  let qW = game.w - viewW;
  let qH = Math.max(100, game.h - 182);
  let radar: RectBox = { x: qLeft, y: game.y, w: qW, h: 158 };

  if (hasGeom && screen) {
    const k = game.w / canvas.width;
    const vr = screen.view_rect;
    const sr = screen.sidebar_rect;
    const rr = screen.radar_rect;

    viewLeft = game.x + (vr?.[0] ?? 0) * k;
    viewW = vr && vr[2] > 0 ? vr[2] * k : game.w - 168 * k;

    const rawSideX = sr && sr[2] > 0 ? sr[0] : canvas.width - 168;
    const rawSideW = sr && sr[2] > 0 ? sr[2] : 168;
    const rawSideY = sr && sr[1] > 0 ? sr[1] : 158;
    const radarBottom = rr && rr[3] > 0 ? rr[1] + rr[3] : 0;
    const safeTopGamePx = Math.max(rawSideY, radarBottom, 158);

    qLeft = game.x + rawSideX * k;
    qW = rawSideW * k;
    qTop = game.y + safeTopGamePx * k + 6;
    qH = Math.max(100, game.y + game.h - qTop - 16);

    radar =
      rr && rr[2] > 0 && rr[3] > 0
        ? { x: game.x + rr[0] * k, y: game.y + rr[1] * k, w: rr[2] * k, h: rr[3] * k }
        : { x: qLeft, y: game.y, w: qW, h: safeTopGamePx * k };
  }

  const playfield: RectBox = { x: viewLeft, y: game.y, w: Math.max(320, viewW), h: game.h };
  const sidebar: RectBox = { x: qLeft, y: qTop, w: Math.max(80, qW), h: Math.max(100, qH) };
  const topLeftSafeW = Math.min(Math.max(240, Math.round(playfield.w * 0.24)), 520);
  const topLeftSafe: RectBox = { x: playfield.x + 8, y: playfield.y + 8, w: topLeftSafeW, h: 88 };
  const bottomBarH = Math.min(148, Math.max(122, Math.round(game.h * 0.132)));
  const bottomBar: RectBox = {
    x: playfield.x + 12,
    y: playfield.y + playfield.h - bottomBarH - 8,
    w: Math.max(280, playfield.w - 24),
    h: bottomBarH
  };

  return { designW, designH, game, playfield, sidebar, radar, topLeftSafe, bottomBar };
}

export function resolveEffectiveOrientation(w: CustomWidgetPlacement): 'vertical' | 'horizontal' {
  if (w.id === 'top-scoreboard' || w.id === 'match-score-center') return 'horizontal';
  if (w.orientation === 'vertical' || w.orientation === 'horizontal') return w.orientation;
  return w.dock === 'bottom-bar' ? 'horizontal' : 'vertical';
}

export function isIconGridWidget(id: CustomWidgetId): boolean {
  return (
    id === 'unit-rail-left' ||
    id === 'unit-rail-right' ||
    id === 'super-bar-left' ||
    id === 'super-bar-right'
  );
}

export interface IconGridMetrics {
  cols: number;
  rows: number;
  fitCols: number;
  fitRows: number;
  capacity: number;
  effectiveMax: number;
}

/**
 * 单位栏与支援技能栏共用的 60×48 网格容量计算器（Overlay 渲染核与编辑器属性面板同源）：
 * - 横排/底栏模式不显示玩家名头行，保留 16px 垂直内边距与颜色底条，118px 高度恰好完整排 2 行（100 + 16 = 116px）。
 * - 竖排侧栏模式保留玩家名头行（~36px）。
 */
export function computeIconGridMetrics(params: {
  orientation: 'vertical' | 'horizontal';
  widthPx: number;
  heightPx: number;
  playerCount: number;
  gridCols?: number;
  gridRows?: number;
  maxItems?: number;
  defaultMaxCap?: number;
}): IconGridMetrics {
  const n = Math.max(1, params.playerCount);
  const isHoriz = params.orientation === 'horizontal';
  const tileW = 60;
  const tileH = 48;
  const gap = 4;
  const cardGapH = 8;
  const cardGapW = 6;
  const cardPadX = 14;
  // 横排底栏不显示玩家名头行，仅留顶底内边距 + 4px 选手颜色底条（共 16px）
  const cardChromeY = isHoriz ? 16 : 36;

  const perCardW = isHoriz
    ? Math.max(76, Math.floor((params.widthPx - (n - 1) * cardGapW) / n))
    : params.widthPx;
  const perCardH = isHoriz
    ? params.heightPx
    : Math.max(84, Math.floor((params.heightPx - (n - 1) * cardGapH) / n));

  const fitCols = Math.max(1, Math.floor((perCardW - cardPadX + gap) / (tileW + gap)));
  const fitRows = Math.max(1, Math.floor((perCardH - cardChromeY + gap) / (tileH + gap)));

  const reqCols = Math.round(params.gridCols ?? 0);
  const reqRows = Math.round(params.gridRows ?? 0);

  const cols = reqCols > 0 ? Math.max(1, Math.min(reqCols, fitCols)) : fitCols;
  const rows = reqRows > 0 ? Math.max(1, Math.min(reqRows, fitRows)) : fitRows;

  const rawCapacity = Math.max(1, cols * rows);
  const reqMax = Math.round(params.maxItems ?? 0);
  const autoCap = params.defaultMaxCap ?? 36;
  const effectiveMax = reqMax > 0 ? Math.max(1, Math.min(rawCapacity, reqMax)) : Math.min(rawCapacity, autoCap);

  return { cols, rows, fitCols, fitRows, capacity: rawCapacity, effectiveMax };
}

/**
 * 按目标列数/行数反算 60×48 像素精准贴合的容器宽高（用于编辑器一键适配与底栏双行预设）。
 */
export function computeIdealGridBoxSize(params: {
  orientation: 'vertical' | 'horizontal';
  cols: number;
  rows: number;
  playerCount: number;
}): { w: number; h: number } {
  const n = Math.max(1, params.playerCount);
  const cols = Math.max(1, Math.min(12, Math.round(params.cols)));
  const rows = Math.max(1, Math.min(12, Math.round(params.rows)));
  const isHoriz = params.orientation === 'horizontal';

  const cardW = cols * 60 + (cols - 1) * 4 + 18;
  const cardChromeY = isHoriz ? 16 : 38;
  const cardH = rows * 48 + (rows - 1) * 4 + cardChromeY;

  if (isHoriz) {
    return {
      w: Math.min(1752, cardW * n + (n - 1) * 6),
      h: Math.min(920, cardH)
    };
  }
  return {
    w: Math.min(1752, cardW),
    h: Math.min(920, cardH * n + (n - 1) * 8)
  };
}

export function resolveWidgetRect(
  widget: CustomWidgetPlacement,
  frames: CanvasGeometryFrames
): ResolvedWidgetRect {
  const orientation = resolveEffectiveOrientation(widget);
  const meta = CUSTOM_WIDGET_MAP[widget.id];

  // 贴合游戏右侧原生侧边栏模式（自动随 720p/1080p/2K/4:3 精确对齐小地图下方）
  if (widget.anchor === 'game-sidebar' || widget.dock === 'game-sidebar') {
    const sb = frames.sidebar;
    return {
      left: sb.x,
      top: sb.y,
      width: sb.w,
      height: sb.h,
      effWidth: sb.w,
      effHeight: sb.h,
      scale: 1,
      orientation: 'vertical',
      inBottomBar: false
    };
  }

  const scale = clampNum(widget.scale, 0.6, 1.4, 1);
  const pf = frames.playfield;

  // 顶部总比分表宽度自动适配当前主战场宽度（避免窄屏溢出、宽屏过窄）
  let baseW = widget.w || (orientation === 'horizontal' ? meta.defaultHorizontalSize.w : meta.defaultVerticalSize.w);
  let baseH = widget.h || (orientation === 'horizontal' ? meta.defaultHorizontalSize.h : meta.defaultVerticalSize.h);
  if (widget.id === 'top-scoreboard') {
    baseW = Math.min(baseW, Math.max(640, pf.w));
  }

  const effW = Math.min(frames.designW, baseW * scale);
  const effH = Math.min(frames.designH, baseH * scale);

  let left = pf.x + widget.x;
  let top = pf.y + widget.y;

  switch (widget.anchor) {
    case 'top-left':
      left = pf.x + widget.x;
      top = pf.y + widget.y;
      break;
    case 'top-center':
      left = pf.x + (pf.w - effW) / 2 + widget.x;
      top = pf.y + widget.y;
      break;
    case 'top-right':
      left = pf.x + pf.w - effW - widget.x;
      top = pf.y + widget.y;
      break;
    case 'bottom-left':
      left = pf.x + widget.x;
      top = pf.y + pf.h - effH - widget.y;
      break;
    case 'bottom-center':
      left = pf.x + (pf.w - effW) / 2 + widget.x;
      top = pf.y + pf.h - effH - widget.y;
      break;
    case 'bottom-right':
      left = pf.x + pf.w - effW - widget.x;
      top = pf.y + pf.h - effH - widget.y;
      break;
  }

  // 兜底边界夹紧，确保极小窗口下组件绝不飞出画面
  left = Math.round(clampNum(left, 0, Math.max(0, frames.designW - effW), 0));
  top = Math.round(clampNum(top, 0, Math.max(0, frames.designH - effH), 0));

  return {
    left,
    top,
    width: Math.round(effW / scale),
    height: Math.round(effH / scale),
    effWidth: Math.round(effW),
    effHeight: Math.round(effH),
    scale,
    orientation,
    inBottomBar: widget.dock === 'bottom-bar'
  };
}

/**
 * 编辑器拖拽落点反算：根据组件当前左上角位置自动决定是否停靠下边栏 / 原生侧栏，并计算最自然锚点与偏移。
 */
export function placeWidgetFromRect(
  widget: CustomWidgetPlacement,
  left: number,
  top: number,
  frames: CanvasGeometryFrames,
  options?: { preserveAnchor?: boolean }
): CustomWidgetPlacement {
  const meta = CUSTOM_WIDGET_MAP[widget.id];
  const pf = frames.playfield;
  const bb = frames.bottomBar;
  const scale = clampNum(widget.scale, 0.6, 1.4, 1);

  const curOrientation = resolveEffectiveOrientation(widget);
  const curW = (widget.w || (curOrientation === 'horizontal' ? meta.defaultHorizontalSize.w : meta.defaultVerticalSize.w)) * scale;
  const curH = (widget.h || (curOrientation === 'horizontal' ? meta.defaultHorizontalSize.h : meta.defaultVerticalSize.h)) * scale;
  const cx = left + curW / 2;
  const cy = top + curH / 2;

  // 1) 生产队列拖入右侧原生侧边栏区 -> 自动吸附贴合原生侧栏
  if (meta.supportsGameSidebar && cx >= frames.sidebar.x - 16 && cy >= frames.sidebar.y - 40) {
    return {
      ...widget,
      dock: 'game-sidebar',
      anchor: 'game-sidebar',
      x: 0,
      y: 0,
      w: meta.defaultVerticalSize.w,
      h: meta.defaultVerticalSize.h
    };
  }

  // 2) 拖入下边栏可放置区 -> 自动切到下边栏停靠 + 切换为横向参考尺寸（保持 auto 自动横排）
  const enterBottomBar =
    meta.supportsBottomBar && cy >= bb.y - 8 && cx >= pf.x && cx <= pf.x + pf.w + 24;

  let nextDock: WidgetDock = enterBottomBar ? 'bottom-bar' : 'free';
  let nextW = widget.w;
  let nextH = widget.h;
  let nextGridCols = widget.grid_cols ?? 0;
  let nextGridRows = widget.grid_rows ?? 0;

  if (nextDock === 'bottom-bar' && widget.dock !== 'bottom-bar') {
    nextW = meta.defaultHorizontalSize.w;
    nextH = meta.defaultHorizontalSize.h;
    if (isIconGridWidget(widget.id)) {
      nextGridCols = 0;
      nextGridRows = 2;
    }
  } else if (nextDock === 'free' && widget.dock !== 'free') {
    nextW = meta.defaultVerticalSize.w;
    nextH = meta.defaultVerticalSize.h;
    if (isIconGridWidget(widget.id)) {
      nextGridCols = 0;
      nextGridRows = 0;
    }
  }

  const effW = Math.min(frames.designW, nextW * scale);
  const effH = Math.min(frames.designH, nextH * scale);

  // 若刚切入/切出下边栏导致尺寸变化，以中心点平滑对齐避免跳动
  let targetLeft = left;
  let targetTop = top;
  if (nextW !== widget.w || nextH !== widget.h) {
    targetLeft = cx - effW / 2;
    targetTop = nextDock === 'bottom-bar' ? bb.y + (bb.h - effH) / 2 : cy - effH / 2;
  }
  if (nextDock === 'bottom-bar') {
    // 在下边栏中默认贴齐底部安全区垂直居中，允许左右自由摆放
    targetTop = clampNum(targetTop, bb.y, bb.y + Math.max(0, bb.h - effH), bb.y);
    targetLeft = clampNum(targetLeft, bb.x, bb.x + Math.max(0, bb.w - effW), bb.x);
  } else {
    targetLeft = clampNum(targetLeft, 0, Math.max(0, frames.designW - effW), 0);
    targetTop = clampNum(targetTop, 0, Math.max(0, frames.designH - effH), 0);
  }

  const nextCx = targetLeft + effW / 2;
  const nextCy = targetTop + effH / 2;

  let anchor: WidgetAnchor = widget.anchor;
  if (!options?.preserveAnchor || anchor === 'game-sidebar' || nextDock !== widget.dock) {
    const relX = (nextCx - pf.x) / Math.max(1, pf.w);
    const vPart: 'top' | 'bottom' = nextDock === 'bottom-bar' || nextCy >= pf.y + pf.h * 0.58 ? 'bottom' : 'top';
    let hPart: 'left' | 'center' | 'right';
    if (widget.id === 'top-scoreboard' && Math.abs(relX - 0.5) < 0.25) {
      hPart = 'center';
    } else if (relX < 0.34) {
      hPart = 'left';
    } else if (relX > 0.66) {
      hPart = 'right';
    } else {
      hPart = 'center';
    }
    anchor = `${vPart}-${hPart}`;
  }

  const { x, y } = rectToAnchorOffset(targetLeft, targetTop, effW, effH, anchor, pf);
  return {
    ...widget,
    dock: nextDock,
    anchor,
    x: Math.round(x),
    y: Math.round(y),
    w: Math.round(nextW),
    h: Math.round(nextH),
    grid_cols: nextGridCols,
    grid_rows: nextGridRows
  };
}

export interface SnapGuide {
  axis: 'x' | 'y';
  /** 1920×1080 虚拟坐标系下的参考线位置 */
  pos: number;
  kind: 'center' | 'edge' | 'widget';
  label?: string;
}

export interface SnapTargetRect {
  id: CustomWidgetId;
  left: number;
  top: number;
  effWidth: number;
  effHeight: number;
}

export interface SnapResult {
  left: number;
  top: number;
  guides: SnapGuide[];
}

/**
 * 磁性小吸附引擎：
 * 在拖拽过程中检测画布中线、主战场边距、下边栏边界、小地图/播报区边缘以及相邻组件边缘/中线，
 * 距离小于 threshold 时产生轻微磁吸并返回精确的对齐参考线。
 */
export function snapWidgetRect(
  rawLeft: number,
  rawTop: number,
  effW: number,
  effH: number,
  frames: CanvasGeometryFrames,
  otherRects: readonly SnapTargetRect[],
  threshold = 12
): SnapResult {
  const pf = frames.playfield;
  const bb = frames.bottomBar;
  const gap = 12;

  interface Candidate {
    snapValue: number; // 目标 left 或 top
    guidePos: number;
    dist: number;
    kind: SnapGuide['kind'];
    label?: string;
  }

  const xCands: Candidate[] = [];
  const yCands: Candidate[] = [];

  const pushX = (snapLeft: number, guidePos: number, kind: SnapGuide['kind'], label?: string) => {
    const dist = Math.abs(rawLeft - snapLeft);
    if (dist <= threshold) xCands.push({ snapValue: snapLeft, guidePos, dist, kind, label });
  };
  const pushY = (snapTop: number, guidePos: number, kind: SnapGuide['kind'], label?: string) => {
    const dist = Math.abs(rawTop - snapTop);
    if (dist <= threshold) yCands.push({ snapValue: snapTop, guidePos, dist, kind, label });
  };

  // 1) 主战场与下边栏特殊点位（边距、中轴线、安全区边缘）
  const pfCenterX = pf.x + pf.w / 2;
  const pfCenterY = pf.y + pf.h / 2;
  pushX(pfCenterX - effW / 2, pfCenterX, 'center', '战场中线');
  pushX(pf.x + 14, pf.x + 14, 'edge', '左边距');
  pushX(pf.x, pf.x, 'edge', '左边缘');
  pushX(pf.x + pf.w - 14 - effW, pf.x + pf.w - 14, 'edge', '右边距');
  pushX(pf.x + pf.w - effW, pf.x + pf.w, 'edge', '侧栏左缘');
  pushX(frames.topLeftSafe.x + frames.topLeftSafe.w + 8, frames.topLeftSafe.x + frames.topLeftSafe.w + 8, 'edge', '播报区右缘');
  pushX(bb.x, bb.x, 'edge', '下边栏左缘');
  pushX(bb.x + bb.w / 2 - effW / 2, bb.x + bb.w / 2, 'center', '下边栏中线');
  pushX(bb.x + bb.w - effW, bb.x + bb.w, 'edge', '下边栏右缘');

  pushY(pf.y, pf.y, 'edge', '顶边缘');
  pushY(pf.y + 8, pf.y + 8, 'edge', '顶边距');
  pushY(pfCenterY - effH / 2, pfCenterY, 'center', '垂直中线');
  pushY(pf.y + pf.h - 14 - effH, pf.y + pf.h - 14, 'edge', '底边距');
  pushY(bb.y, bb.y, 'edge', '下边栏顶缘');
  pushY(bb.y + (bb.h - effH) / 2, bb.y + bb.h / 2, 'center', '下边栏居中');
  pushY(bb.y + bb.h - effH, bb.y + bb.h, 'edge', '下边栏底缘');
  pushY(frames.sidebar.y, frames.sidebar.y, 'edge', '小地图下缘');

  // 2) 与其他已摆放组件的对齐（同边对齐、中心对齐、标准间距 12px 贴靠）
  for (const o of otherRects) {
    const oRight = o.left + o.effWidth;
    const oBottom = o.top + o.effHeight;
    const oCx = o.left + o.effWidth / 2;
    const oCy = o.top + o.effHeight / 2;

    pushX(o.left, o.left, 'widget', '左对齐');
    pushX(oRight - effW, oRight, 'widget', '右对齐');
    pushX(oCx - effW / 2, oCx, 'widget', '水平居中');
    pushX(oRight + gap, oRight + gap, 'widget', '间距贴靠');
    pushX(o.left - gap - effW, o.left - gap, 'widget', '间距贴靠');

    pushY(o.top, o.top, 'widget', '顶对齐');
    pushY(oBottom - effH, oBottom, 'widget', '底对齐');
    pushY(oCy - effH / 2, oCy, 'widget', '垂直居中');
    pushY(oBottom + gap, oBottom + gap, 'widget', '间距贴靠');
    pushY(o.top - gap - effH, o.top - gap, 'widget', '间距贴靠');
  }

  const pickBest = (list: Candidate[]) => {
    if (list.length === 0) return null;
    list.sort((a, b) => a.dist - b.dist);
    return list[0];
  };

  const bestX = pickBest(xCands);
  const bestY = pickBest(yCands);
  const guides: SnapGuide[] = [];
  if (bestX) guides.push({ axis: 'x', pos: bestX.guidePos, kind: bestX.kind, label: bestX.label });
  if (bestY) guides.push({ axis: 'y', pos: bestY.guidePos, kind: bestY.kind, label: bestY.label });

  return {
    left: bestX ? bestX.snapValue : rawLeft,
    top: bestY ? bestY.snapValue : rawTop,
    guides
  };
}

export function rectToAnchorOffset(
  left: number,
  top: number,
  effW: number,
  effH: number,
  anchor: WidgetAnchor,
  pf: RectBox
): { x: number; y: number } {
  switch (anchor) {
    case 'top-left':
      return { x: left - pf.x, y: top - pf.y };
    case 'top-center':
      return { x: left - (pf.x + (pf.w - effW) / 2), y: top - pf.y };
    case 'top-right':
      return { x: pf.x + pf.w - effW - left, y: top - pf.y };
    case 'bottom-left':
      return { x: left - pf.x, y: pf.y + pf.h - effH - top };
    case 'bottom-center':
      return { x: left - (pf.x + (pf.w - effW) / 2), y: pf.y + pf.h - effH - top };
    case 'bottom-right':
      return { x: pf.x + pf.w - effW - left, y: pf.y + pf.h - effH - top };
    default:
      return { x: 0, y: 0 };
  }
}

/**
 * 供可视化布局编辑器使用的本地模拟快照（支持 1v1 / 2v2 / 3v3 与特效演示触发，零后端依赖）。
 */
export function createEditorDemoSnapshot(
  perTeam: 1 | 2 | 3,
  variant: {
    frame?: number;
    countDeltaPulse?: number;
    swapUnits?: boolean;
    killHero?: boolean;
    queueFinishTick?: number;
  } = {}
): HudSnapshot {
  const frame = variant.frame ?? 1200;
  const delta = variant.countDeltaPulse ?? 0;
  const swap = Boolean(variant.swapUnits);
  const killHero = Boolean(variant.killHero);
  const qPct = variant.queueFinishTick ? 100 : 68;

  const rosterTemplates: Array<{
    name: string;
    country: string;
    faction: string;
    side: number;
    color: [number, number, number];
    heroId: string;
    units: Array<{ id: string; count: number }>;
    supers: Array<{ id: string; pct: number; ready: boolean; left: number; drain?: number }>;
    queues: PlayerSnapshot['queues'];
  }> = [
    {
      name: 'Alpha (盟军)',
      country: 'Americans',
      faction: 'Allies',
      side: 0,
      color: [56, 189, 248],
      heroId: 'TANY',
      units: [
        { id: 'TANY', count: 1 },
        { id: 'MTNK', count: Math.max(1, 12 + delta) },
        { id: 'SREF', count: Math.max(1, 8 - delta) },
        { id: 'ORCA', count: 6 },
        { id: 'GI', count: 14 },
        { id: 'CHPR', count: 4 },
        { id: 'FV', count: 5 },
        { id: 'GGI', count: 7 },
        { id: 'HARV', count: 3 },
        { id: 'CMIN', count: 2 }
      ],
      supers: [
        { id: 'ChronoSphereSpecial', pct: 100, ready: true, left: 0 },
        { id: 'WeatherStormSpecial', pct: 74, ready: false, left: 6800 },
        { id: 'AirStrikeSpecial', pct: 100, ready: true, left: 0, drain: 2 },
        { id: 'SpyPlaneSpecial', pct: 46, ready: false, left: 2400 },
        { id: 'ForceShieldSpecial', pct: 91, ready: false, left: 900 },
        { id: 'ParaDropSpecial', pct: 100, ready: true, left: 0 }
      ],
      queues: {
        building: { id: 'GAPOWR', pct: qPct, suspended: false, next: ['GAPILL'] },
        defense: { id: 'NASAM', pct: 42, suspended: false, next: [] },
        infantry: { id: 'GI', pct: 84, suspended: false, next: ['GGI'] },
        vehicle: { id: 'MTNK', pct: qPct, suspended: false, next: ['SREF', 'MTNK'] },
        navy: { id: '', pct: 0, suspended: false, next: [] },
        aircraft: { id: 'ORCA', pct: 55, suspended: false, next: [] }
      }
    },
    {
      name: 'Valkyrie (焚风)',
      country: 'LastBastion',
      faction: 'Foehn',
      side: 3,
      color: [52, 211, 153],
      heroId: 'YUNRU',
      units: [
        { id: 'YUNRU', count: 1 },
        { id: 'ARCH', count: 9 },
        { id: 'CYCL', count: 5 },
        { id: 'ROBO', count: 7 },
        { id: 'ZEP', count: 2 }
      ],
      supers: [
        { id: 'TempestSpecial', pct: 88, ready: false, left: 2100 },
        { id: 'NanoHealSpecial', pct: 100, ready: true, left: 0 }
      ],
      queues: {
        building: { id: 'FAPOWR', pct: 52, suspended: false, next: [] },
        defense: { id: '', pct: 0, suspended: false, next: [] },
        infantry: { id: 'KNIGHT', pct: 64, suspended: false, next: [] },
        vehicle: { id: 'ARCH', pct: 77, suspended: false, next: [] },
        navy: { id: '', pct: 0, suspended: false, next: [] },
        aircraft: { id: '', pct: 0, suspended: false, next: [] }
      }
    },
    {
      name: 'Orion (欧洲)',
      country: 'Alliance',
      faction: 'Allies',
      side: 0,
      color: [129, 140, 248],
      heroId: 'SIEG',
      units: [
        { id: 'SIEG', count: 1 },
        { id: 'MIRAGE', count: 8 },
        { id: 'THOR', count: 4 }
      ],
      supers: [{ id: 'ForceShieldSpecial', pct: 61, ready: false, left: 4200 }],
      queues: {
        building: { id: '', pct: 0, suspended: false, next: [] },
        defense: { id: '', pct: 0, suspended: false, next: [] },
        infantry: { id: '', pct: 0, suspended: false, next: [] },
        vehicle: { id: 'MIRAGE', pct: 48, suspended: false, next: [] },
        navy: { id: '', pct: 0, suspended: false, next: [] },
        aircraft: { id: '', pct: 0, suspended: false, next: [] }
      }
    },
    {
      name: 'Kirov (苏联)',
      country: 'Russians',
      faction: 'Soviet',
      side: 1,
      color: [248, 113, 113],
      heroId: 'BORIS',
      units: [
        { id: 'BORIS', count: 1 },
        { id: 'APOC', count: Math.max(1, 5 + delta) },
        { id: 'HTNK', count: Math.max(1, 11 - delta) },
        { id: 'ZEP', count: 3 },
        { id: 'E2', count: 16 },
        { id: 'FLAKT', count: 7 },
        { id: 'V3', count: 4 },
        { id: 'DESO', count: 5 },
        { id: 'TTNK', count: 6 },
        { id: 'SMIN', count: 3 }
      ],
      supers: [
        { id: 'IronCurtainSpecial', pct: 100, ready: true, left: 0 },
        { id: 'NukeSpecial', pct: 82, ready: false, left: 4100 },
        { id: 'OrbitalDropSpecial', pct: 55, ready: false, left: 3200 },
        { id: 'TerrorDropSpecial', pct: 100, ready: true, left: 0 },
        { id: 'EMPulseSpecial', pct: 68, ready: false, left: 2900 },
        { id: 'TankDropSpecial', pct: 100, ready: true, left: 0 }
      ],
      queues: {
        building: { id: 'NAPOWR', pct: 61, suspended: false, next: [] },
        defense: { id: 'TESLA', pct: qPct, suspended: false, next: [] },
        infantry: { id: 'E2', pct: 90, suspended: false, next: [] },
        vehicle: { id: 'APOC', pct: qPct, suspended: false, next: ['HTNK'] },
        navy: { id: '', pct: 0, suspended: false, next: [] },
        aircraft: { id: 'ZEP', pct: 34, suspended: false, next: [] }
      }
    },
    {
      name: 'Libra (厄普西隆)',
      country: 'PsiCorps',
      faction: 'Epsilon',
      side: 2,
      color: [192, 132, 252],
      heroId: 'LIBRA',
      units: [
        { id: 'LIBRA', count: 1 },
        { id: 'LIBRC', count: 2 },
        { id: 'YTNK', count: 10 },
        { id: 'MAGN', count: 4 }
      ],
      supers: [
        { id: 'PsychicDominatorSpecial', pct: 92, ready: false, left: 1600 },
        { id: 'GeneticMutatorSpecial', pct: 100, ready: true, left: 0 }
      ],
      queues: {
        building: { id: '', pct: 0, suspended: false, next: [] },
        defense: { id: '', pct: 0, suspended: false, next: [] },
        infantry: { id: 'INIT', pct: 45, suspended: false, next: [] },
        vehicle: { id: 'YTNK', pct: 70, suspended: false, next: [] },
        navy: { id: '', pct: 0, suspended: false, next: [] },
        aircraft: { id: '', pct: 0, suspended: false, next: [] }
      }
    },
    {
      name: 'Scorpion (拉丁)',
      country: 'Confederation',
      faction: 'Soviet',
      side: 1,
      color: [251, 191, 36],
      heroId: 'MORALES',
      units: [
        { id: 'MORALES', count: 1 },
        { id: 'HTNK', count: 9 },
        { id: 'V3', count: 4 }
      ],
      supers: [{ id: 'SmokeScreenSpecial', pct: 100, ready: true, left: 0 }],
      queues: {
        building: { id: '', pct: 0, suspended: false, next: [] },
        defense: { id: '', pct: 0, suspended: false, next: [] },
        infantry: { id: '', pct: 0, suspended: false, next: [] },
        vehicle: { id: 'V3', pct: 58, suspended: false, next: [] },
        navy: { id: '', pct: 0, suspended: false, next: [] },
        aircraft: { id: '', pct: 0, suspended: false, next: [] }
      }
    }
  ];

  const leftTemplates = rosterTemplates.slice(0, perTeam);
  const rightTemplates = rosterTemplates.slice(3, 3 + perTeam);
  const selected = [...leftTemplates.map((t, i) => ({ t, team: 1, idx: i })), ...rightTemplates.map((t, i) => ({ t, team: 2, idx: perTeam + i }))];

  const players: PlayerSnapshot[] = selected.map(({ t, team, idx }) => {
    let unitList = t.units.map(u => ({
      id: u.id,
      count: u.count,
      hp: 400,
      maxhp: 400,
      veterancy: u.id === t.heroId ? 2 : 0
    }));
    if (killHero && idx === 0) {
      unitList = unitList.filter(u => u.id !== t.heroId);
    }
    if (swap && unitList.length >= 3) {
      // 调换第 2 与第 3 个单位数量，触发真实 FLIP 换位动画
      const a = unitList[1];
      const b = unitList[2];
      unitList[1] = { ...a, count: b.count + 4 };
      unitList[2] = { ...b, count: Math.max(1, a.count - 4) };
    }

    return {
      slot: idx,
      index: idx,
      name: t.name,
      uiname: t.name,
      faction: t.faction,
      country: t.country,
      side: t.side,
      ai_diff: -1,
      color: t.color,
      team,
      allies_mask: 0,
      human: true,
      in_control: true,
      is_observer_house: false,
      cash: 6850 + idx * 950,
      spent: 24500,
      harvested: 31200,
      stolen: 0,
      storage: 0,
      power: [450, 320, 130],
      kills: 42,
      kills_units: 36,
      kills_buildings: 6,
      lost: 18,
      lost_units: 16,
      lost_buildings: 2,
      score: 1200,
      spawn: idx + 1,
      flags: { win: 0, lose: 0, defeated: 0, gameover: 0, resigned: 0, gaveup: 0, lostconn: 0 },
      infiltration: {
        side0: 0,
        side1: 0,
        side2: 0,
        barracks: idx === 0 ? 1 : 0,
        war_factory: idx === perTeam ? 1 : 0,
        stolen_tech: idx === 0 ? 0b00000101 : 0b00010000,
        stolen_tech_ok: true
      },
      supers: t.supers.map(sw => ({
        id: sw.id,
        pct: sw.pct,
        ready: sw.ready,
        suspended: false,
        total: 10000,
        left: sw.left,
        remaining_sec: sw.left > 0 ? Math.round(sw.left * 0.016) : 0,
        drain: sw.drain ?? 0,
        drain_total: 0,
        manual: false,
        hidden: false
      })),
      queues: t.queues,
      unit_types: unitList
    };
  });

  return {
    schema: 2,
    ok: true,
    pid: 99999,
    ts: Date.now() / 1000,
    phase: 'match',
    client_running: true,
    frame,
    match_id: `editor-demo-${perTeam}v${perTeam}`,
    elapsed_sec: 486,
    paused: false,
    menu_open: false,
    menu: { dialogs: 0, owner_draw: 0 },
    game_mode: 3,
    players_in_session: players.length,
    players_max: 8,
    out_of_sync: false,
    map: '编辑画布模拟对局',
    map_uiname: '编辑画布模拟对局',
    map_file: 'editor_demo.map',
    session_file: '',
    options: { money: 10000, speed: 5, ai: 0, ai_diff: 1, shortgame: 1, stolen_tech: true },
    observer: { is_observer: true, observer_mode: 1 },
    uagg_dropped: 0,
    uagg_skipped: 0,
    screen: {
      valid: true,
      width: 1920,
      height: 1080,
      windowed: true,
      canvas_verified: true,
      sidebar_side: 1,
      view_rect: [0, 0, 1752, 1080],
      sidebar_rect: [1752, 158, 168, 922],
      window_rect: [0, 0, 1920, 1080],
      sidebar_surface: [168, 1080],
      radar_rect: [1752, 0, 168, 158],
      radar_view_rect: [1756, 4, 160, 150],
      radar_scale: 1
    },
    node_names: players.map(p => p.name),
    players
  };
}
