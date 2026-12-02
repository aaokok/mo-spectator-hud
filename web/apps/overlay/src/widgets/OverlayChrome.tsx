import React from 'react';
import { PHASE_CN, type CursorPoint } from '@mo-hud/shared';

interface OverlayChromeProps {
  cursor: CursorPoint;
  showCursor: boolean;
  stale: boolean;
  isLocalWindow: boolean;
  showWaitHint: boolean;
  waitingPhase: string | null;
}

export const OverlayChrome: React.FC<OverlayChromeProps> = ({
  cursor,
  showCursor,
  stale,
  isLocalWindow,
  showWaitHint,
  waitingPhase
}) => {
  return (
    <>
      {/* 遮挡光标指示器（top-0 left-0 锚定视口原点，高对比纯白圆点+细暗影外廓） */}
      {showCursor && cursor.on && (
        <div
          className="fixed top-0 left-0 pointer-events-none z-50 w-3.5 h-3.5 -ml-[7px] -mt-[7px] rounded-full border-2 border-white bg-white/45 shadow-[0_0_6px_rgba(255,255,255,0.95),0_0_2px_rgba(0,0,0,0.95)]"
          style={{ transform: `translate3d(${cursor.x}px, ${cursor.y}px, 0)` }}
        />
      )}

      {/* 数据停滞告警 */}
      {stale && (
        <div className="fixed top-20 left-1/2 -translate-x-1/2 z-40 px-3 py-1 rounded bg-rose-950/90 border border-rose-500/80 text-rose-200 text-xs font-semibold shadow-lg pointer-events-none">
          HUD 数据已停止更新
        </div>
      )}

      {/* 等待对局提示（仅本地窗口生效，OBS 浏览器源始终全透明） */}
      {waitingPhase && isLocalWindow && showWaitHint && (
        <div className="fixed top-6 left-1/2 -translate-x-1/2 z-30 px-4 py-1.5 rounded-full bg-slate-950/80 border border-slate-700/80 text-slate-300 text-xs tracking-wide shadow-lg pointer-events-none">
          MO Spectator HUD V2 · {PHASE_CN[waitingPhase] ?? '等待进入对局…'}
        </div>
      )}
    </>
  );
};
