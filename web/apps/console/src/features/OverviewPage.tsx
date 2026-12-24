import React, { useEffect, useMemo, useRef, useState } from 'react';
import {
  buildMatchViewModel,
  formatDuration,
  GAME_MODE_CN,
  HUD_LAYOUT_OPTIONS,
  PHASE_CN,
  type ControlState,
  type HudSnapshot
} from '@mo-hud/shared';
import { SectionCard, SwitchRow } from '../components/ui';

interface OverviewPageProps {
  snapshot: HudSnapshot | null;
  control: ControlState;
  onPatchControl: (patch: Partial<ControlState>, toast?: string) => void;
  onOpenLayoutEditor: () => void;
}

export const OverviewPage: React.FC<OverviewPageProps> = ({
  snapshot,
  control,
  onPatchControl,
  onOpenLayoutEditor
}) => {
  const [previewOn, setPreviewOn] = useState(true);
  const iframeRef = useRef<HTMLIFrameElement | null>(null);
  const model = useMemo(() => (snapshot ? buildMatchViewModel(snapshot) : null), [snapshot]);

  // 通过 postMessage 零连接同步预览 iframe（避免预览页额外占用 HTTP SSE 连接）
  useEffect(() => {
    if (!previewOn) return;
    const syncNow = () => {
      const win = iframeRef.current?.contentWindow;
      if (!win) return;
      win.postMessage({ type: 'hud-preview-sync', snapshot, control }, window.location.origin);
    };
    syncNow();
    const onMsg = (ev: MessageEvent) => {
      if (ev.origin === window.location.origin && ev.data?.type === 'hud-preview-ready') {
        syncNow();
      }
    };
    window.addEventListener('message', onMsg);
    return () => window.removeEventListener('message', onMsg);
  }, [previewOn, snapshot, control]);

  const sc = snapshot?.screen;
  const geomSummary = sc?.valid
    ? `${sc.width}×${sc.height}${sc.windowed ? ' 窗口' : ''} · 侧栏 ${sc.sidebar_rect?.[2] ?? 168}px (y=${sc.sidebar_rect?.[1] ?? 158})`
    : '等待真实画面几何';

  return (
    <div className="space-y-4">
      {/* 顶部 4 张实时指标卡 */}
      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <div className="rounded-xl border border-slate-200 bg-white p-3.5 shadow-xs dark:border-slate-800 dark:bg-slate-900/75">
          <div className="text-xs text-slate-500 dark:text-slate-400">当前状态</div>
          <div className="mt-1 text-base font-bold text-slate-900 dark:text-slate-100">
            {PHASE_CN[snapshot?.phase ?? 'no_client'] ?? snapshot?.phase ?? '未连接'}
          </div>
          <div className="truncate font-mono text-[11px] text-slate-500">{geomSummary}</div>
        </div>
        <div className="rounded-xl border border-slate-200 bg-white p-3.5 shadow-xs dark:border-slate-800 dark:bg-slate-900/75">
          <div className="text-xs text-slate-500 dark:text-slate-400">当前地图 / 模式</div>
          <div className="mt-1 truncate text-base font-bold text-slate-900 dark:text-slate-100">
            {model?.ok ? model.mapName : '—'}
          </div>
          <div className="text-[11px] text-slate-500 dark:text-slate-400">
            {snapshot?.ok ? GAME_MODE_CN[snapshot.game_mode] ?? `模式 ${snapshot.game_mode}` : '等待对局'}
          </div>
        </div>
        <div className="rounded-xl border border-slate-200 bg-white p-3.5 shadow-xs dark:border-slate-800 dark:bg-slate-900/75">
          <div className="text-xs text-slate-500 dark:text-slate-400">对局计时 / 逻辑帧</div>
          <div className="mt-1 font-mono text-base font-bold text-sky-600 dark:text-sky-300">
            {snapshot?.ok ? formatDuration(snapshot.elapsed_sec) : '00:00'}
          </div>
          <div className="font-mono text-[11px] text-slate-500 dark:text-slate-400">Frame #{snapshot?.frame ?? 0}</div>
        </div>
        <div className="rounded-xl border border-slate-200 bg-white p-3.5 shadow-xs dark:border-slate-800 dark:bg-slate-900/75">
          <div className="text-xs text-slate-500 dark:text-slate-400">参战规模</div>
          <div className="mt-1 text-base font-bold text-emerald-600 dark:text-emerald-300">
            {model?.ok ? `${model.perTeam}v${model.perTeam}` : '—'}
          </div>
          <div className="text-[11px] text-slate-500 dark:text-slate-400">共 {snapshot?.players?.length ?? 0} 个阵营房</div>
        </div>
      </div>

      {/* 实时浮层小窗预览 */}
      <SectionCard
        title="实时浮层预览"
        subtitle="与桌面透明浮层和 OBS 浏览器源同源（经父窗口零连接同步，不占额外 SSE 通道）"
        right={
          <div className="flex items-center gap-2">
            <select
              aria-label="HUD 布局方案"
              value={
                HUD_LAYOUT_OPTIONS.some(o => o.id === control.layout_id && !o.reserved)
                  ? control.layout_id
                  : 'esports-wing'
              }
              onChange={e => {
                const next = e.target.value;
                if (next === 'custom-reserved') return;
                onPatchControl({ layout_id: next }, '已切换 HUD 布局方案');
              }}
              className="rounded-lg border border-slate-300 bg-white px-2.5 py-1 text-xs font-medium text-slate-700 focus:border-sky-500 focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-sky-500 cursor-pointer dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200"
            >
              {HUD_LAYOUT_OPTIONS.map(opt => (
                <option key={opt.id} value={opt.id} disabled={Boolean(opt.reserved)}>
                  {opt.name}
                </option>
              ))}
            </select>
            <button
              type="button"
              onClick={onOpenLayoutEditor}
              className="rounded-lg border border-sky-500/40 bg-sky-500/10 px-2.5 py-1 text-xs font-semibold text-sky-700 hover:bg-sky-500/20 cursor-pointer dark:text-sky-300"
            >
              编辑画布
            </button>
            <button
              type="button"
              onClick={() => setPreviewOn(v => !v)}
              className="rounded-lg border border-slate-300 bg-slate-50 px-3 py-1 text-xs font-medium text-slate-700 hover:bg-slate-100 cursor-pointer dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200 dark:hover:bg-slate-700"
            >
              {previewOn ? '关闭预览' : '开启预览'}
            </button>
          </div>
        }
      >
        {previewOn ? (
          <div className="relative aspect-video w-full overflow-hidden rounded-lg border border-slate-300 bg-[radial-gradient(circle_at_center,#17253a_0%,#090d16_100%)] dark:border-slate-800">
            <iframe
              ref={iframeRef}
              title="HUD Preview"
              src="/overlay?local=1&nocursor=1&preview=1"
              className="h-full w-full border-0"
            />
          </div>
        ) : (
          <div className="flex h-36 items-center justify-center rounded-lg border border-dashed border-slate-300 text-xs text-slate-500 dark:border-slate-800">
            预览已关闭（零后台渲染消耗）
          </div>
        )}
      </SectionCard>

      <div className="grid gap-4 lg:grid-cols-2">
        <SectionCard title="导播快捷开关" subtitle="点完经 SSE 毫秒级直推全部浮层，无需等待轮询">
          <SwitchRow
            label="比分与赛事标题"
            description="顶栏中央显示局分、计时与赛事名"
            checked={control.show_score}
            onChange={v => onPatchControl({ show_score: v })}
          />
          <SwitchRow
            label="左右战力单位栏"
            description="展示双方 60×48 原生兵种图标与存活数量"
            checked={control.show_units}
            onChange={v => onPatchControl({ show_units: v })}
          />
          <SwitchRow
            label="右侧 6 通道建造队列"
            description="贴合游戏小地图下方建造区，展示队列进度与 Ares 偷科技三态"
            checked={control.show_queues}
            onChange={v => onPatchControl({ show_queues: v })}
          />
          <SwitchRow
            label="支援技能 / 超武栏"
            description="仅 1v1 生效，在单位栏下方展示超武充能、条件告警与运作状态"
            checked={control.show_supers}
            onChange={v => onPatchControl({ show_supers: v })}
          />
        </SectionCard>

        <SectionCard title="本局选手速览" subtitle="基于统一 MO 3.3.6 阵营字典实时渲染">
          {model?.ok ? (
            <div className="space-y-2">
              {[...model.teams[0].players, ...model.teams[1].players].map(p => (
                <div
                  key={p.index}
                  className="flex items-center justify-between rounded-lg border border-slate-200 bg-slate-50 px-3 py-2 text-xs dark:border-slate-800 dark:bg-slate-950/60"
                  style={{ borderLeftWidth: 3, borderLeftColor: p.colorHex }}
                >
                  <div className="flex min-w-0 items-center gap-2">
                    {p.flagUrl && (
                      <img src={p.flagUrl} alt={p.factionCn} width={28} height={16} decoding="async" className="h-4 w-7 rounded-[2px] pixelated" />
                    )}
                    <span className="truncate font-semibold text-slate-900 dark:text-slate-100">{p.displayName}</span>
                    <span className="text-slate-500 dark:text-slate-400">{p.factionCn}</span>
                  </div>
                  <div className="flex shrink-0 items-center gap-3 font-mono">
                    <span className="font-medium text-amber-600 dark:text-amber-300">${p.cash.toLocaleString()}</span>
                    <span className={p.lowPower ? 'font-bold text-rose-600 dark:text-rose-400' : 'text-emerald-600 dark:text-emerald-300'}>
                      ⚡︎ {p.powerUsed}/{p.powerCap}
                    </span>
                  </div>
                </div>
              ))}
            </div>
          ) : (
            <div className="py-8 text-center text-xs text-slate-500">
              暂未进入对局（可在左下角切至「模拟演示」预览 1v1 / 2v2 / 3v3 效果）
            </div>
          )}
        </SectionCard>
      </div>
    </div>
  );
};
