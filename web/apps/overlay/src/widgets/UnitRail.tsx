import React, { useEffect, useLayoutEffect, useRef, useState } from 'react';
import {
  canonicalUnitId,
  computeIconGridMetrics,
  isUnitHidden,
  parseUnitCat,
  resolveUnitIconUrl,
  type ControlState,
  type PlayerView,
  type SuperCatalog,
  type UnitCatalog,
  type UnitCountItem
} from '@mo-hud/shared';
import { resolveUnitEffects } from '../effects/unitEffects';
import type { DyingHeroEntry, UnitDeltaMark } from '../store/useOverlayStore';
import { SuperWeaponSection } from './SuperWeaponBar';
import type { HudThemeVariant } from './TopBar';
import { UnitOrderStabilizer } from './unitOrderStabilizer';

interface UnitRailProps {
  players: PlayerView[];
  side: 'left' | 'right';
  perTeam: number;
  variant: HudThemeVariant;
  leftPx: number;
  topPx: number;
  widthPx: number;
  heightPx: number;
  scale?: number;
  orientation?: 'vertical' | 'horizontal';
  includeSupers?: boolean;
  maxItems?: number;
  gridCols?: number;
  gridRows?: number;
  showOverflow?: boolean;
  ignoreVisibility?: boolean;
  flipEnabled?: boolean;
  flipDurationMs?: number;
  countDeltaEnabled?: boolean;
  control: ControlState;
  catalog: UnitCatalog | null;
  superCatalog: SuperCatalog | null;
  unitDeltas: Record<string, UnitDeltaMark>;
  dyingHeroes: Record<string, DyingHeroEntry>;
}

const CARD_HEAD_H = 24;
const CARD_PAD_H = 12;
const CARD_GAP_H = 8;
const ROW_H = 52; // 48 图标 + 4 间距
const SW_SEP_H = 18;
const SW_SHARE = 0.5;

export function sortAndFilterUnits(
  units: UnitCountItem[],
  control: ControlState,
  catalog: UnitCatalog | null
): { visible: UnitCountItem[]; hiddenCount: number; tierById: ReadonlyMap<string, number> } {
  const hiddenSet = new Set(control.hidden_units);
  const heroSet = new Set(catalog?.heroes ?? []);
  const pinnedList = control.pinned_units ?? [];
  const pinnedRank = new Map(pinnedList.map((id, i) => [id, i]));

  let hiddenCount = 0;
  const kept = units.filter(u => {
    if (isUnitHidden(u.id, control, catalog, hiddenSet)) {
      hiddenCount++;
      return false;
    }
    return true;
  });

  const prio = control.unit_priority.length ? control.unit_priority : ['hero', 'one', 'cnt'];
  const pos: Record<string, number> = {};
  prio.forEach((rule, idx) => {
    pos[rule] = idx;
  });
  const cntPos = pos.cnt ?? prio.length;

  const tierOf = (rawId: string): number => {
    const id = canonicalUnitId(rawId);
    const rank = pinnedRank.get(id);
    if (rank !== undefined) return rank - pinnedList.length;
    let t = cntPos;
    const cat = parseUnitCat(catalog?.cats[id]);
    const isHero = heroSet.has(id) || cat.tags.includes('hero');
    const isOne = cat.tags.includes('one');
    if (isHero && pos.hero !== undefined && pos.hero < t) t = pos.hero;
    if (isOne && pos.one !== undefined && pos.one < t) t = pos.one;
    return t;
  };

  // 仅按主形态查询配置；保留原始快照的条目和键，不合并历史回放数据。
  const tierById = new Map(kept.map(unit => [unit.id, tierOf(unit.id)]));
  kept.sort((a, b) => tierById.get(a.id)! - tierById.get(b.id)! || b.count - a.count || a.id.localeCompare(b.id));
  return { visible: kept, hiddenCount, tierById };
}

