import React from 'react';
import {
  Activity,
  Copy,
  Eye,
  EyeOff,
  LayoutDashboard,
  Monitor,
  Moon,
  RefreshCw,
  Shield,
  Sliders,
  Sun,
  Zap
} from 'lucide-react';
import type { AppStatus } from '@mo-hud/shared';
import { StatusPill } from '../components/ui';

export type ConsoleTab = 'overview' | 'display' | 'units' | 'supers' | 'system';

interface ConsoleShellProps {
  activeTab: ConsoleTab;
  onTabChange: (tab: ConsoleTab) => void;
  theme: 'light' | 'dark';
  onToggleTheme: () => void;
  status: AppStatus | null;
  connected: boolean;
  onToggleOverlay: () => void;
  onCopyObs: () => void;
  onSwitchFeed: (mode: string, mockPerTeam?: number) => void;
  checkingUpdate: boolean;
  onCheckUpdate: () => void;
  children: React.ReactNode;
}

const NAV_ITEMS: { id: ConsoleTab; label: string; icon: React.ReactNode }[] = [
  { id: 'overview', label: '导播总览', icon: <LayoutDashboard className="h-4 w-4" aria-hidden="true" /> },
  { id: 'display', label: '直播画面', icon: <Monitor className="h-4 w-4" aria-hidden="true" /> },
  { id: 'units', label: '单位与特效', icon: <Shield className="h-4 w-4" aria-hidden="true" /> },
  { id: 'supers', label: '支援技能', icon: <Zap className="h-4 w-4" aria-hidden="true" /> },
  { id: 'system', label: '环境与日志', icon: <Activity className="h-4 w-4" aria-hidden="true" /> }
];

