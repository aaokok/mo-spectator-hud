import React, { useEffect, useRef, useState } from 'react';
import { formatDuration, type ControlState, type MatchViewModel, type PlayerView } from '@mo-hud/shared';

export type HudThemeVariant = 'wing' | 'floating' | 'classic';

interface TopBarProps {
  model: MatchViewModel;
  control: ControlState;
  variant: HudThemeVariant;
  leftPx: number;
  topPx: number;
  widthPx: number;
  scale?: number;
  ignoreVisibility?: boolean;
}

/** 轻量资金平滑插值组件（240ms 柔和滚动，零布局抖动） */
const SmoothCash: React.FC<{ value: number }> = ({ value }) => {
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

/** 通用电力状态徽章（位于选手名下方蓝框区，含低电红警高亮与细电量条） */
const PowerBadge: React.FC<{
  player: PlayerView;
  size: 'lg' | 'md' | 'sm' | 'xs';
  showBar?: boolean;
}> = ({ player, size, showBar = true }) => {
  const lowPower = player.lowPower;
  const ratio = player.powerCap > 0 ? Math.min(1, Math.max(0, player.powerUsed / player.powerCap)) : lowPower ? 1 : 0;
  const sizeCls =
    size === 'lg'
      ? 'text-[13px] leading-[17px] px-2 py-[2px] rounded-[5px]'
      : size === 'md'
        ? 'text-[12px] leading-[15px] px-1.5 py-[1px] rounded-[5px]'
        : size === 'sm'
          ? 'text-[11.5px] leading-[14px] px-1.5 py-[1px] rounded-[4px]'
          : 'text-[10.5px] leading-[13px] px-1 py-[1px] rounded-[4px]';

  return (
    <span
      className={`relative inline-flex items-center gap-1 overflow-hidden border font-mono font-bold tracking-tight whitespace-nowrap ${sizeCls} ${
        lowPower
          ? 'border-rose-300/90 bg-rose-700/80 text-white shadow-[0_0_8px_rgba(244,63,94,0.35)]'
          : 'border-sky-300/35 bg-black/52 text-slate-100'
      }`}
    >
      <span className={`text-[11px] leading-none ${lowPower ? 'text-rose-200' : 'text-amber-300'}`}>⚡︎</span>
      <span>
        {player.powerUsed}/{player.powerCap}
      </span>
      {showBar && (
        <span className="absolute inset-x-0 bottom-0 h-[2px] bg-white/10 pointer-events-none">
          <i
            className={`block h-full transition-all duration-300 ${
              lowPower ? 'bg-rose-300' : ratio > 0.85 ? 'bg-amber-300' : 'bg-sky-400'
            }`}
            style={{ width: `${Math.round(ratio * 100)}%` }}
          />
        </span>
      )}
    </span>
  );
};

/** 醒目大号资金块（位于内侧靠近中央比分舱的红框主视觉区，左右镜像对称） */
const ProminentCashBox: React.FC<{
  cash: number;
  size: 'xl' | 'lg' | 'md';
  variant: HudThemeVariant;
}> = ({ cash, size, variant }) => {
  const sizeCls =
    size === 'xl'
      ? 'h-[44px] min-w-[122px] px-3.5 text-[23px] rounded-[8px]'
      : size === 'lg'
        ? 'h-[38px] min-w-[100px] px-2.5 text-[18px] rounded-[7px]'
        : 'h-[34px] min-w-[88px] px-2 text-[15.5px] rounded-[6px]';

  const surfaceCls =
    variant === 'floating'
      ? 'border-emerald-400/32 bg-black/48 shadow-[inset_0_1px_0_rgba(255,255,255,0.08)]'
      : variant === 'classic'
        ? 'border-emerald-300/35 bg-black/58 shadow-[inset_0_1px_0_rgba(255,255,255,0.1)]'
        : 'border-emerald-400/32 bg-black/55 shadow-[inset_0_1px_0_rgba(255,255,255,0.08),0_2px_10px_rgba(0,0,0,0.28)]';

  return (
    <div
      className={`relative z-10 flex shrink-0 items-center justify-center gap-1.5 border font-mono font-extrabold leading-none tracking-tight tabular-nums text-emerald-50 ${sizeCls} ${surfaceCls}`}
    >
      <span
        className={`rounded-full bg-emerald-400 shadow-[0_0_8px_rgba(52,211,153,0.85)] ${
          size === 'xl' ? 'h-[7px] w-[7px]' : 'h-[6px] w-[6px]'
        }`}
      />
      <span className="drop-shadow-[0_1px_4px_rgba(0,0,0,0.9)]">
        <SmoothCash value={cash} />
      </span>
    </div>
  );
};

/* ============================================================
   方案 A：现代赛事极简翼形（清晰半透 + 选手专属底色条 + 内侧大号资金 + 名下电力）
   ============================================================ */
const WingPlayerChip: React.FC<{
  player: PlayerView;
  align: 'left' | 'right';
  compact: boolean;
  tight: boolean;
}> = ({ player, align, compact, tight }) => {
  const isRight = align === 'right';

  return (
    <div
      className={`relative flex flex-1 items-center min-w-0 overflow-hidden pb-[5px] ${
        tight ? 'px-2.5 gap-1.5' : compact ? 'px-3 gap-2.5' : 'px-5 gap-3'
      } ${isRight ? 'flex-row-reverse text-right border-l border-white/12' : 'flex-row text-left border-r border-white/12'} ${
        player.defeated ? 'opacity-45 grayscale' : ''
      }`}
      title={`${player.displayName} · ${player.factionCn}`}
    >
      {/* 轻选手色底晕（保持清晰半透，不遮挡底下路过的单位） */}
      <div
        className="absolute inset-0 pointer-events-none opacity-[0.26]"
        style={{ background: `linear-gradient(180deg, transparent 0%, ${player.colorHex} 100%)` }}
      />
      {/* 加厚 5px 阵营底色条 + 1px 暗色上分割线，确保浅色系阵营色在亮地图上也清晰可见 */}
      <div
        className="absolute inset-x-0 bottom-0 z-20 h-[5px] pointer-events-none"
        style={{
          backgroundColor: player.colorHex,
          boxShadow: `0 -1px 0 rgba(0,0,0,0.55), 0 0 8px ${player.colorHex}`
        }}
      />

      {!tight &&
        (player.flagUrl ? (
          <img
            src={player.flagUrl}
            alt={player.factionCn}
            className={`relative z-10 block shrink-0 rounded-[2px] pixelated drop-shadow-[0_1px_3px_rgba(0,0,0,0.85)] ${
              compact ? 'w-[36px] h-[19px]' : 'w-[48px] h-[25px]'
            }`}
          />
        ) : (
          <div className={`relative z-10 shrink-0 rounded-xs bg-slate-800/70 ${compact ? 'w-[36px] h-[19px]' : 'w-[48px] h-[25px]'}`} />
        ))}

      {/* 外侧：选手名 + 蓝框电力情况 */}
      <div className={`relative z-10 flex flex-1 flex-col gap-1 min-w-0 ${isRight ? 'items-end' : 'items-start'}`}>
        <div
          className={`max-w-full truncate font-extrabold text-white leading-[1.1] tracking-wide drop-shadow-[0_1px_3px_rgba(0,0,0,0.95)] ${
            tight ? 'text-[12.5px]' : compact ? 'text-[14px]' : 'text-[17px]'
          }`}
        >
          {player.displayName}
        </div>
        {tight ? (
          <div className={`flex items-center gap-1 whitespace-nowrap ${isRight ? 'flex-row-reverse' : 'flex-row'}`}>
            <span className="inline-flex items-center gap-1 rounded-[4px] border border-emerald-400/35 bg-black/58 px-1.5 py-[1px] font-mono text-[12px] font-extrabold leading-[15px] text-emerald-100">
              <SmoothCash value={player.cash} />
            </span>
            <PowerBadge player={player} size="xs" showBar={false} />
          </div>
        ) : (
          <PowerBadge player={player} size={compact ? 'md' : 'lg'} />
        )}
      </div>

      {/* 内侧红框：大号醒目资金显示（贴近中央比分舱，左右镜像对称） */}
      {!tight && (
        <ProminentCashBox cash={player.cash} size={compact ? 'lg' : 'xl'} variant="wing" />
      )}
    </div>
  );
};

/* ============================================================
   方案 C：轻透清晰悬浮（三段式镂空顶栏 + 内侧大号资金 + 名下电力）
   ============================================================ */
const FloatingPlayerIsland: React.FC<{
  player: PlayerView;
  align: 'left' | 'right';
  compact: boolean;
}> = ({ player, align, compact }) => {
  const isRight = align === 'right';

  return (
    <div
      data-hud-panel="1"
      className={`relative flex items-center h-[60px] rounded-[10px] border border-white/24 bg-[#080c12]/[0.54] backdrop-blur-[2px] shadow-[0_6px_18px_rgba(0,0,0,0.42),inset_0_1px_0_rgba(255,255,255,0.12)] overflow-hidden ${
        compact ? 'px-2.5 gap-2 max-w-[290px]' : 'px-3.5 gap-3 min-w-[306px]'
      } ${isRight ? 'flex-row-reverse text-right' : 'flex-row text-left'} ${player.defeated ? 'opacity-45 grayscale' : ''}`}
      style={isRight ? { borderRightWidth: 5, borderRightColor: player.colorHex } : { borderLeftWidth: 5, borderLeftColor: player.colorHex }}
      title={`${player.displayName} · ${player.factionCn}`}
    >
      <div
        className="absolute inset-0 pointer-events-none opacity-[0.22]"
        style={{ background: `linear-gradient(180deg, transparent 0%, ${player.colorHex} 100%)` }}
      />

      {player.flagUrl && (
        <img
          src={player.flagUrl}
          alt={player.factionCn}
          className={`relative z-10 block shrink-0 rounded-[2px] pixelated drop-shadow-[0_1px_3px_rgba(0,0,0,0.85)] ${
            compact ? 'w-[32px] h-[17px]' : 'w-[42px] h-[22px]'
          }`}
        />
      )}

      {/* 外侧：选手名 + 电力 */}
      <div className={`relative z-10 flex flex-1 flex-col gap-[3px] min-w-0 ${isRight ? 'items-end' : 'items-start'}`}>
        <div
          className={`max-w-full truncate font-extrabold leading-[1.1] text-white drop-shadow-[0_1px_3px_#000] ${
            compact ? 'text-[13.5px]' : 'text-[15.5px]'
          }`}
        >
          {player.displayName}
        </div>
        <PowerBadge player={player} size={compact ? 'xs' : 'sm'} />
      </div>

      {/* 内侧：大号资金块 */}
      <ProminentCashBox cash={player.cash} size={compact ? 'md' : 'lg'} variant="floating" />
    </div>
  );
};

/* ============================================================
   经典通栏版（同步升级清晰半透 + 内侧大号资金 + 名下电力）
   ============================================================ */
const ClassicPlayerChip: React.FC<{
  player: PlayerView;
  align: 'left' | 'right';
  density: 'roomy' | 'normal' | 'dense' | 'tight';
}> = ({ player, align, density }) => {
  const isRight = align === 'right';

  const flagSize =
    density === 'roomy' ? 'w-[54px] h-[28px]' : density === 'dense' ? 'w-[36px] h-[19px]' : 'w-[46px] h-[24px]';
  const nameSize =
    density === 'roomy' ? 'text-[19px]' : density === 'dense' ? 'text-[14px]' : density === 'tight' ? 'text-[12.5px]' : 'text-[16.5px]';
  const chipPad =
    density === 'roomy'
      ? 'flex-1 px-5 py-2 gap-3.5'
      : density === 'dense'
        ? 'flex-1 px-2.5 py-1.5 gap-2'
        : density === 'tight'
          ? 'flex-1 px-2 py-1 gap-1.5'
          : 'flex-1 px-3.5 py-1.5 gap-2.5';

  return (
    <div
      className={`relative flex items-center min-w-0 overflow-hidden ${chipPad} ${
        isRight ? 'flex-row-reverse text-right border-l border-white/12' : 'flex-row text-left border-r border-white/12'
      } ${player.defeated ? 'opacity-45 grayscale' : ''}`}
      title={`${player.displayName} · ${player.factionCn}`}
    >
      <div
        className="absolute inset-0 pointer-events-none opacity-30"
        style={{ background: `linear-gradient(180deg, transparent 0%, ${player.colorHex} 100%)` }}
      />
      <div
        className="absolute inset-x-0 bottom-0 z-20 h-[4px] pointer-events-none"
        style={{
          backgroundColor: player.colorHex,
          boxShadow: '0 -1px 0 rgba(0,0,0,0.45)'
        }}
      />

      {density !== 'tight' &&
        (player.flagUrl ? (
          <img
            src={player.flagUrl}
            alt={player.factionCn}
            className={`relative z-10 block shrink-0 pixelated drop-shadow-[0_1px_2px_rgba(0,0,0,0.75)] ${flagSize}`}
          />
        ) : (
          <div className={`relative z-10 shrink-0 rounded-xs bg-slate-800/75 ${flagSize}`} />
        ))}

      {/* 外侧：选手名 + 电力 */}
      <div className={`relative z-10 flex flex-1 flex-col gap-1.5 min-w-0 ${isRight ? 'items-end' : 'items-start'}`}>
        <div className={`max-w-full truncate font-bold text-white leading-[1.15] tracking-wide drop-shadow-[0_1px_3px_rgba(0,0,0,0.95)] ${nameSize}`}>
          {player.displayName}
        </div>
        {density === 'tight' ? (
          <div className={`flex flex-col gap-0.5 whitespace-nowrap ${isRight ? 'items-end' : 'items-start'}`}>
            <span className="inline-flex items-center gap-1 rounded border border-emerald-400/35 bg-black/58 px-1.5 py-[1px] font-mono text-[12px] font-extrabold leading-[15px] text-emerald-100">
              <SmoothCash value={player.cash} />
            </span>
            <PowerBadge player={player} size="xs" showBar={false} />
          </div>
        ) : (
          <PowerBadge player={player} size={density === 'dense' ? 'sm' : 'lg'} />
        )}
      </div>

      {/* 内侧：大号资金块 */}
      {density !== 'tight' && (
        <ProminentCashBox
          cash={player.cash}
          size={density === 'roomy' ? 'xl' : density === 'dense' ? 'md' : 'lg'}
          variant="classic"
        />
      )}
    </div>
  );
};

export const TopBar: React.FC<TopBarProps> = ({
  model,
  control,
  variant,
  leftPx,
  topPx,
  widthPx,
  scale = 1,
  ignoreVisibility = false
}) => {
  const perTeam = Math.max(1, model.perTeam);
  const modePill = control.mode_label.trim() || (model.ffa ? 'FFA' : `${model.teamSizes[0]}V${model.teamSizes[1]}`);
  const titleText = control.match_name.trim() || model.mapName;
  const showScoreCenter = ignoreVisibility || control.show_score;
  const scaleStyle: React.CSSProperties =
    scale !== 1 ? { transform: `scale(${scale})`, transformOrigin: 'top left' } : {};

  /* ---------- 方案 A：现代赛事极简翼形（居中悬浮 + 清晰半透 + 选手专属底色条 + 中央不上色） ---------- */
  if (variant === 'wing') {
    const compact = perTeam >= 2;
    const desiredW = perTeam <= 1 ? 1020 : perTeam === 2 ? 1360 : widthPx;
    const shellW = Math.min(widthPx, desiredW);
    const perPlayerW = (shellW - 260) / 2 / perTeam;
    const tight = perPlayerW < 155;

    return (
      <div
        className="absolute flex justify-center pointer-events-none"
        style={{ left: leftPx, top: topPx + 6, width: widthPx, ...scaleStyle }}
      >
        <header
          data-hud-panel="1"
          className="relative flex items-stretch h-[76px] bg-[#090d14]/[0.56] backdrop-blur-[2px] border border-white/18 rounded-b-[14px] shadow-[0_10px_26px_rgba(0,0,0,0.42)] overflow-hidden pointer-events-none"
          style={{
            width: shellW,
            clipPath: 'polygon(0 0, 100% 0, calc(100% - 16px) 100%, 16px 100%)'
          }}
        >
          {/* 左侧 A 队（每位选手自带底部 3px 专属色条） */}
          <div className="flex flex-1 min-w-0 justify-start">
            {model.teams[0].players.map(p => (
              <WingPlayerChip key={`${p.index}:${p.country}`} player={p} align="left" compact={compact} tight={tight} />
            ))}
          </div>

          {/* 中央比分舱（底部干净不上色） */}
          <div
            className={`flex flex-none items-center gap-3.5 px-5 bg-gradient-to-b from-[#04070c]/[0.68] to-[#0a0f18]/[0.56] border-x border-white/14 ${
              showScoreCenter ? '' : 'invisible'
            }`}
          >
            <span className="min-w-[30px] text-center font-mono text-[28px] font-extrabold leading-none text-[#ffd166] drop-shadow-[0_0_10px_rgba(255,209,102,0.38)]">
              {control.score_l}
            </span>
            <div className="flex flex-col items-center gap-1 max-w-[190px]">
              <div className="max-w-[190px] truncate text-[13.5px] font-bold tracking-wide text-white drop-shadow-[0_1px_3px_rgba(0,0,0,0.9)]">
                {titleText}
              </div>
              <div className="flex items-center gap-2 whitespace-nowrap">
                <span className="px-2 py-[1px] rounded-full border border-white/65 font-mono text-[11px] font-bold leading-[15px] tracking-wider text-white">
                  {modePill}
                </span>
                <span className="font-mono text-[13px] font-bold leading-none tracking-wider text-[#bae6fd]">
                  {formatDuration(model.elapsedSec)}
                </span>
                {model.paused && (
                  <span className="px-1.5 py-0.5 rounded bg-amber-400/25 text-[10px] font-bold text-amber-200">暂停</span>
                )}
              </div>
            </div>
            <span className="min-w-[30px] text-center font-mono text-[28px] font-extrabold leading-none text-[#ffd166] drop-shadow-[0_0_10px_rgba(255,209,102,0.38)]">
              {control.score_r}
            </span>
          </div>

          {/* 右侧 B 队 */}
          <div className="flex flex-1 min-w-0 justify-end">
            {model.teams[1].players.map(p => (
              <WingPlayerChip key={`${p.index}:${p.country}`} player={p} align="right" compact={compact} tight={tight} />
            ))}
          </div>
        </header>
      </div>
    );
  }

  /* ---------- 方案 C：轻透清晰悬浮（三段式悬浮，中间镂空透地图） ---------- */
  if (variant === 'floating') {
    const compact = perTeam >= 2;
    return (
      <div
        className="absolute flex items-start justify-center gap-3.5 px-3 pointer-events-none"
        style={{ left: leftPx, top: topPx + 8, width: widthPx, ...scaleStyle }}
      >
        <div className="flex items-center gap-2 min-w-0">
          {model.teams[0].players.map(p => (
            <FloatingPlayerIsland key={`${p.index}:${p.country}`} player={p} align="left" compact={compact} />
          ))}
        </div>

        <div
          data-hud-panel="1"
          className={`flex flex-none items-center gap-3 h-[58px] px-4 rounded-full border border-white/24 bg-[#06090e]/[0.58] backdrop-blur-[2px] shadow-[0_6px_18px_rgba(0,0,0,0.45),inset_0_1px_0_rgba(255,255,255,0.12)] ${
            showScoreCenter ? '' : 'invisible'
          }`}
        >
          <span className="min-w-[24px] text-center font-mono text-[24px] font-extrabold leading-none text-[#ffd166]">
            {control.score_l}
          </span>
          <div className="flex flex-col items-center gap-0.5 max-w-[170px]">
            <div className="max-w-[170px] truncate text-[12px] font-bold text-slate-50 drop-shadow-[0_1px_2px_#000]">
              {titleText}
            </div>
            <div className="flex items-center gap-1.5 whitespace-nowrap">
              <span className="px-1.5 py-[1px] rounded-full bg-white/15 font-mono text-[10px] font-bold leading-[13px] text-white">
                {modePill}
              </span>
              <span className="font-mono text-[12.5px] font-bold leading-none text-[#bae6fd]">
                {formatDuration(model.elapsedSec)}
              </span>
              {model.paused && (
                <span className="px-1 py-0.5 rounded bg-amber-400/25 text-[9px] font-bold text-amber-200">暂停</span>
              )}
            </div>
          </div>
          <span className="min-w-[24px] text-center font-mono text-[24px] font-extrabold leading-none text-[#ffd166]">
            {control.score_r}
          </span>
        </div>

        <div className="flex items-center gap-2 min-w-0">
          {model.teams[1].players.map(p => (
            <FloatingPlayerIsland key={`${p.index}:${p.country}`} player={p} align="right" compact={compact} />
          ))}
        </div>
      </div>
    );
  }

  /* ---------- 经典通栏布局（原版备选，升级清晰半透） ---------- */
  const centerReserve = 290;
  const perPlayerW = (widthPx - centerReserve) / 2 / perTeam;
  const density: 'roomy' | 'normal' | 'dense' | 'tight' =
    perPlayerW < 138 ? 'tight' : perTeam >= 4 ? 'dense' : perTeam <= 2 ? 'roomy' : 'normal';

  return (
    <header
      data-hud-panel="1"
      className="absolute flex items-stretch h-[88px] bg-[#090c10]/[0.62] backdrop-blur-[2px] border-b border-white/18 shadow-[0_8px_24px_rgba(0,0,0,0.45)] overflow-hidden pointer-events-none"
      style={{ left: leftPx, top: topPx, width: widthPx, ...scaleStyle }}
    >
      <div className="flex flex-1 min-w-0 justify-start">
        {model.teams[0].players.map(p => (
          <ClassicPlayerChip key={`${p.index}:${p.country}`} player={p} align="left" density={density} />
        ))}
      </div>

      <div
        className={`flex flex-none items-center gap-4 px-5 bg-gradient-to-b from-[#06080b]/[0.72] to-[#06080b]/[0.58] border-x border-white/14 ${
          showScoreCenter ? '' : 'invisible'
        }`}
      >
        <span className="min-w-[34px] text-center font-mono text-[30px] font-bold leading-none text-[#ffd166] drop-shadow-[0_0_12px_rgba(255,209,102,0.38)]">
          {control.score_l}
        </span>
        <div className="flex flex-col items-center gap-1.5 max-w-[200px]">
          <div className="max-w-[200px] truncate text-[15px] font-bold tracking-wide text-white drop-shadow-[0_1px_3px_rgba(0,0,0,0.85)]">
            {titleText}
          </div>
          <div className="flex items-center gap-2 whitespace-nowrap">
            <span className="px-2.5 py-[1px] rounded-full border-[1.5px] border-white/75 font-mono text-[12px] font-bold leading-[17px] tracking-wider text-white">
              {modePill}
            </span>
            <span className="font-mono text-[14px] font-bold leading-none tracking-wider text-[#cfe0ef]">
              {formatDuration(model.elapsedSec)}
            </span>
            {model.paused && (
              <span className="px-1.5 py-0.5 rounded bg-amber-400/20 text-[10px] font-bold text-amber-300">暂停</span>
            )}
          </div>
        </div>
        <span className="min-w-[34px] text-center font-mono text-[30px] font-bold leading-none text-[#ffd166] drop-shadow-[0_0_12px_rgba(255,209,102,0.38)]">
          {control.score_r}
        </span>
      </div>

      <div className="flex flex-1 min-w-0 justify-end">
        {model.teams[1].players.map(p => (
          <ClassicPlayerChip key={`${p.index}:${p.country}`} player={p} align="right" density={density} />
        ))}
      </div>
    </header>
  );
};
