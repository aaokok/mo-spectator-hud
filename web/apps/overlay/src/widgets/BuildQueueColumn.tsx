import React, { useEffect, useState } from 'react';
import {
  getStolenTechPairState,
  isUnitHidden,
  resolveUnitIconUrl,
  STOLEN_TECH_SIDES,
  type ControlState,
  type PlayerView,
  type QueueChannel,
  type UnitCatalog
} from '@mo-hud/shared';
import type { HudThemeVariant } from './TopBar';

const CHANNELS = [
  { key: 'building', label: '建筑', short: '建' },
  { key: 'defense', label: '防御', short: '防' },
  { key: 'infantry', label: '步兵', short: '步' },
  { key: 'vehicle', label: '载具', short: '载' },
  { key: 'navy', label: '海军', short: '海' },
  { key: 'aircraft', label: '飞机', short: '空' }
] as const;

interface BuildQueueColumnProps {
  players: PlayerView[];
  perTeam: number;
  variant: HudThemeVariant;
  control: ControlState;
  catalog: UnitCatalog | null;
  menuOpen: boolean;
  stolenTechEnabled: boolean;
  finishedQueues: Record<string, number>;
  leftPx: number;
  topPx: number;
  widthPx: number;
  heightPx: number;
  scale?: number;
  orientation?: 'vertical' | 'horizontal';
  ignoreVisibility?: boolean;
  queueFinishEnabled?: boolean;
}

const Q_FULL_W = 60;
const Q_FULL_H = 48;
const Q_MIN_W = 32;
const Q_GAP = 3;
const Q_PAD_X = 14;

function calcQueueGeometry(qW: number, perTeam: number) {
  const avail = Math.max(0, qW - Q_PAD_X);
  const fit3 = Math.floor((avail - 2 * Q_GAP) / 3);
  const cands = perTeam <= 2 && fit3 < Q_FULL_W ? [2, 1] : [3, 2, 1];

  let cols = cands[cands.length - 1];
  let cellW = Q_MIN_W;
  for (const c of cands) {
    const fit = Math.floor((avail - (c - 1) * Q_GAP) / c);
    if (fit >= Q_MIN_W) {
      cols = c;
      cellW = Math.min(Q_FULL_W, fit);
      break;
    }
  }
  const cellH = Math.max(24, Math.round((cellW * Q_FULL_H) / Q_FULL_W));
  const k = cellW / Q_FULL_W;
  return {
    cols,
    cellW,
    cellH,
    tagFs: Math.max(7, Math.round(10 * k)),
    idleFs: Math.max(8, Math.round(11 * k))
  };
}

