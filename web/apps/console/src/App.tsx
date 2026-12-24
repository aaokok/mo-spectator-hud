import React, { useEffect, useRef, useState } from 'react';
import {
  createDefaultCustomLayout,
  DEFAULT_EFFECT_SETTINGS,
  hudApi,
  type AppStatus,
  type ControlState,
  type HotkeyConfig,
  type HudSnapshot,
  type SuperCatalog,
  type UnitCatalog,
  type UpdateCheckResult
} from '@mo-hud/shared';
import { ConsoleShell, type ConsoleTab } from './layout/ConsoleShell';
import { OverviewPage } from './features/OverviewPage';
import { DisplayPage } from './features/DisplayPage';
import { UnitsPage } from './features/UnitsPage';
import { SupersPage } from './features/SupersPage';
import { SystemPage } from './features/SystemPage';
import { CustomLayoutEditorModal } from './features/CustomLayoutEditorModal';

const INITIAL_CONTROL: ControlState = {
  show_score: true,
  show_units: true,
  show_queues: true,
  show_supers: true,
  observer_gate: false,
  match_name: 'MO 3.3.6 邀请赛',
  score_l: 0,
  score_r: 0,
  mode_label: '',
  layout_id: 'esports-wing',
  yield_top_left: false,
  auto_hide_on_blur: true,
  cursor_indicator: true,
  cursor_only_when_covered: true,
  show_wait_hint: true,
  hide_queue_on_menu: true,
  enable_unit_effects: true,
  effect_settings: { ...DEFAULT_EFFECT_SETTINGS },
  custom_layout: createDefaultCustomLayout(),
  hidden_count_mode: 'keep',
  unit_priority: ['hero', 'one', 'cnt'],
  pinned_units: [],
  hidden_units: [],
  hidden_tags: [],
  unit_icon_overrides: {},
  super_priority: [],
  hidden_supers: []
};

const THEME_STORAGE_KEY = 'mo-hud-console-theme';
export type ConsoleTheme = 'light' | 'dark';

function loadInitialTheme(): ConsoleTheme {
  try {
    return localStorage.getItem(THEME_STORAGE_KEY) === 'dark' ? 'dark' : 'light';
  } catch {
    return 'light';
  }
}

