import React, { useState } from 'react';
import {
  computeIconGridMetrics,
  getSuperCondition,
  resolveSuperIconUrl,
  type ControlState,
  type PlayerView,
  type SuperCatalog,
  type SuperWeaponState
} from '@mo-hud/shared';
import type { HudThemeVariant } from './TopBar';

interface SuperWeaponSectionProps {
  player: PlayerView;
  control: ControlState;
  superCatalog: SuperCatalog | null;
  cols: number;
  maxCells: number;
  variant: HudThemeVariant;
}

export function orderSupers(list: SuperWeaponState[], control: ControlState): SuperWeaponState[] {
  const hiddenSet = new Set(control.hidden_supers);
  const filtered = list.filter(s => !s.hidden && !hiddenSet.has(s.id));
  if (control.super_priority.length === 0) return filtered;

  const orderMap = new Map(control.super_priority.map((id, i) => [id, i]));
  return filtered
    .map((s, idx) => ({ s, idx, rank: orderMap.get(s.id) ?? 999999 }))
    .sort((a, b) => (a.rank !== b.rank ? a.rank - b.rank : a.idx - b.idx))
    .map(x => x.s);
}

function formatRemainingSeconds(seconds: number): string {
  const sec = Math.ceil(Math.max(0, seconds));
  if (sec <= 0) return '';
  const m = Math.floor(sec / 60);
  const r = sec % 60;
  return `${m}:${String(r).padStart(2, '0')}`;
}

const SuperCell: React.FC<{
  sw: SuperWeaponState;
  cash: number;
  superCatalog: SuperCatalog | null;
  variant: HudThemeVariant;
}> = React.memo(({ sw, cash, superCatalog, variant }) => {
  const [imgFailed, setImgFailed] = useState(false);
  const [retried, setRetried] = useState(false);

  const cond = getSuperCondition(sw.id, superCatalog);
  const moneyOk = !(cond.cost < 0) || cash + cond.cost >= 0;
  const powerOk = !cond.needsPower || !sw.suspended;
  const condOk = moneyOk && powerOk;

  const isDraining = sw.drain === 2;
  const isReady = sw.ready && condOk && !sw.suspended && !isDraining;
  const isNoCond = sw.ready && !condOk && !isDraining;
  const isSuspended = !isDraining && sw.suspended;
  const pct = Math.max(0, Math.min(100, sw.pct || 0));

  const moneyOff = cond.cost < 0 && !moneyOk;
  const powerOff = cond.needsPower && !powerOk;

  // 收敛状态边：安静清晰展示，不爆闪不脉冲抢视线
  const borderCls = isDraining
    ? 'border-[#78dcff]/88 shadow-[0_0_6px_rgba(56,189,248,0.34)]'
    : isReady
      ? 'border-[#78ff96]/85 shadow-[0_0_6px_rgba(90,240,140,0.32)]'
      : isNoCond
        ? 'border-[#ffbe5a]/80'
        : 'border-white/22';

  const imgFilter =
    isReady || isDraining
      ? 'opacity-100'
      : isSuspended
        ? 'grayscale brightness-[0.66] contrast-[0.94] opacity-[0.82]'
        : 'grayscale-[0.72] brightness-[0.78] contrast-[0.96] opacity-[0.90]';

  const barColor = isDraining
    ? '#38bdf8'
    : isReady
      ? '#4ade80'
      : isNoCond || isSuspended
        ? '#f59e0b'
        : '#38bdf8';

  const classicFillBg = isDraining
    ? 'linear-gradient(90deg, rgba(29,127,168,0.62), rgba(143,233,255,0.62))'
    : isReady
      ? 'linear-gradient(90deg, rgba(46,156,82,0.62), rgba(127,240,154,0.62))'
      : isNoCond
        ? 'linear-gradient(90deg, rgba(107,74,18,0.62), rgba(184,134,42,0.62))'
        : isSuspended
          ? 'linear-gradient(90deg, rgba(74,58,16,0.62), rgba(122,100,32,0.62))'
          : 'linear-gradient(90deg, rgba(27,92,131,0.62), rgba(47,154,216,0.62))';

  const src = resolveSuperIconUrl(sw.id);
  const cdText = !isReady && sw.left > 0 ? formatRemainingSeconds(sw.remaining_sec ?? sw.left * 0.016) : '';

  return (
    <div
      className={`relative w-[60px] h-[48px] overflow-hidden rounded-[3px] border bg-[#030508]/65 ${borderCls}`}
      title={`${sw.id} · ${Math.round(pct)}%`}
    >
      {!imgFailed ? (
        <img
          src={src}
          alt={sw.id}
          width={60}
          height={48}
          decoding="async"
          className={`absolute inset-0 block w-[60px] h-[48px] pixelated ${imgFilter}`}
          onError={e => {
            if (!retried) {
              setRetried(true);
              e.currentTarget.src = `${src}?r=1`;
            } else {
              setImgFailed(true);
            }
          }}
        />
      ) : (
        <div className="flex h-full w-full items-center justify-center px-1 text-center font-mono text-[9px] font-bold leading-tight text-slate-300 break-all">
          {sw.id.replace(/Special$/i, '')}
        </div>
      )}

      {variant === 'classic' ? (
        <>
          <div className="absolute inset-x-0 bottom-0 h-[10px] bg-[#04060a]/45 pointer-events-none" />
          <div
            className="absolute inset-x-0 bottom-0 h-[10px] origin-left pointer-events-none"
            style={{ transform: `scaleX(${(pct / 100).toFixed(4)})`, background: classicFillBg }}
          />
        </>
      ) : (
        <>
          {/* 现代/悬浮版：无暗罩遮挡图标，保留极细 3px 亮底条 + 右下角精准倒计时 */}
          <div className="absolute inset-x-0 bottom-0 h-[3px] overflow-hidden bg-black/80 pointer-events-none">
            <div
              className="h-full w-full origin-left transition-transform duration-300"
              style={{ transform: `scaleX(${(pct / 100).toFixed(4)})`, backgroundColor: barColor }}
            />
          </div>
          {cdText && (
            <span className="absolute right-[1px] bottom-[4px] rounded-[2px] bg-black/82 px-[3px] font-mono text-[9.5px] font-bold leading-[12px] text-slate-100 pointer-events-none">
              {cdText}
            </span>
          )}
        </>
      )}

      {/* 运作中（drain==2）顶部“运行”小标 */}
      {isDraining && (
        <div className="absolute top-[1px] left-1/2 -translate-x-1/2 flex h-[11px] items-center justify-center rounded-[2px] border border-[#78dcff]/65 bg-[#04141b]/82 px-1 font-mono text-[8px] font-bold leading-none text-[#bae6fd] whitespace-nowrap">
          运行
        </div>
      )}

      {/* 条件告警角标：左上缺钱($) / 右上断电(⚡︎) */}
      {moneyOff && (
        <div className="absolute left-[1px] top-[1px] flex h-[14px] w-[14px] items-center justify-center rounded-[4px] border border-[#ff5c54]/85 bg-[#be201a]/75 font-mono text-[9px] font-bold leading-none text-[#ffc9c4]">
          $
        </div>
      )}
      {powerOff && (
        <div className="absolute right-[1px] top-[1px] flex h-[14px] w-[14px] items-center justify-center rounded-[4px] border border-[#ff5c54]/85 bg-[#be201a]/75 font-mono text-[9px] font-bold leading-none text-[#ffb4ad]">
          ⚡︎
        </div>
      )}
    </div>
  );
});