const StolenTechBox: React.FC<{ player: PlayerView; enabled: boolean; compactText: boolean }> = ({
  player,
  enabled,
  compactText
}) => {
  const inf = player.infiltration;
  if (!enabled || !inf.stolen_tech_ok) {
    return (
      <div
        className="mb-[3px] rounded-[5px] border border-[#ffd166]/22 bg-[#ffd166]/[0.03] p-[2px_3px_3px]"
        title={!enabled ? '本局已关闭偷科技' : '未读到 Ares 偷科技账本'}
      >
        <div className="mb-[2px] flex items-center text-[9px] font-bold leading-[11px] tracking-wider text-[#8a99aa]">
          渗透
        </div>
        <div className="grid h-[18px] place-items-center rounded-[3px] border border-dashed border-white/12 bg-[#030508]/40 font-mono text-[10px] text-[#4d5a68]">
          —
        </div>
      </div>
    );
  }

  const mask = inf.stolen_tech >>> 0;
  const states = STOLEN_TECH_SIDES.map(side => ({
    side,
    st: getStolenTechPairState(mask, side.bits)
  }));
  const anyDone = states.some(x => x.st.done);

  return (
    <div
      className={`mb-[3px] rounded-[5px] border p-[2px_3px_3px] ${
        anyDone
          ? 'border-[#5ee08a]/55 bg-gradient-to-t from-[#5ee08a]/12 to-[#5ee08a]/[0.03]'
          : 'border-[#ffd166]/28 bg-gradient-to-t from-[#ffd166]/[0.06] to-[#ffd166]/[0.02]'
      }`}
    >
      <div
        className={`mb-[2px] flex items-center gap-1 text-[9px] font-bold leading-[11px] tracking-wider ${
          anyDone ? 'text-[#8fe0a8]' : 'text-[#d8b264]'
        }`}
      >
        <span>渗透</span>
        <span className="ml-auto flex gap-[2px]">
          {states.map(({ side, st }) => (
            <i
              key={side.key}
              className={`block h-[5px] w-[5px] rounded-[1px] ${st.done ? 'bg-[#5ee08a]' : 'bg-white/15'}`}
            />
          ))}
        </span>
      </div>

      <div className="grid grid-cols-4 gap-[3px]">
        {states.map(({ side, st }) => {
          const boxCls = st.done
            ? 'border-[#5ee08a] bg-[#082a16]/85 shadow-[inset_0_0_0_1px_rgba(94,224,138,0.28),0_0_6px_rgba(80,220,130,0.25)]'
            : st.any
              ? 'border-[#ffaa3c]/95 bg-[#301e04]/75'
              : 'border-dashed border-white/12 bg-[#030508]/65';
          const textCls = st.done ? 'text-[#b6f7c8]' : st.any ? 'text-[#ffcf8a]' : 'text-[#5a6875]';
          const pipColor = st.done ? '#5ee08a' : '#ffaa3c';

          return (
            <div
              key={side.key}
              className={`relative flex h-[21px] min-w-0 items-stretch overflow-hidden rounded-[3px] border ${boxCls}`}
              title={`${side.full} · 科技中心${st.center ? '已渗' : '未渗'} / 建造场${st.yard ? '已渗' : '未渗'}`}
            >
              <span
                className="absolute inset-y-0 left-0 w-[2px]"
                style={{ backgroundColor: side.color, opacity: st.done ? 1 : st.any ? 0.8 : 0.2 }}
              />
              <span
                className={`flex flex-1 min-w-0 items-center justify-center pb-[4px] font-bold leading-none whitespace-nowrap ${textCls}`}
                style={{ fontSize: compactText ? 9 : 10 }}
              >
                {compactText ? side.short : side.label}
              </span>
              <span className="absolute inset-x-[2px] bottom-[1px] flex h-[4px] gap-[2px]">
                <i className="flex-1 rounded-[1px]" style={{ backgroundColor: st.center ? pipColor : 'rgba(255,255,255,0.12)' }} />
                <i className="flex-1 rounded-[1px]" style={{ backgroundColor: st.yard ? pipColor : 'rgba(255,255,255,0.12)' }} />
              </span>
            </div>
          );
        })}
      </div>
    </div>
  );
};

