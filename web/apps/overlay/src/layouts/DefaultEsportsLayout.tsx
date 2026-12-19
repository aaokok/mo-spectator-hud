import React from 'react';
import type { ControlState, HudSnapshot, MatchViewModel, SuperCatalog, UnitCatalog } from '@mo-hud/shared';
import type { DyingHeroEntry, UnitDeltaMark } from '../store/useOverlayStore';
import { TopBar, type HudThemeVariant } from '../widgets/TopBar';
import { UnitRail } from '../widgets/UnitRail';
import { BuildQueueColumn } from '../widgets/BuildQueueColumn';

export interface HudLayoutProps {
  snapshot: HudSnapshot;
  model: MatchViewModel;
  control: ControlState;
  unitCatalog: UnitCatalog | null;
  superCatalog: SuperCatalog | null;
  unitDeltas: Record<string, UnitDeltaMark>;
  dyingHeroes: Record<string, DyingHeroEntry>;
  finishedQueues: Record<string, number>;
  designW: number;
  designH: number;
  localWindow?: boolean;
}

export interface HudLayoutDefinition {
  id: string;
  name: string;
  description: string;
  variant: HudThemeVariant;
  Component: React.FC<HudLayoutProps>;
}

const RAIL_FILL = 0.65;
const RAIL_MAX_FRAC = 0.7;