function calcRowQuota(railH: number, playerCount: number, supersOn: boolean): [number, number] {
  const n = Math.max(1, playerCount);
  const perCard = (railH - n * (CARD_HEAD_H + CARD_PAD_H) - (n - 1) * CARD_GAP_H) / n;
  const budget = Math.max(ROW_H, perCard);
  const avail = supersOn ? Math.max(ROW_H, budget - SW_SEP_H) : budget;
  const total = Math.max(1, Math.floor((avail + 4) / ROW_H));
  if (!supersOn) return [total, 0];
  let swRows = Math.max(1, Math.round(total * SW_SHARE));
  if (swRows >= total) swRows = Math.max(1, total - 1);
  return [Math.max(1, total - swRows), swRows];
}

const UnitTile: React.FC<{
  unitKey: string;
  unit: UnitCountItem;
  control: ControlState;
  catalog: UnitCatalog | null;
  deltaMark?: UnitDeltaMark;
  countDeltaEnabled?: boolean;
  isDying?: boolean;
}> = React.memo(({ unitKey, unit, control, catalog, deltaMark, countDeltaEnabled = true, isDying }) => {
  const iconUrl = resolveUnitIconUrl(unit.id, catalog, { overrides: control.unit_icon_overrides });
  const [imgState, setImgState] = useState<'ok' | 'retry' | 'fail'>('ok');

  useEffect(() => {
    setImgState('ok');
  }, [iconUrl]);

  const fx = resolveUnitEffects(unit, catalog, {
    enabled: control.enable_unit_effects && control.effect_settings?.preset !== 'off'
  });

  const showImg = Boolean(iconUrl) && imgState !== 'fail';
  const effectiveSrc = imgState === 'retry' ? `${iconUrl}${iconUrl.includes('?') ? '&' : '?'}r=1` : iconUrl;
  const deltaDir = countDeltaEnabled ? deltaMark?.dir : undefined;
  const cntAnimCls = deltaDir === 'inc' ? 'fx-cnt-inc' : deltaDir === 'dec' ? 'fx-cnt-dec' : '';

  return (
    <div
      data-unit-key={unitKey}
      className={`relative w-[60px] h-[48px] rounded-[3px] overflow-hidden border border-white/20 bg-[#030508]/65 ${fx.wrapperClasses.join(' ')} ${
        isDying ? 'fx-hero-ko' : ''
      }`}
      title={`${unit.id} ×${unit.count}`}
    >
      {showImg ? (
        <img
          src={effectiveSrc}
          alt={unit.id}
          width={60}
          height={48}
          draggable={false}
          className="block w-[60px] h-[48px] pixelated"
          onError={() => setImgState(cur => (cur === 'ok' ? 'retry' : 'fail'))}
        />
      ) : (
        <div className="grid h-full w-full place-items-center bg-[#121820]/90 px-1 text-center font-mono text-[9px] font-bold leading-tight text-[#b8c5d4] break-all">
          {unit.id}
        </div>
      )}

      {/* 特效装饰徽标（纳米同步 22x18、复制体角标） */}
      {fx.badges.map((b, i) =>
        b.iconUrl ? (
          <img key={i} src={b.iconUrl} alt="" className={b.className} />
        ) : (
          <span key={i} className={b.className}>
            {b.text}
          </span>
        )
      )}

      {/* 英雄快速阵亡残影（0.75s）或右下角数字（仅数字有微动效，图标本体静止不晃） */}
      {isDying ? (
        <span className="absolute inset-0 z-[5] grid place-items-center bg-red-950/40 text-[10px] font-extrabold tracking-wider text-rose-200 drop-shadow-[0_1px_2px_#000]">
          阵亡
        </span>
      ) : (
        <span
          key={deltaMark ? `${deltaMark.dir}:${deltaMark.seq}` : 'stay'}
          className={`absolute right-[1px] bottom-[1px] z-[4] min-w-[17px] rounded-[3px] border border-white/30 bg-black/85 px-[3px] text-center font-mono text-[11px] font-bold leading-[14px] text-white shadow-[0_1px_2px_#000] ${cntAnimCls}`}
        >
          {unit.count}
        </span>
      )}
    </div>
  );
});

