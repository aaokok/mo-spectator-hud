import React, { useEffect, useRef, useState } from 'react';
import { formatDuration, type ControlState, type MatchViewModel, type PlayerView } from '@mo-hud/shared';
import type { HudThemeVariant } from './TopBar';

/** 轻量资金平滑插值组件（与 TopBar 同款 240ms 柔和滚动） */
const SmoothCashText: React.FC<{ value: number }> = ({ value }) => {
  const target = Math.round(value);
  const [shown, setShown] = useState(target);
  const curRef = useRef(target);

  useEffect(() => {
    let raf = 0;
    const step = () => {
      const diff = target - curRef.current;
      if (Math.abs(diff) <= 2) {
        curRef.current = target;
        setShown(target);
        return;
      }
      curRef.current += diff * 0.28;
      setShown(Math.round(curRef.current));
      raf = requestAnimationFrame(step);
    };
    if (curRef.current !== target) {
      raf = requestAnimationFrame(step);
    }
    return () => cancelAnimationFrame(raf);
  }, [target]);

  return <span>${shown.toLocaleString('en-US')}</span>;
};

function surfaceClasses(variant: HudThemeVariant): string {
  if (variant === 'floating') {
    return 'rounded-xl border border-white/24 bg-[#06090e]/[0.58] backdrop-blur-[2px] shadow-[0_6px_18px_rgba(0,0,0,0.42)]';
  }
  if (variant === 'classic') {
    return 'rounded-[7px] border border-white/18 bg-[#090c10]/[0.72] backdrop-blur-[2px] shadow-[0_6px_18px_rgba(0,0,0,0.45)]';
  }
  return 'rounded-[10px] border border-white/18 bg-[#090d14]/[0.62] backdrop-blur-[3px] shadow-[0_8px_22px_rgba(0,0,0,0.44)]';
}

export interface MatchScoreWidgetProps {
  model: MatchViewModel;
  control: ControlState;
  variant: HudThemeVariant;
  leftPx: number;
  topPx: number;
  widthPx: number;
  heightPx: number;
  scale?: number;
  ignoreVisibility?: boolean;
}

/**
 * 独立可拖拽的中央局分与计时舱（从 TopBar 拆分）。
 */
export const MatchScoreWidget: React.FC<MatchScoreWidgetProps> = ({
  model,
  control,
  variant,
  leftPx,
  topPx,
  widthPx,
  heightPx,
  scale = 1,
  ignoreVisibility = false
}) => {
  if (!ignoreVisibility && !control.show_score) return null;

  const modePill = control.mode_label.trim() || (model.ffa ? 'FFA' : `${model.teamSizes[0]}V${model.teamSizes[1]}`);
  const titleText = control.match_name.trim() || model.mapName;

  return (
    <div
      data-hud-panel="1"
      className={`absolute flex items-center justify-center gap-3.5 px-4 overflow-hidden pointer-events-none ${surfaceClasses(variant)}`}
      style={{
        left: leftPx,
        top: topPx,
        width: widthPx,
        height: heightPx,
        transform: scale !== 1 ? `scale(${scale})` : undefined,
        transformOrigin: 'top left'
      }}
    >
      <span className="min-w-[28px] text-center font-mono text-[28px] font-extrabold leading-none text-[#ffd166] drop-shadow-[0_0_10px_rgba(255,209,102,0.38)]">
        {control.score_l}
      </span>
      <div className="flex min-w-0 flex-1 flex-col items-center gap-1">
        <div className="max-w-full truncate text-[13px] font-bold tracking-wide text-white drop-shadow-[0_1px_3px_rgba(0,0,0,0.9)]">
          {titleText}
        </div>
        <div className="flex items-center gap-1.5 whitespace-nowrap">
          <span className="rounded-full border border-white/60 bg-white/10 px-2 py-[1px] font-mono text-[10.5px] font-bold leading-[14px] tracking-wider text-white">
            {modePill}
          </span>
          <span className="font-mono text-[13px] font-bold leading-none tracking-wider text-[#bae6fd]">
            {formatDuration(model.elapsedSec)}
          </span>
          {model.paused && (
            <span className="rounded bg-amber-400/25 px-1.5 py-0.5 text-[9.5px] font-bold text-amber-200">暂停</span>
          )}
        </div>
      </div>
      <span className="min-w-[28px] text-center font-mono text-[28px] font-extrabold leading-none text-[#ffd166] drop-shadow-[0_0_10px_rgba(255,209,102,0.38)]">
        {control.score_r}
      </span>
    </div>
  );
};

export interface TeamEconomyWidgetProps {
  players: PlayerView[];
  side: 'left' | 'right';
  variant: HudThemeVariant;
  leftPx: number;
  topPx: number;
  widthPx: number;
  heightPx: number;
  scale?: number;
  orientation?: 'vertical' | 'horizontal';
}

/**
 * 独立可拖拽的队伍资金卡（从 TopBar 拆分，支持 1v1~3v3、竖排与下边栏横排）。
 */