export const ConsoleShell: React.FC<ConsoleShellProps> = ({
  activeTab,
  onTabChange,
  theme,
  onToggleTheme,
  status,
  connected,
  onToggleOverlay,
  onCopyObs,
  onSwitchFeed,
  checkingUpdate,
  onCheckUpdate,
  children
}) => {
  const isMock = status?.feed_mode === 'mock';
  const versionLabel = status?.version ? `v${status.version.replace(/^v/i, '')}` : 'v1.0.1';

  return (
    <div className="flex h-screen w-screen overflow-hidden bg-slate-100 text-slate-900 transition-colors duration-150 dark:bg-[#0b0f17] dark:text-slate-100">
      {/* 左侧导航栏 */}
      <aside className="flex w-56 shrink-0 flex-col border-r border-slate-200 bg-white/95 p-3 dark:border-slate-800 dark:bg-slate-950/90">
        <div className="mb-4 px-2 py-1">
          <div className="flex items-center justify-between gap-2 text-sm font-bold tracking-wide text-slate-900 dark:text-slate-100">
            <span className="inline-flex items-center gap-2">
              <Sliders className="h-4 w-4 text-sky-600 dark:text-sky-400" aria-hidden="true" />
              MO HUD
            </span>
            <span className="rounded bg-slate-100 px-1.5 py-0.5 font-mono text-[10px] font-medium text-slate-500 dark:bg-slate-800 dark:text-slate-400">
              {versionLabel}
            </span>
          </div>
          <p className="mt-0.5 text-[11px] text-slate-500 dark:text-slate-400">心灵终结 3.3.6 赛事导播台</p>
        </div>

        <nav aria-label="控制台主导航" className="flex flex-1 flex-col gap-1">
          {NAV_ITEMS.map(item => {
            const active = item.id === activeTab;
            return (
              <button
                key={item.id}
                type="button"
                aria-current={active ? 'page' : undefined}
                onClick={() => onTabChange(item.id)}
                className={`flex items-center gap-2.5 rounded-lg border px-3 py-2 text-sm font-medium transition-colors cursor-pointer ${
                  active
                    ? 'border-sky-500/35 bg-sky-50 text-sky-700 dark:border-sky-500/30 dark:bg-sky-500/15 dark:text-sky-300'
                    : 'border-transparent text-slate-600 hover:bg-slate-100 hover:text-slate-900 dark:text-slate-400 dark:hover:bg-slate-900 dark:hover:text-slate-100'
                }`}
              >
                {item.icon}
                {item.label}
              </button>
            );
          })}
        </nav>

        <div className="mt-3 rounded-lg border border-slate-200 bg-slate-50 p-2.5 text-xs dark:border-slate-800 dark:bg-slate-900/70">
          <div className="mb-1.5 text-slate-500 dark:text-slate-400">数据源模式</div>
          <div className="grid grid-cols-2 gap-1">
            <button
              type="button"
              aria-pressed={!isMock}
              onClick={() => onSwitchFeed('real')}
              className={`rounded border px-2 py-1 font-medium transition-colors cursor-pointer ${
                !isMock
                  ? 'border-emerald-500/40 bg-emerald-50 text-emerald-700 dark:bg-emerald-500/20 dark:text-emerald-300'
                  : 'border-transparent bg-slate-200/70 text-slate-600 hover:bg-slate-200 dark:bg-slate-800 dark:text-slate-400 dark:hover:text-slate-200'
              }`}
            >
              {status?.feed_mode === 'vera' ? 'Rust 遥测' : '实机'}
            </button>
            <button
              type="button"
              aria-pressed={isMock}
              onClick={() => onSwitchFeed('mock', status?.mock_per_team ?? 1)}
              className={`rounded border px-2 py-1 font-medium transition-colors cursor-pointer ${
                isMock
                  ? 'border-amber-500/45 bg-amber-50 text-amber-700 dark:bg-amber-500/20 dark:text-amber-300'
                  : 'border-transparent bg-slate-200/70 text-slate-600 hover:bg-slate-200 dark:bg-slate-800 dark:text-slate-400 dark:hover:text-slate-200'
              }`}
            >
              模拟演示
            </button>
          </div>
          {isMock && (
            <div className="mt-2 flex items-center justify-between gap-1">
              {[1, 2, 3].map(n => (
                <button
                  key={n}
                  type="button"
                  aria-pressed={status?.mock_per_team === n}
                  onClick={() => onSwitchFeed('mock', n)}
                  className={`flex-1 rounded py-0.5 font-mono text-[11px] cursor-pointer ${
                    status?.mock_per_team === n
                      ? 'bg-sky-600 font-bold text-white dark:bg-sky-500 dark:text-slate-950'
                      : 'bg-slate-200/80 text-slate-600 hover:text-slate-900 dark:bg-slate-800 dark:text-slate-400 dark:hover:text-slate-200'
                  }`}
                >
                  {n}v{n}
                </button>
              ))}
            </div>
          )}
        </div>
      </aside>

      {/* 主内容区 */}
      <div className="flex min-w-0 flex-1 flex-col">
        <header className="flex h-14 shrink-0 items-center justify-between border-b border-slate-200 bg-white/90 px-5 dark:border-slate-800 dark:bg-slate-950/60">
          <div className="flex items-center gap-2.5">
            <StatusPill tone={connected ? 'ok' : 'error'} text={connected ? '实时流在线' : '连接断开'} />
            {status && (
              <StatusPill
                tone={status.feed_mode === 'mock' ? 'warn' : status.game_attached ? 'ok' : 'info'}
                text={
                  status.feed_mode === 'mock'
                    ? `Mock ${status.mock_per_team}v${status.mock_per_team}`
                    : status.game_attached
                      ? `${status.feed_mode === 'vera' ? 'vera20k' : 'gamemd'}.exe (PID ${status.game_pid})`
                      : '等待游戏启动'
                }
              />
            )}
          </div>

          <div className="flex items-center gap-2">
            <button
              type="button"
              onClick={onCheckUpdate}
              disabled={checkingUpdate}
              title="查询 GitHub Releases 最新版本（仅检查，不自动下载）"
              className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50 disabled:cursor-wait disabled:opacity-60 cursor-pointer dark:border-slate-700 dark:bg-slate-900 dark:text-slate-200 dark:hover:bg-slate-800"
            >
              <RefreshCw
                className={`h-3.5 w-3.5 text-sky-600 dark:text-sky-400 ${checkingUpdate ? 'animate-spin' : ''}`}
                aria-hidden="true"
              />
              {checkingUpdate ? '检查中…' : '检查更新'}
            </button>
            <button
              type="button"
              onClick={onToggleTheme}
              title={theme === 'light' ? '切换到暗色主题' : '切换到亮色主题'}
              className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer dark:border-slate-700 dark:bg-slate-900 dark:text-slate-200 dark:hover:bg-slate-800"
            >
              {theme === 'light' ? (
                <>
                  <Moon className="h-3.5 w-3.5 text-indigo-500" aria-hidden="true" />
                  暗色
                </>
              ) : (
                <>
                  <Sun className="h-3.5 w-3.5 text-amber-400" aria-hidden="true" />
                  亮色
                </>
              )}
            </button>
            <button
              type="button"
              onClick={onToggleOverlay}
              className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer dark:border-slate-700 dark:bg-slate-900 dark:text-slate-200 dark:hover:bg-slate-800"
            >
              {status?.overlay_visible ? (
                <Eye className="h-3.5 w-3.5 text-emerald-600 dark:text-emerald-400" aria-hidden="true" />
              ) : (
                <EyeOff className="h-3.5 w-3.5 text-slate-400 dark:text-slate-500" aria-hidden="true" />
              )}
              {status?.overlay_visible ? '隐藏浮层' : '显示浮层'}
            </button>
            <button
              type="button"
              onClick={onCopyObs}
              className="inline-flex items-center gap-1.5 rounded-lg bg-sky-600 px-3 py-1.5 text-xs font-semibold text-white hover:bg-sky-500 cursor-pointer dark:bg-sky-500 dark:text-slate-950 dark:hover:bg-sky-400"
            >
              <Copy className="h-3.5 w-3.5" aria-hidden="true" />
              复制 OBS 地址
            </button>
          </div>
        </header>

        <main className="flex-1 overflow-y-auto p-5">{children}</main>
      </div>
    </div>
  );
};