const QueueSlot: React.FC<{
  ch: (typeof CHANNELS)[number];
  q?: QueueChannel;
  useAlt: boolean;
  lowPower: boolean;
  justFinished: boolean;
  variant: HudThemeVariant;
  control: ControlState;
  catalog: UnitCatalog | null;
  cellW: number;
  cellH: number;
  tagFs: number;
  idleFs: number;
}> = React.memo(
  ({ ch, q, useAlt, lowPower, justFinished, variant, control, catalog, cellW, cellH, tagFs, idleFs }) => {
    const active = Boolean(q?.id);
    const hidden = active && q?.id ? isUnitHidden(q.id, control, catalog) : false;
    const baseUrl = active && q?.id ? resolveUnitIconUrl(q.id, catalog, { overrides: control.unit_icon_overrides }) : '';
    const altUrl =
      active && q?.id && useAlt
        ? resolveUnitIconUrl(q.id, catalog, { useAlt: true, overrides: control.unit_icon_overrides })
        : '';
    const targetUrl = altUrl || baseUrl;

    const [imgFailed, setImgFailed] = useState(false);
    const [fallbackBase, setFallbackBase] = useState(false);
    useEffect(() => {
      setImgFailed(false);
      setFallbackBase(false);
    }, [targetUrl]);

    const effectiveUrl = fallbackBase ? baseUrl : targetUrl;
    const tail = q?.next ? q.next.filter(id => !isUnitHidden(id, control, catalog)).length : 0;
    const pct = Math.max(0, Math.min(100, Math.round(q?.pct ?? 0)));
    const finishCls = justFinished ? 'fx-q-finish' : '';

    if (!active) {
      // 方案 C：折叠隐藏空闲通道；方案 A：压暗静音降噪
      if (variant === 'floating') return null;
      const idleCls =
        variant === 'wing'
          ? 'border-dashed border-white/10 bg-[#030508]/30 opacity-40'
          : 'border-dashed border-white/15 bg-[#030508]/45';
      return (
        <div
          className={`relative overflow-hidden rounded-[3px] border ${idleCls} ${finishCls}`}
          style={{ width: cellW, height: cellH }}
          title={`${ch.label} · 空闲`}
        >
          <span
            className="absolute left-[1px] top-[1px] rounded-[2px] bg-black/60 px-[2px] font-mono font-bold text-[#7f8fa1]"
            style={{ fontSize: tagFs, lineHeight: `${tagFs + 3}px` }}
          >
            {ch.short}
          </span>
          <span
            className="absolute inset-0 grid place-items-center font-bold text-[#5f6d7c]"
            style={{ fontSize: idleFs }}
          >
            {ch.label}
          </span>
        </div>
      );
    }

    const stalled = Boolean(q!.suspended || lowPower);

    if (hidden) {
      return (
        <div
          className={`relative overflow-hidden rounded-[3px] border border-[#f85149]/30 ${finishCls}`}
          style={{
            width: cellW,
            height: cellH,
            background:
              'repeating-linear-gradient(45deg, rgba(248,81,73,0.06) 0 6px, rgba(3,5,8,0.45) 6px 12px)'
          }}
          title={`已隐藏单位 · ${pct}%`}
        >
          <span
            className="absolute left-[1px] top-[1px] rounded-[2px] bg-black/60 px-[2px] font-mono font-bold text-[#b07a76]"
            style={{ fontSize: tagFs, lineHeight: `${tagFs + 3}px` }}
          >
            {ch.short}
          </span>
          <span className="absolute inset-0 grid place-items-center text-[11px] font-bold text-[#a86762]">已隐藏</span>
          {tail > 0 && (
            <span
              className="absolute right-[1px] top-[1px] rounded-[2px] bg-black/80 px-[3px] font-mono font-bold text-[#ffd166]"
              style={{ fontSize: tagFs, lineHeight: `${tagFs + 3}px` }}
            >
              {tail + 1}
            </span>
          )}
          <span className="absolute inset-x-0 bottom-0 h-[3px] overflow-hidden bg-black/75">
            {stalled ? (
              <i
                className="block h-full w-full fx-q-stalled transition-[clip-path] duration-300"
                style={{ clipPath: `inset(0 ${100 - pct}% 0 0)` }}
              />
            ) : (
              <i
                className="block h-full w-full origin-left bg-[#7ee787] transition-transform duration-300"
                style={{ transform: `scaleX(${pct / 100})` }}
              />
            )}
          </span>
        </div>
      );
    }

    return (
      <div
        className={`relative overflow-hidden rounded-[3px] border border-white/22 bg-[#030508]/70 ${finishCls}`}
        style={{ width: cellW, height: cellH }}
        title={`${q!.id} · ${pct}%${tail ? ` · 后续 ${tail} 项` : ''}`}
      >
        {effectiveUrl && !imgFailed ? (
          <img
            src={effectiveUrl}
            alt={q!.id}
            draggable={false}
            className="block h-full w-full pixelated"
            onError={() => {
              if (!fallbackBase && altUrl && baseUrl && altUrl !== baseUrl) {
                setFallbackBase(true);
              } else {
                setImgFailed(true);
              }
            }}
          />
        ) : (
          <div className="grid h-full w-full place-items-center bg-[#121820]/90 px-0.5 text-center font-mono text-[9px] font-bold leading-tight text-[#b8c5d4] break-all">
            {q!.id}
          </div>
        )}

        <span
          className="absolute left-[1px] top-[1px] rounded-[2px] bg-black/80 px-[2px] font-mono font-bold text-[#d7e3f0]"
          style={{ fontSize: tagFs, lineHeight: `${tagFs + 3}px` }}
        >
          {ch.short}
        </span>

        {q!.suspended ? (
          <span
            className="absolute right-[1px] top-[1px] rounded-[2px] bg-amber-950/90 px-[3px] font-bold text-amber-300"
            style={{ fontSize: tagFs, lineHeight: `${tagFs + 3}px` }}
          >
            停
          </span>
        ) : tail > 0 ? (
          <span
            className="absolute right-[1px] top-[1px] rounded-[2px] bg-black/85 px-[3px] font-mono font-bold text-[#ffd166]"
            style={{ fontSize: tagFs, lineHeight: `${tagFs + 3}px` }}
          >
            {tail + 1}
          </span>
        ) : null}

        <span className="absolute inset-x-0 bottom-0 h-[3px] overflow-hidden bg-black/75">
          {stalled ? (
            <i
              className="block h-full w-full fx-q-stalled transition-[clip-path] duration-300"
              style={{ clipPath: `inset(0 ${100 - pct}% 0 0)` }}
            />
          ) : (
            <i
              className="block h-full w-full origin-left bg-[#7ee787] shadow-[0_0_6px_rgba(126,231,135,0.5)] transition-transform duration-300"
              style={{ transform: `scaleX(${pct / 100})` }}
            />
          )}
        </span>
      </div>
    );
  }
);