function fitRect(areaW: number, areaH: number, aspect: number) {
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

/**
 * 推导游戏真实渲染画布尺寸：
 * 兼容窗口化下 screen.width/height 读到物理桌面（如 2560x1440）而 view_rect/sidebar_rect
 * 位于游戏画布（如 1920x1080）的场景，优先取与 view+sidebar 一致的真实画布宽高。
 */
export function resolveEffectiveCanvasSize(screen: HudSnapshot['screen'] | undefined): {
  valid: boolean;
  width: number;
  height: number;
} {
  if (!screen?.valid) return { valid: false, width: 0, height: 0 };

  const validDim = (w: number, h: number) => w >= 640 && h >= 480 && w <= 8192 && h <= 8192;
  if (screen.canvas_verified && validDim(screen.width, screen.height))
    return { valid: true, width: screen.width, height: screen.height };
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

function createThemedLayout(variant: HudThemeVariant): React.FC<HudLayoutProps> {
  const barH = variant === 'floating' ? 68 : variant === 'wing' ? 84 : 88;

  const ThemedEsportsLayout: React.FC<HudLayoutProps> = ({
    snapshot,
    model,
    control,
    unitCatalog,
    superCatalog,
    unitDeltas,
    dyingHeroes,
    finishedQueues,
    designW,
    designH,
    localWindow
  }) => {
    const screen = snapshot.screen;
    const canvas = resolveEffectiveCanvasSize(screen);
    const hasGeom = canvas.valid;
    const queue = hasGeom ? screen?.queue_rect : undefined;
    // The desktop window follows the client directly. Fit the game only for
    // separate broadcast/preview canvases or legacy memory layouts.
    const game = hasGeom && !(localWindow && queue)
      ? fitRect(designW, designH, canvas.width / canvas.height)
      : { x: 0, y: 0, w: designW, h: designH };

    let viewLeft = game.x;
    let viewTop = game.y;
    let viewW = game.w - Math.round(game.w * 0.0875);
    let viewH = game.h;
    let qLeft = game.x + viewW;
    let qTop = game.y + 164;
    let qW = game.w - viewW;
    let qH = Math.max(100, game.h - 182);

    if (hasGeom && screen) {
      const k = game.w / canvas.width;
      const vr = screen.view_rect;
      const sr = screen.sidebar_rect;
      const rr = screen.radar_rect;

      viewLeft = game.x + (vr?.[0] ?? 0) * k;
      viewTop = game.y + (vr?.[1] ?? 0) * k;
      viewW = vr && vr[2] > 0 ? vr[2] * k : game.w - 168 * k;
      viewH = vr && vr[3] > 0 ? vr[3] * k : game.h - 32 * k;

      if (queue) {
        // VERA reports the complete usable rectangle between radar and footer.
        // Keep the same pixel scale on both axes even if WebView rounds its height.
        qLeft = game.x + queue[0] * k;
        qTop = game.y + queue[1] * k;
        qW = queue[2] * k;
        qH = queue[3] * k;
      } else {
        const rawSideX = sr && sr[2] > 0 ? sr[0] : canvas.width - 168;
        const rawSideW = sr && sr[2] > 0 ? sr[2] : 168;
        const rawSideY = sr && sr[1] > 0 ? sr[1] : 158;
        const radarBottom = rr && rr[3] > 0 ? rr[1] + rr[3] : 0;
        const safeTopGamePx = Math.max(rawSideY, radarBottom, 158);

        qLeft = game.x + rawSideX * k;
        qW = rawSideW * k;
        qTop = game.y + safeTopGamePx * k + 6;
        qH = Math.max(100, game.y + game.h - qTop - 16);
      }
    }

    const msgW = control.yield_top_left
      ? Math.min(Math.max(0, viewW - 220), Math.max(240, Math.min(560, Math.round(viewW * 0.24))))
      : 0;
    const barLeft = viewLeft + msgW;
    const barTop = game.y;
    const barW = Math.max(220, viewW - msgW);

    const railGap = hasGeom && !queue ? 14 : 6;
    const railTop = barTop + barH + 14;
    const railAvail = Math.max(120, viewTop + viewH - railTop - 18);
    const railCap = Math.round(game.h * RAIL_MAX_FRAC);
    const railH = Math.max(120, Math.min(Math.round(railAvail * RAIL_FILL), railCap));

    const supersOn = Boolean(control.show_supers && model.perTeam <= 1);
    const railW = model.perTeam <= 1 && !supersOn ? 84 : 152;

    const railInLeftMargin = game.x >= railW + railGap * 2;
    const railInRightMargin = designW - (game.x + game.w) >= railW + railGap * 2;
    const leftRailX = railInLeftMargin ? game.x - railW - railGap : viewLeft + railGap;
    const rightRailX = railInRightMargin ? game.x + game.w + railGap : viewLeft + viewW - railW - railGap;

    const leftPlayers = model.teams[0].players;
    const rightPlayers = model.teams[1].players;
    const allPlayers = [...leftPlayers, ...rightPlayers];

    return (
      <div className="relative pointer-events-none" style={{ width: designW, height: designH }}>
        <TopBar
          model={model}
          control={control}
          variant={variant}
          leftPx={barLeft}
          topPx={barTop}
          widthPx={barW}
        />

        <UnitRail
          players={leftPlayers}
          side="left"
          perTeam={model.perTeam}
          variant={variant}
          leftPx={leftRailX}
          topPx={railTop}
          widthPx={railW}
          heightPx={railH}
          control={control}
          catalog={unitCatalog}
          superCatalog={superCatalog}
          unitDeltas={unitDeltas}
          dyingHeroes={dyingHeroes}
        />

        <UnitRail
          players={rightPlayers}
          side="right"
          perTeam={model.perTeam}
          variant={variant}
          leftPx={rightRailX}
          topPx={railTop}
          widthPx={railW}
          heightPx={railH}
          control={control}
          catalog={unitCatalog}
          superCatalog={superCatalog}
          unitDeltas={unitDeltas}
          dyingHeroes={dyingHeroes}
        />

        <BuildQueueColumn
          players={allPlayers}
          perTeam={model.perTeam}
          variant={variant}
          control={control}
          catalog={unitCatalog}
          menuOpen={model.menuOpen}
          stolenTechEnabled={snapshot.options?.stolen_tech ?? true}
          finishedQueues={finishedQueues}
          leftPx={qLeft}
          topPx={qTop}
          widthPx={qW}
          heightPx={qH}
        />
      </div>
    );
  };

  return ThemedEsportsLayout;
}

export const WingEsportsLayout = createThemedLayout('wing');
export const CrispFloatingLayout = createThemedLayout('floating');
export const DefaultEsportsLayout = createThemedLayout('classic');

export const LAYOUT_REGISTRY: readonly HudLayoutDefinition[] = [
  {
    id: 'esports-wing',
    name: '现代赛事翼形（方案 A）',
    description: '居中悬浮清晰半透翼形顶栏 + 选手专属底色条 + 清晰侧栏 + 空闲队列降噪',
    variant: 'wing',
    Component: WingEsportsLayout
  },
  {
    id: 'crisp-floating',
    name: '轻透清晰悬浮（方案 C）',
    description: '三段镂空悬浮顶栏 + 轻透清晰边界侧栏 + 仅显示活跃建造队列',
    variant: 'floating',
    Component: CrispFloatingLayout
  },
  {
    id: 'esports-classic',
    name: '经典通栏布局（原版）',
    description: '经典 88px 半透通栏 + 60×48 双侧单位/技能栏 + 固定 6 槽队列',
    variant: 'classic',
    Component: DefaultEsportsLayout
  }
];

export function resolveLayout(layoutId: string): HudLayoutDefinition {
  if (!layoutId || layoutId === 'esports-default' || layoutId === 'custom-reserved') {
    return LAYOUT_REGISTRY[0];
  }
  return LAYOUT_REGISTRY.find(l => l.id === layoutId) ?? LAYOUT_REGISTRY[0];
}