export const TeamCashWidget: React.FC<TeamEconomyWidgetProps> = ({
  players,
  side,
  variant,
  leftPx,
  topPx,
  widthPx,
  heightPx,
  scale = 1,
  orientation = 'vertical'
}) => {
  if (players.length === 0) return null;
  const isHoriz = orientation === 'horizontal';
  const isRight = side === 'right';
  const compact = players.length >= 2;

  return (
    <div
      className={`absolute flex gap-1.5 overflow-hidden pointer-events-none ${
        isHoriz ? 'flex-row items-stretch' : 'flex-col'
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
      {players.map(player => (
        <div
          key={`${player.index}:${player.country}`}
          data-hud-panel="1"
          className={`relative flex flex-1 min-w-0 items-center justify-between gap-2 overflow-hidden px-3 py-1.5 ${
            isRight ? 'flex-row-reverse text-right' : 'flex-row text-left'
          } ${player.defeated ? 'opacity-45 grayscale' : ''} ${surfaceClasses(variant)}`}
          style={{
            ...(isHoriz
              ? { borderBottomWidth: 3, borderBottomColor: player.colorHex }
              : isRight
                ? { borderRightWidth: 3, borderRightColor: player.colorHex }
                : { borderLeftWidth: 3, borderLeftColor: player.colorHex })
          }}
        >
          <div
            className="pointer-events-none absolute inset-0 opacity-[0.16]"
            style={{ background: `linear-gradient(180deg, transparent 0%, ${player.colorHex} 100%)` }}
          />
          <div className={`relative z-10 flex min-w-0 items-center gap-2 ${isRight ? 'flex-row-reverse' : 'flex-row'}`}>
            {player.flagUrl && (
              <img
                src={player.flagUrl}
                alt={player.factionCn}
                className={`shrink-0 rounded-[2px] pixelated drop-shadow-[0_1px_2px_rgba(0,0,0,0.9)] ${
                  compact ? 'h-[14px] w-[26px]' : 'h-[18px] w-[34px]'
                }`}
              />
            )}
            <span
              className={`truncate font-bold text-white drop-shadow-[0_1px_3px_rgba(0,0,0,0.95)] ${
                compact ? 'text-[12px]' : 'text-[13.5px]'
              }`}
            >
              {player.displayName}
            </span>
          </div>

          <span
            className={`relative z-10 inline-flex shrink-0 items-center gap-1 rounded border border-emerald-400/35 bg-black/55 px-2 py-0.5 font-mono font-extrabold text-emerald-100 ${
              compact ? 'text-[12.5px]' : 'text-[14.5px]'
            }`}
          >
            <span className="text-[10px] leading-none text-emerald-400">●</span>
            <SmoothCashText value={player.cash} />
          </span>
        </div>
      ))}
    </div>
  );
};

/**
 * 独立可拖拽的队伍电力卡（从 TopBar 拆分，含发电/用电条与低电红警高亮）。
 */
export const TeamPowerWidget: React.FC<TeamEconomyWidgetProps> = ({
  players,
  side,
  variant,
  leftPx,
  topPx,
  widthPx,
  heightPx,
  scale = 1,
  orientation = 'vertical'
}) => {
  if (players.length === 0) return null;
  const isHoriz = orientation === 'horizontal';
  const isRight = side === 'right';
  const compact = players.length >= 2;

  return (
    <div
      className={`absolute flex gap-1.5 overflow-hidden pointer-events-none ${
        isHoriz ? 'flex-row items-stretch' : 'flex-col'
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
      {players.map(player => {
        const lowPower = player.lowPower;
        const ratio = player.powerCap > 0 ? Math.min(1, player.powerUsed / player.powerCap) : lowPower ? 1 : 0;

        return (
          <div
            key={`${player.index}:${player.country}`}
            data-hud-panel="1"
            className={`relative flex flex-1 min-w-0 flex-col justify-center gap-1 overflow-hidden px-3 py-1.5 ${
              player.defeated ? 'opacity-45 grayscale' : ''
            } ${surfaceClasses(variant)}`}
            style={{
              ...(lowPower ? { borderColor: 'rgba(248, 113, 113, 0.8)' } : undefined),
              ...(isHoriz
                ? { borderBottomWidth: 3, borderBottomColor: lowPower ? '#f87171' : player.colorHex }
                : isRight
                  ? { borderRightWidth: 3, borderRightColor: lowPower ? '#f87171' : player.colorHex }
                  : { borderLeftWidth: 3, borderLeftColor: lowPower ? '#f87171' : player.colorHex })
            }}
          >
            <div className={`relative z-10 flex items-center justify-between gap-2 ${isRight ? 'flex-row-reverse' : 'flex-row'}`}>
              <span
                className={`min-w-0 truncate font-bold text-slate-100 drop-shadow-[0_1px_2px_rgba(0,0,0,0.9)] ${
                  compact ? 'text-[11px]' : 'text-[12.5px]'
                }`}
              >
                {player.displayName}
              </span>
              <span
                className={`inline-flex shrink-0 items-center gap-1 rounded border px-1.5 py-[1px] font-mono font-extrabold ${
                  compact ? 'text-[11px]' : 'text-[12.5px]'
                } ${
                  lowPower
                    ? 'border-rose-400/80 bg-rose-950/75 text-rose-200'
                    : 'border-amber-400/35 bg-black/50 text-amber-200'
                }`}
              >
                <span>⚡︎</span>
                <span>
                  {player.powerUsed}/{player.powerCap}
                </span>
              </span>
            </div>

            <div className="relative z-10 h-[4px] w-full overflow-hidden rounded-full bg-white/12">
              <div
                className="h-full origin-left transition-transform duration-300"
                style={{
                  transform: `scaleX(${ratio.toFixed(3)})`,
                  backgroundColor: lowPower ? '#f87171' : ratio > 0.85 ? '#fbbf24' : '#34d399'
                }}
              />
            </div>
          </div>
        );
      })}
    </div>
  );
};