export const App: React.FC = () => {
  const isStandaloneEditor =
    typeof window !== 'undefined' && new URLSearchParams(window.location.search).get('editor') === '1';
  const [tab, setTab] = useState<ConsoleTab>('overview');
  const [theme, setTheme] = useState<ConsoleTheme>(loadInitialTheme);
  const [snapshot, setSnapshot] = useState<HudSnapshot | null>(null);
  const [connected, setConnected] = useState(false);
  const [control, setControl] = useState<ControlState>(INITIAL_CONTROL);
  const [status, setStatus] = useState<AppStatus | null>(null);
  const [unitCatalog, setUnitCatalog] = useState<UnitCatalog | null>(null);
  const [superCatalog, setSuperCatalog] = useState<SuperCatalog | null>(null);
  const [toast, setToast] = useState<string>('');
  const [editorOpen, setEditorOpen] = useState(false);
  const [checkingUpdate, setCheckingUpdate] = useState(false);
  const [updateDialog, setUpdateDialog] = useState<UpdateCheckResult | null>(null);
  const updateDialogRef = useRef<HTMLDialogElement | null>(null);
  const toastTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null);

  useEffect(() => {
    const root = document.documentElement;
    root.classList.toggle('dark', theme === 'dark');
    try {
      localStorage.setItem(THEME_STORAGE_KEY, theme);
    } catch {
      // 忽略存储不可用
    }
  }, [theme]);

  useEffect(() => {
    return () => {
      if (toastTimerRef.current) clearTimeout(toastTimerRef.current);
    };
  }, []);

  const handleToggleTheme = () => {
    setTheme(prev => (prev === 'light' ? 'dark' : 'light'));
  };

  const showToast = (msg: string) => {
    setToast(msg);
    if (toastTimerRef.current) clearTimeout(toastTimerRef.current);
    toastTimerRef.current = setTimeout(() => {
      setToast(cur => (cur === msg ? '' : cur));
    }, 2400);
  };

  useEffect(() => {
    hudApi.getStatus().then(setStatus).catch(() => undefined);
    hudApi.getControl().then(c => setControl({ ...INITIAL_CONTROL, ...c })).catch(() => undefined);
    hudApi.loadUnitCatalog().then(setUnitCatalog).catch(() => undefined);
    hudApi.loadSuperCatalog().then(setSuperCatalog).catch(() => undefined);

    // 统一单连接 SSE：控制台仅占 1 条 HTTP 连接，为图标资源留足并发通道
    const stopStream = hudApi.subscribeStream({
      cursor: false,
      onSnapshot: env => setSnapshot(env.state),
      onControl: c => setControl({ ...INITIAL_CONTROL, ...c }),
      onStatus: setConnected
    });
    const statusPoll = setInterval(() => {
      hudApi.getStatus().then(setStatus).catch(() => undefined);
    }, 3000);

    return () => {
      stopStream();
      clearInterval(statusPoll);
    };
  }, []);

  const handlePatchControl = (patch: Partial<ControlState>, msg?: string) => {
    setControl(prev => ({ ...prev, ...patch }));
    hudApi
      .patchControl(patch)
      .then(saved => {
        setControl({ ...INITIAL_CONTROL, ...saved });
        if (msg) showToast(msg);
      })
      .catch(() => showToast('配置保存失败'));
  };

  const handleSwitchFeed = (mode: string, mockPerTeam?: number) => {
    hudApi
      .setFeedMode(mode, mockPerTeam)
      .then(st => {
        setStatus(st);
        showToast(mode === 'mock' ? `已切换为模拟演示 (${st.mock_per_team}v${st.mock_per_team})` : '已切换为实机内存采集');
      })
      .catch(() => showToast('数据源切换失败'));
  };

  const handleOverlayChange = (visible?: boolean, topmost?: boolean) => {
    hudApi.setOverlay(visible, topmost).then(setStatus).catch(() => showToast('浮层控制失败'));
  };

  const handleUpdateHotkeys = (hk: Partial<HotkeyConfig>) => {
    hudApi
      .updateHotkeys(hk)
      .then(updated => {
        setStatus(prev => (prev ? { ...prev, hotkeys: updated } : prev));
        showToast(updated.ok ? '热键设置已更新' : updated.error);
      })
      .catch(() => showToast('热键更新失败'));
  };

  useEffect(() => {
    const dlg = updateDialogRef.current;
    if (!dlg) return;
    if (updateDialog && !dlg.open) dlg.showModal();
    else if (!updateDialog && dlg.open) dlg.close();
  }, [updateDialog]);

  const handleCheckUpdate = () => {
    if (checkingUpdate) return;
    setCheckingUpdate(true);
    hudApi
      .checkUpdate(true)
      .then(res => {
        if (!res.ok) {
          showToast(res.error || '检查更新失败');
          return;
        }
        if (res.has_update) {
          setUpdateDialog(res);
        } else {
          showToast(`当前已是最新版本 (v${res.current_version})`);
        }
      })
      .catch(() => showToast('检查更新请求失败'))
      .finally(() => setCheckingUpdate(false));
  };

  const handleCopyObs = () => {
    const url = status?.obs_url ?? `${window.location.origin}/overlay`;
    navigator.clipboard?.writeText(url).then(
      () => showToast(`已复制 OBS 地址：${url}`),
      () => showToast(`OBS 地址：${url}`)
    );
  };

  const handleOpenLayoutEditor = () => {
    const editorUrl = `${window.location.origin}${window.location.pathname}?editor=1`;
    const isWebView2 =
      typeof (window as unknown as { chrome?: { webview?: unknown } }).chrome?.webview !== 'undefined';
    const popup = window.open(editorUrl, 'mo-hud-layout-editor', 'width=1440,height=880,resizable=yes');
    if (popup) {
      popup.focus();
    } else if (!isWebView2) {
      // 外部浏览器拦截弹窗时降级为当前页全屏弹窗；WebView2 宿主会通过独立 LayoutEditorWindow 打开
      setEditorOpen(true);
    }
  };

  if (isStandaloneEditor) {
    return (
      <>
        <CustomLayoutEditorModal
          open
          standalone
          control={control}
          liveSnapshot={snapshot}
          onClose={() => window.close()}
          onSave={handlePatchControl}
        />
        <div
          role="status"
          aria-live="polite"
          aria-atomic="true"
          className="pointer-events-none fixed bottom-5 right-5 z-[60]"
        >
          {toast && (
            <div className="rounded-lg border border-sky-500/50 bg-slate-900/95 px-4 py-2 text-xs font-medium text-sky-200 shadow-xl backdrop-blur-xs">
              {toast}
            </div>
          )}
        </div>
      </>
    );
  }

  return (
    <>
      <ConsoleShell
        activeTab={tab}
        onTabChange={setTab}
        theme={theme}
        onToggleTheme={handleToggleTheme}
        status={status}
        connected={connected}
        onToggleOverlay={() => handleOverlayChange(!(status?.overlay_visible ?? true), undefined)}
        onCopyObs={handleCopyObs}
        onSwitchFeed={handleSwitchFeed}
        checkingUpdate={checkingUpdate}
        onCheckUpdate={handleCheckUpdate}
      >
        {tab === 'overview' && (
          <OverviewPage
            snapshot={snapshot}
            control={control}
            onPatchControl={handlePatchControl}
            onOpenLayoutEditor={handleOpenLayoutEditor}
          />
        )}
        {tab === 'display' && (
          <DisplayPage
            control={control}
            status={status}
            onPatchControl={handlePatchControl}
            onOverlayChange={handleOverlayChange}
            onUpdateHotkeys={handleUpdateHotkeys}
            onOpenLayoutEditor={handleOpenLayoutEditor}
          />
        )}
        {tab === 'units' && (
          <UnitsPage control={control} catalog={unitCatalog} onPatchControl={handlePatchControl} />
        )}
        {tab === 'supers' && (
          <SupersPage control={control} catalog={superCatalog} onPatchControl={handlePatchControl} />
        )}
        {tab === 'system' && <SystemPage onToast={showToast} />}
      </ConsoleShell>

      <CustomLayoutEditorModal
        open={editorOpen}
        control={control}
        liveSnapshot={snapshot}
        onClose={() => setEditorOpen(false)}
        onSave={handlePatchControl}
      />

      <dialog
        ref={updateDialogRef}
        onCancel={() => setUpdateDialog(null)}
        onClick={e => {
          if (e.target === updateDialogRef.current) setUpdateDialog(null);
        }}
        className="m-auto w-full max-w-md rounded-xl border border-slate-200 bg-white p-0 text-slate-900 shadow-2xl backdrop:bg-slate-950/50 backdrop:backdrop-blur-xs dark:border-slate-700 dark:bg-slate-900 dark:text-slate-100"
      >
        {updateDialog && (
          <div className="p-5">
            <div className="flex items-start justify-between gap-3">
              <div>
                <h2 className="text-base font-bold text-slate-900 dark:text-slate-100">发现新版本</h2>
                <p className="mt-1 font-mono text-xs text-sky-600 dark:text-sky-400">
                  v{updateDialog.current_version} → v{updateDialog.latest_version}
                  {updateDialog.prerelease ? ' (预发布)' : ''}
                </p>
              </div>
              {updateDialog.published_at && (
                <span className="text-[11px] text-slate-400">
                  {updateDialog.published_at.slice(0, 10)}
                </span>
              )}
            </div>

            {updateDialog.notes && (
              <pre className="mt-3 max-h-56 overflow-y-auto whitespace-pre-wrap rounded-lg border border-slate-200 bg-slate-50 p-3 font-sans text-xs leading-relaxed text-slate-700 dark:border-slate-800 dark:bg-slate-950/70 dark:text-slate-300">
                {updateDialog.notes}
              </pre>
            )}

            <div className="mt-4 flex items-center justify-end gap-2">
              <button
                type="button"
                onClick={() => setUpdateDialog(null)}
                className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200 dark:hover:bg-slate-700"
              >
                稍后再说
              </button>
              <a
                href={updateDialog.url}
                target="_blank"
                rel="noopener noreferrer"
                onClick={() => setUpdateDialog(null)}
                className="rounded-lg bg-sky-600 px-3.5 py-1.5 text-xs font-semibold text-white hover:bg-sky-500 dark:bg-sky-500 dark:text-slate-950 dark:hover:bg-sky-400"
              >
                前往 GitHub 下载
              </a>
            </div>
          </div>
        )}
      </dialog>

      <div
        role="status"
        aria-live="polite"
        aria-atomic="true"
        className="pointer-events-none fixed bottom-5 right-5 z-50"
      >
        {toast && (
          <div className="rounded-lg border border-sky-500/40 bg-white/95 px-4 py-2 text-xs font-medium text-sky-700 shadow-lg backdrop-blur-xs dark:border-sky-500/50 dark:bg-slate-900/95 dark:text-sky-200 dark:shadow-xl">
            {toast}
          </div>
        )}
      </div>
    </>
  );
};