/**
 * 嵌入玩家单位卡片下方的支援技能区（60×48 同一格子语言 + 顶部分隔线，仅 1v1 生效）。
 */
export const SuperWeaponSection: React.FC<SuperWeaponSectionProps> = ({
  player,
  control,
  superCatalog,
  cols,
  maxCells,
  variant
}) => {
  if (!control.show_supers || player.defeated || maxCells <= 0) return null;
  const supers = orderSupers(player.supers ?? [], control);
  if (supers.length === 0) return null;

  let visible = supers;
  let overflow = 0;
  if (supers.length > maxCells) {
    const keep = Math.max(1, maxCells - 1);
    visible = supers.slice(0, keep);
    overflow = supers.length - visible.length;
  }

  return (
    <div className="mt-[6px]">
      {variant !== 'classic' ? (
        <div className="mb-[4px] flex items-center gap-1.5 text-[10px] font-bold tracking-wider text-slate-400">
          <span className="h-[1px] flex-1 bg-white/15" />
          <span>支援</span>
          <span className="h-[1px] flex-1 bg-white/15" />
        </div>
      ) : (
        <div className="mb-[6px] mx-[2px] border-t border-white/30" />
      )}
      <div className="grid gap-[4px] justify-center" style={{ gridTemplateColumns: `repeat(${cols}, 60px)` }}>
        {visible.map(sw => (
          <SuperCell key={sw.id} sw={sw} cash={player.cash} superCatalog={superCatalog} variant={variant} />
        ))}
        {overflow > 0 && (
          <div className="grid h-[48px] w-[60px] place-items-center rounded-[3px] border border-white/15 bg-white/5 font-mono text-[12px] font-bold text-[#9fb0c2]">
            +{overflow}
          </div>
        )}
      </div>
    </div>
  );
};

export interface SuperWeaponRailProps {
  players: PlayerView[];
  side: 'left' | 'right';
  variant: HudThemeVariant;
  leftPx: number;
  topPx: number;
  widthPx: number;
  heightPx: number;
  scale?: number;
  orientation?: 'vertical' | 'horizontal';
  maxItems?: number;
  gridCols?: number;
  gridRows?: number;
  showOverflow?: boolean;
  ignoreVisibility?: boolean;
  control: ControlState;
  superCatalog: SuperCatalog | null;
}

/**
 * 独立可拖拽的支援技能栏组件（从 UnitRail 解耦，支持竖排侧栏与下边栏无标题双行横排，兼容 1v1 / 2v2 / 3v3）。
 */