export const BuildQueueColumn: React.FC<BuildQueueColumnProps> = ({
  players,
  perTeam,
  variant,
  control,
  catalog,
  menuOpen,
  stolenTechEnabled,
  finishedQueues,
  leftPx,
  topPx,
  widthPx,
  heightPx,
  scale = 1,
  orientation = 'vertical',
  ignoreVisibility = false,
  queueFinishEnabled = true
}) => {
  if (!ignoreVisibility && !control.show_queues) return null;
  if (!ignoreVisibility && control.hide_queue_on_menu && menuOpen) return null;

  const activePlayers = players.filter(p => !p.defeated);
  if (activePlayers.length === 0) return null;

  const isHoriz = orientation === 'horizontal';
  const perCardW = isHoriz
    ? Math.max(120, Math.floor((widthPx - (activePlayers.length - 1) * 6) / activePlayers.length))
    : widthPx;
  const geom = calcQueueGeometry(perCardW, perTeam);
  const showStolenStrip = !isHoriz && perTeam <= 2;
  const compactTechText = perCardW < 154;
  const now = Date.now();

  const sectionBg = variant === 'floating' || isHoriz ? 'bg-transparent' : 'bg-[#070a0f]/92';
  const cardBg =
    variant === 'floating'
      ? 'rounded-[8px] border border-white/18 bg-[#070a10]/[0.78] backdrop-blur-[3px]'
      : 'rounded-[7px] border border-white/14 bg-[#070a0f]/95';

  return (
    <section
      data-hud-panel="1"
      className={`absolute flex overflow-x-hidden overflow-y-hidden pointer-events-none ${
        isHoriz ? 'flex-row items-stretch gap-[6px]' : 'flex-col gap-[4px]'
      } ${sectionBg}`}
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
        const activeChannelCount = CHANNELS.reduce((acc, ch) => acc + (player.queues?.[ch.key]?.id ? 1 : 0), 0);

        return (
          <div
            key={player.index}
            className={`relative overflow-hidden px-[5px] pt-[3px] pb-[4px] ${
              isHoriz ? 'flex-1 min-w-0' : 'flex-none'
            } ${cardBg}`}
          >
            <div
              className="absolute inset-y-0 left-0 w-[3px] pointer-events-none"
              style={{ background: `linear-gradient(180deg, ${player.colorHex}, transparent 92%)` }}
            />
            {variant === 'classic' && (
              <div
                className="absolute inset-x-0 top-0 h-[2px] pointer-events-none"
                style={{ background: `linear-gradient(90deg, ${player.colorHex}, transparent 88%)` }}
              />
            )}

            {/* 标题行：[A/B] 玩家名 [兵] [车]（重工渗透改为“车”字，小字下笔画更清晰） */}
            <div className="mb-[3px] flex h-[17px] min-w-0 items-center gap-[5px] pl-[2px] overflow-hidden">
              <span
                className="grid h-[15px] w-[15px] flex-none place-items-center rounded-[3px] font-mono text-[10px] font-bold leading-none text-[#0a0d12]"
                style={{ backgroundColor: player.colorHex }}
              >
                {player.teamKey}
              </span>
              <span
                className="min-w-0 flex-1 truncate text-[12px] font-bold leading-none"
                style={{
                  color: `color-mix(in srgb, ${player.colorHex} 72%, #ffffff)`,
                  textShadow: '0 1px 2px rgba(0,0,0,0.85)'
                }}
              >
                {player.displayName}
              </span>

              {player.infiltration.barracks > 0 && (
                <span
                  className="flex-none rounded-[3px] border border-[#ffd166]/65 bg-[#ffd166]/14 px-[3px] text-center text-[10px] font-bold leading-[14px] text-[#ffd166]"
                  title="兵营被渗透：新造步兵直接老兵"
                >
                  兵
                </span>
              )}
              {player.infiltration.war_factory > 0 && (
                <span
                  className="flex-none rounded-[3px] border border-[#5cc8ff]/65 bg-[#5cc8ff]/14 px-[3px] text-center text-[10px] font-bold leading-[14px] text-[#7dd3fc]"
                  title="重工被渗透：新造载具直接老兵"
                >
                  车
                </span>
              )}
            </div>

            {showStolenStrip && (
              <StolenTechBox player={player} enabled={stolenTechEnabled} compactText={compactTechText} />
            )}

            <div
              className="grid justify-center"
              style={{
                gridTemplateColumns: `repeat(${geom.cols}, ${geom.cellW}px)`,
                gap: Q_GAP
              }}
            >
              {CHANNELS.map(ch => {
                const q = player.queues?.[ch.key];
                const useAlt =
                  (ch.key === 'infantry' && player.infiltration.barracks > 0) ||
                  (ch.key === 'vehicle' && player.infiltration.war_factory > 0);
                const justFinished = queueFinishEnabled && (finishedQueues[`${player.index}:${ch.key}`] ?? 0) > now;
                return (
                  <QueueSlot
                    key={ch.key}
                    ch={ch}
                    q={q}
                    useAlt={useAlt}
                    lowPower={player.lowPower}
                    justFinished={justFinished}
                    variant={variant}
                    control={control}
                    catalog={catalog}
                    cellW={geom.cellW}
                    cellH={geom.cellH}
                    tagFs={geom.tagFs}
                    idleFs={geom.idleFs}
                  />
                );
              })}
            </div>

            {variant === 'floating' && activeChannelCount === 0 && (
              <div className="py-1.5 text-center text-[11px] font-semibold text-slate-500">队列空闲</div>
            )}
          </div>
        );
      })}
    </section>
  );
};