/** 带 FLIP 平滑换位的玩家单位网格（基于相对容器 offsetLeft/offsetTop，免疫外层缩放） */
const FlipUnitGrid: React.FC<{
  playerIndex: number;
  shown: Array<{ unit: UnitCountItem; isDying?: boolean }>;
  rest: number;
  cols: number;
  flipEnabled?: boolean;
  flipDurationMs?: number;
  countDeltaEnabled?: boolean;
  control: ControlState;
  catalog: UnitCatalog | null;
  unitDeltas: Record<string, UnitDeltaMark>;
}> = ({
  playerIndex,
  shown,
  rest,
  cols,
  flipEnabled = true,
  flipDurationMs = 260,
  countDeltaEnabled = true,
  control,
  catalog,
  unitDeltas
}) => {
  const gridRef = useRef<HTMLDivElement>(null);
  const prevPosRef = useRef<Map<string, { x: number; y: number }>>(new Map());
  const activeAnimsRef = useRef<Map<string, Animation>>(new Map());
  const orderSig = shown.map(x => `${x.unit.id}${x.isDying ? '!' : ''}`).join(',');

  useEffect(() => {
    const activeAnims = activeAnimsRef.current;
    return () => {
      activeAnims.forEach(anim => anim.cancel());
      activeAnims.clear();
    };
  }, []);

  useLayoutEffect(() => {
    const grid = gridRef.current;
    if (!grid) return;

    const nodes = grid.querySelectorAll<HTMLElement>('[data-unit-key]');
    const nextPos = new Map<string, { x: number; y: number }>();
    const moves: Array<{ key: string; el: HTMLElement; dx: number; dy: number }> = [];

    // 第一阶段：批量纯读几何坐标，避免循环内读写交替引发强制同步回流
    nodes.forEach(el => {
      const key = el.dataset.unitKey;
      if (!key) return;
      const nx = el.offsetLeft;
      const ny = el.offsetTop;
      nextPos.set(key, { x: nx, y: ny });

      const old = prevPosRef.current.get(key);
      if (old) {
        const dx = old.x - nx;
        const dy = old.y - ny;
        if (Math.abs(dx) > 1 || Math.abs(dy) > 1) {
          moves.push({ key, el, dx, dy });
        }
      }
    });

    prevPosRef.current = nextPos;
    if (!flipEnabled || moves.length === 0) return;
    if (window.matchMedia?.('(prefers-reduced-motion: reduce)').matches) return;

    // 第二阶段：使用 Web Animations API 直接在合成线程播放 FLIP 位移，
    // 既避免强制同步回流，也避免单层 rAF 在首帧渲染前合并样式导致过渡被跳过
    const activeAnims = activeAnimsRef.current;
    for (const { key, el, dx, dy } of moves) {
      if (typeof el.animate !== 'function') continue;
      activeAnims.get(key)?.cancel();
      const anim = el.animate(
        [
          { transform: `translate3d(${dx}px, ${dy}px, 0)` },
          { transform: 'translate3d(0, 0, 0)' }
        ],
        {
          duration: Math.max(80, flipDurationMs),
          easing: 'cubic-bezier(0.22, 1, 0.36, 1)'
        }
      );
      activeAnims.set(key, anim);
      const clear = () => {
        if (activeAnims.get(key) === anim) {
          activeAnims.delete(key);
        }
      };
      anim.addEventListener('finish', clear, { once: true });
      anim.addEventListener('cancel', clear, { once: true });
    }
  }, [orderSig, cols, flipEnabled, flipDurationMs]);

  const now = Date.now();
  return (
    <div ref={gridRef} className="relative grid gap-[4px] justify-center" style={{ gridTemplateColumns: `repeat(${cols}, 60px)` }}>
      {shown.map(({ unit, isDying }) => {
        const uKey = `${playerIndex}:${unit.id}`;
        const mark = unitDeltas[uKey];
        const activeMark = mark && mark.until > now ? mark : undefined;
        return (
          <UnitTile
            key={unit.id}
            unitKey={uKey}
            unit={unit}
            control={control}
            catalog={catalog}
            deltaMark={activeMark}
            countDeltaEnabled={countDeltaEnabled}
            isDying={isDying}
          />
        );
      })}
      {rest > 0 && (
        <div className="grid h-[48px] w-[60px] place-items-center rounded-[3px] border border-white/15 bg-white/5 font-mono text-[12px] font-bold text-[#9fb0c2]">
          +{rest}
        </div>
      )}
    </div>
  );
};