export const SuperWeaponRail: React.FC<SuperWeaponRailProps> = ({
  players,
  side,
  variant,
  leftPx,
  topPx,
  widthPx,
  heightPx,
  scale = 1,
  orientation = 'vertical',
  maxItems = 0,
  gridCols = 0,
  gridRows = 0,
  showOverflow = true,
  ignoreVisibility = false,
  control,
  superCatalog
}) => {
  const activePlayers = players.filter(p => !p.defeated);
  if ((!ignoreVisibility && !control.show_supers) || activePlayers.length === 0) return null;

  const isHoriz = orientation === 'horizontal';
  const isRightSide = side === 'right';

  const cardBorderCls =
    variant === 'floating'
      ? 'rounded-[8px] border border-white/22 shadow-[0_4px_16px_rgba(0,0,0,0.32),inset_0_0_0_1px_rgba(0,0,0,0.22)]'
      : variant === 'wing'
        ? 'rounded-[8px] border border-white/15 shadow-[0_6px_18px_rgba(0,0,0,0.35)]'
        : 'rounded-[7px] border border-white/14';

  const metrics = computeIconGridMetrics({
    orientation,
    widthPx,
    heightPx,
    playerCount: activePlayers.length,
    gridCols,
    gridRows,
    maxItems,
    defaultMaxCap: 36
  });
  const cols = metrics.cols;
  const maxCells = metrics.effectiveMax;

  const perCardW = isHoriz
    ? Math.max(76, Math.floor((widthPx - (activePlayers.length - 1) * 6) / activePlayers.length))
    : widthPx;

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
        const supers = orderSupers(player.supers ?? [], control);
        if (supers.length === 0 && !ignoreVisibility) return null;

        let visible = supers;
        let overflow = 0;
        if (supers.length > maxCells) {
          if (showOverflow) {
            const keep = Math.max(1, maxCells - 1);
            visible = supers.slice(0, keep);
            overflow = supers.length - visible.length;
          } else {
            visible = supers.slice(0, maxCells);
          }
        }

        const renderedCells = visible.length + (overflow > 0 ? 1 : 0);
        const gridCols = isHoriz && renderedCells > 0 ? Math.min(cols, renderedCells) : cols;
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
                    : 'rgba(8, 12, 19, 0.56)',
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
                    : `linear-gradient(180deg, color-mix(in srgb, ${player.colorHex} 14%, rgba(7, 10, 15, 0.56)), rgba(7, 10, 15, 0.46) 62%)`
                };

        return (
          <div
            key={player.index}
            data-hud-panel="1"
            title={`${player.displayName} · 支援技能`}
            className={`relative flex flex-none flex-col overflow-hidden ${
              isHoriz
                ? `w-fit py-[5px] ${isRightSide ? 'pl-[6px] pr-[9px]' : 'pl-[9px] pr-[6px]'}`
                : 'px-[6px] pt-[5px] pb-[6px]'
            } ${cardBorderCls}`}
            style={cardStyle}
          >
            {/* 底栏横排与左右侧栏保持一致：左队左侧 / 右队右侧 竖向颜色渐变边框 */}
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

            {/* 竖排侧栏保留玩家名头；底栏横排去重隐藏玩家名，仅留左右颜色渐变边保持视觉一致 */}
            {!isHoriz && (
              <div className="mb-[4px] flex min-w-0 items-center gap-[5px]">
                {player.flagUrl && (
                  <img
                    src={player.flagUrl}
                    alt={player.factionCn}
                    className="h-[13px] w-[24px] flex-none rounded-[2px] pixelated"
                    style={{ boxShadow: `0 0 6px -1px ${player.colorHex}` }}
                  />
                )}
                <span
                  className="min-w-0 flex-1 truncate text-[11px] font-bold leading-tight text-white"
                  style={{ textShadow: '0 1px 3px rgba(0,0,0,0.9)' }}
                >
                  {player.displayName}
                </span>
                <span className="flex-none rounded bg-white/10 px-1 text-[9px] font-bold text-slate-300">支援</span>
              </div>
            )}

            {visible.length > 0 ? (
              <div
                className="grid gap-[4px] justify-center"
                style={{ gridTemplateColumns: `repeat(${gridCols}, 60px)` }}
              >
                {visible.map(sw => (
                  <SuperCell key={sw.id} sw={sw} cash={player.cash} superCatalog={superCatalog} variant={variant} />
                ))}
                {overflow > 0 && (
                  <div className="grid h-[48px] w-[60px] place-items-center rounded-[3px] border border-white/15 bg-white/5 font-mono text-[12px] font-bold text-[#9fb0c2]">
                    +{overflow}
                  </div>
                )}
              </div>
            ) : (
              <div className="grid h-[48px] min-w-[96px] place-items-center rounded-[3px] border border-dashed border-white/15 px-2 text-[10px] text-slate-400">
                暂无支援技能
              </div>
            )}
          </div>
        );
      })}
    </aside>
  );
};