export const UnitRail: React.FC<UnitRailProps> = ({
  players,
  side,
  perTeam,
  variant,
  leftPx,
  topPx,
  widthPx,
  heightPx,
  scale = 1,
  orientation = 'vertical',
  includeSupers = true,
  maxItems = 0,
  gridCols = 0,
  gridRows = 0,
  showOverflow = true,
  ignoreVisibility = false,
  flipEnabled = true,
  flipDurationMs = 260,
  countDeltaEnabled = true,
  control,
  catalog,
  superCatalog,
  unitDeltas,
  dyingHeroes
}) => {
  const stabilizerRef = useRef<UnitOrderStabilizer | null>(null);
  // Compute against a private copy. Abandoned React renders must not advance sorting history.
  const stabilizer = stabilizerRef.current?.fork() ?? new UnitOrderStabilizer();
  useLayoutEffect(() => { stabilizerRef.current = stabilizer; }, [stabilizer]);

  const activePlayers = players.filter(p => !p.defeated);
  const keyOf = (p: PlayerView) => JSON.stringify([p.index, p.name, p.uiname]);
  stabilizer.retain(new Set(activePlayers.map(keyOf)));
  if ((!ignoreVisibility && !control.show_units) || activePlayers.length === 0) return null;

  const isHoriz = orientation === 'horizontal';
  const supersOn = Boolean(includeSupers && !isHoriz && control.show_supers && perTeam <= 1);
  const perCardW = isHoriz
    ? Math.max(76, Math.floor((widthPx - (activePlayers.length - 1) * 6) / activePlayers.length))
    : widthPx;

  let cols: number;
  let maxUnits: number;
  let maxSupers = 0;

  if (supersOn) {
    const singleCol = perTeam <= 1 && !supersOn && perCardW < 140;
    cols = singleCol ? 1 : Math.max(2, Math.floor((perCardW - 14 + 4) / 64));
    const [unitRows, swRows] = calcRowQuota(heightPx, Math.max(1, perTeam), true);
    maxUnits = Math.max(cols, Math.min(24, unitRows * cols));
    maxSupers = Math.max(cols, swRows * cols);
  } else {
    const metrics = computeIconGridMetrics({
      orientation,
      widthPx,
      heightPx,
      playerCount: activePlayers.length,
      gridCols,
      gridRows,
      maxItems,
      defaultMaxCap: 24
    });
    cols = metrics.cols;
    maxUnits = metrics.effectiveMax;
  }

  const singleCol = !isHoriz && cols === 1 && perCardW < 140;
  const now = Date.now();

  const configSig = [
    control.unit_priority.join(','),
    (control.pinned_units ?? []).join(','),
    control.hidden_units.join(','),
    control.hidden_tags.join(',')
  ].join('|');

  const isRightSide = side === 'right';

  return (
    <aside
      className={`absolute flex overflow-hidden pointer-events-none ${
        isHoriz
          ? `flex-row items-end gap-[6px] ${isRightSide ? 'justify-end' : 'justify-start'}`
          : 'flex-col gap-[8px]'
      }`}
      style={{
        left: leftPx,
        top: topPx,
        width: widthPx,
        height: heightPx,
        transform: scale !== 1 ? `scale(${scale})` : undefined,
        transformOrigin: 'top left'
      }}
    >
      {activePlayers.map(player => {
        const { visible: rawVisible, hiddenCount, tierById } = sortAndFilterUnits(player.unit_types, control, catalog);
        const visible = stabilizer.stabilize(keyOf(player), rawVisible, { tierById, configSig, now });

        // 合并该玩家当前仍在 0.75s 快速阵亡残影期内的英雄
        const dyingList: Array<{ unit: UnitCountItem; isDying: boolean }> = [];
        for (const entry of Object.values(dyingHeroes)) {
          if (entry.playerIndex !== player.index || entry.until <= now) continue;
          if (isUnitHidden(entry.unit.id, control, catalog)) continue;
          if (!visible.some(u => u.id === entry.unit.id)) dyingList.push({ unit: entry.unit, isDying: true });
        }

        const combined: Array<{ unit: UnitCountItem; isDying?: boolean }> = [
          ...dyingList,
          ...visible.map(unit => ({ unit }))
        ];

        const totalForRest = control.hidden_count_mode === 'drop' ? combined.length : combined.length + hiddenCount;
        let shown = combined.slice(0, maxUnits);
        let rest = showOverflow ? Math.max(0, totalForRest - shown.length) : 0;
        if (showOverflow && rest > 0) {
          shown = combined.slice(0, Math.max(1, maxUnits - 1));
          rest = Math.max(0, totalForRest - shown.length);
        }

        const renderedCells = shown.length + (rest > 0 ? 1 : 0);
        const cardCols = isHoriz && renderedCells > 0 ? Math.min(cols, renderedCells) : cols;
        const gradDir = isRightSide ? '270deg' : '90deg';

        const cardStyle: React.CSSProperties =
          variant === 'floating'
            ? {
                background: isHoriz
                  ? `linear-gradient(${gradDir}, color-mix(in srgb, ${player.colorHex} 22%, rgba(6, 10, 16, 0.44)) 0%, rgba(6, 10, 16, 0.34) 55%, rgba(6, 10, 16, 0.30) 100%)`
                  : 'rgba(6, 10, 16, 0.34)',
                backdropFilter: 'blur(1.5px)',
                ...(isHoriz
                  ? { maxWidth: perCardW }
                  : isRightSide
                    ? { borderRightWidth: 3, borderRightColor: player.colorHex }
                    : { borderLeftWidth: 3, borderLeftColor: player.colorHex })
              }
            : variant === 'wing'
              ? {
                  background: isHoriz
                    ? `linear-gradient(${gradDir}, color-mix(in srgb, ${player.colorHex} 24%, rgba(8, 12, 19, 0.62)) 0%, rgba(8, 12, 19, 0.54) 52%, rgba(8, 12, 19, 0.48) 100%)`
                    : 'rgba(8, 12, 19, 0.54)',
                  backdropFilter: 'blur(3px)',
                  ...(isHoriz
                    ? { maxWidth: perCardW }
                    : isRightSide
                      ? { borderRightWidth: 3, borderRightColor: player.colorHex }
                      : { borderLeftWidth: 3, borderLeftColor: player.colorHex })
                }
              : {
                  ...(isHoriz
                    ? { maxWidth: perCardW }
                    : { borderLeftWidth: 3, borderLeftColor: player.colorHex }),
                  background: isHoriz
                    ? `linear-gradient(${gradDir}, color-mix(in srgb, ${player.colorHex} 24%, rgba(7, 10, 15, 0.60)) 0%, rgba(7, 10, 15, 0.48) 58%, rgba(7, 10, 15, 0.44) 100%)`
                    : `linear-gradient(180deg, color-mix(in srgb, ${player.colorHex} 14%, rgba(7, 10, 15, 0.52)), rgba(7, 10, 15, 0.44) 62%)`
                };

        const cardBorderCls =
          variant === 'floating'
            ? 'rounded-[8px] border border-white/22 shadow-[0_4px_16px_rgba(0,0,0,0.32),inset_0_0_0_1px_rgba(0,0,0,0.22)]'
            : variant === 'wing'
              ? 'rounded-[8px] border border-white/15 shadow-[0_6px_18px_rgba(0,0,0,0.35)]'
              : 'rounded-[7px] border border-white/14';

        return (
          <div
            key={player.index}
            data-hud-panel="1"
            title={player.displayName}
            className={`relative flex-none overflow-hidden ${
              isHoriz
                ? `flex w-fit flex-col py-[5px] ${isRightSide ? 'pl-[6px] pr-[9px]' : 'pl-[9px] pr-[6px]'}`
                : 'px-[6px] pt-[5px] pb-[6px]'
            } ${cardBorderCls}`}
            style={cardStyle}
          >
            {isHoriz && (
              <div
                className="absolute inset-y-0 w-[3px] pointer-events-none"
                style={{
                  ...(isRightSide ? { right: 0 } : { left: 0 }),
                  background: `linear-gradient(180deg, ${player.colorHex} 0%, color-mix(in srgb, ${player.colorHex} 40%, transparent) 100%)`,
                  boxShadow: `0 0 8px color-mix(in srgb, ${player.colorHex} 50%, transparent)`
                }}
              />
            )}
            {variant === 'classic' && !isHoriz && (
              <div
                className="absolute inset-x-0 top-0 h-[2px] rounded-t-[7px] pointer-events-none"
                style={{ background: `linear-gradient(90deg, ${player.colorHex}, transparent 88%)` }}
              />
            )}

            {/* 竖排侧栏显示玩家卡片头；横排/底栏隐藏玩家名，仅保留左右颜色渐变边与同侧呼应 */}
            {!isHoriz && (
              <div
                className={`flex min-w-0 pb-[5px] ${
                  singleCol ? 'flex-col items-start gap-[3px]' : 'items-center gap-[6px]'
                }`}
              >
                {player.flagUrl && (
                  <img
                    src={player.flagUrl}
                    alt={player.factionCn}
                    className={`flex-none rounded-[2px] pixelated ${
                      singleCol ? 'w-[40px] h-[20px]' : 'w-[26px] h-[13px]'
                    }`}
                    style={{ boxShadow: `0 0 6px -1px ${player.colorHex}` }}
                  />
                )}
                <span
                  className={`truncate font-bold leading-tight ${singleCol ? 'max-w-[60px] text-[10px]' : 'text-[12px]'}`}
                  style={{
                    color: variant === 'classic' ? `color-mix(in srgb, ${player.colorHex} 78%, #ffffff)` : '#ffffff',
                    textShadow: `0 1px 3px rgba(0,0,0,0.9)`
                  }}
                >
                  {player.displayName}
                </span>
              </div>
            )}

            {/* 60x48 原生单位图标网格（FLIP 平滑排位 + 仅数字动效 + 0.75s 英雄快速残影） */}
            <FlipUnitGrid
              playerIndex={player.index}
              shown={shown}
              rest={rest}
              cols={cardCols}
              flipEnabled={flipEnabled}
              flipDurationMs={flipDurationMs}
              countDeltaEnabled={countDeltaEnabled}
              control={control}
              catalog={catalog}
              unitDeltas={unitDeltas}
            />

            {/* 1v1 支援技能区 */}
            {supersOn && (
              <SuperWeaponSection
                player={player}
                control={control}
                superCatalog={superCatalog}
                cols={cols}
                maxCells={maxSupers}
                variant={variant}
              />
            )}
          </div>
        );
      })}
    </aside>
  );
};
