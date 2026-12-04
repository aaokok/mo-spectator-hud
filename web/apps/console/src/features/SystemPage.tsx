import React, { useEffect, useState } from 'react';
import { hudApi, type EnvCheckItem, type LogEntry } from '@mo-hud/shared';
import { SectionCard, StatusPill } from '../components/ui';
import { DiagnosticsCard } from './DiagnosticsCard';

interface SystemPageProps {
  onToast?: (msg: string) => void;
}

export const SystemPage: React.FC<SystemPageProps> = ({ onToast }) => {
  const [subTab, setSubTab] = useState<'env' | 'logs'>('env');
  const [checks, setChecks] = useState<EnvCheckItem[]>([]);
  const [logs, setLogs] = useState<LogEntry[]>([]);
  const [refreshTick, setRefreshTick] = useState(0);

  const refresh = () => {
    hudApi.getEnvCheck().then(setChecks).catch(() => undefined);
    hudApi.getLogs().then(setLogs).catch(() => undefined);
    setRefreshTick(n => n + 1);
  };

  useEffect(() => {
    refresh();
    const id = setInterval(() => {
      if (subTab === 'logs') hudApi.getLogs().then(setLogs).catch(() => undefined);
    }, 2000);
    return () => clearInterval(id);
  }, [subTab]);

  return (
    <div className="space-y-4">
      <div className="flex items-center justify-between">
        <div className="flex gap-2">
          <button
            type="button"
            onClick={() => setSubTab('env')}
            className={`rounded-lg px-3.5 py-1.5 text-xs font-semibold cursor-pointer ${
              subTab === 'env'
                ? 'bg-sky-600 text-white dark:bg-sky-500 dark:text-slate-950'
                : 'border border-slate-300 bg-white text-slate-700 hover:bg-slate-50 dark:border-transparent dark:bg-slate-800 dark:text-slate-300'
            }`}
          >
            运行环境自检
          </button>
          <button
            type="button"
            onClick={() => setSubTab('logs')}
            className={`rounded-lg px-3.5 py-1.5 text-xs font-semibold cursor-pointer ${
              subTab === 'logs'
                ? 'bg-sky-600 text-white dark:bg-sky-500 dark:text-slate-950'
                : 'border border-slate-300 bg-white text-slate-700 hover:bg-slate-50 dark:border-transparent dark:bg-slate-800 dark:text-slate-300'
            }`}
          >
            宿主运行日志 ({logs.length})
          </button>
        </div>

        <button
          type="button"
          onClick={refresh}
          className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs text-slate-700 hover:bg-slate-50 cursor-pointer dark:border-slate-700 dark:bg-slate-900 dark:text-slate-200 dark:hover:bg-slate-800"
        >
          立即刷新
        </button>
      </div>

      {subTab === 'env' ? (
        <div className="space-y-4">
          <DiagnosticsCard onToast={onToast} refreshSignal={refreshTick} />

          <SectionCard title="环境诊断清单" subtitle="检查 WebView2、图标资产、静态词典、本地网关与游戏窗口状态">
            <div className="space-y-2">
              {checks.map(c => {
                const tone = (c.status === 'ok' || c.status === 'warn' || c.status === 'error' ? c.status : 'info') as
                  | 'ok'
                  | 'warn'
                  | 'error'
                  | 'info';
                return (
                  <div
                    key={c.id}
                    className="flex items-start justify-between gap-4 rounded-lg border border-slate-200 bg-slate-50 p-3 dark:border-slate-800 dark:bg-slate-950/60"
                  >
                    <div>
                      <div className="text-sm font-semibold text-slate-900 dark:text-slate-100">{c.name}</div>
                      <div className="mt-0.5 text-xs text-slate-600 dark:text-slate-300">{c.detail}</div>
                      {c.hint && <div className="mt-1 text-[11px] text-slate-500">{c.hint}</div>}
                    </div>
                    <StatusPill tone={tone} text={c.status.toUpperCase()} />
                  </div>
                );
              })}
            </div>
          </SectionCard>
        </div>
      ) : (
        <SectionCard
          title="实时运行日志"
          subtitle="最多保留最近 500 条宿主与内存采集事件"
          right={
            <button
              type="button"
              onClick={() =>
                navigator.clipboard.writeText(logs.map(l => `[${l.ts}] [${l.level}] ${l.message}`).join('\n'))
              }
              className="rounded border border-slate-300 bg-slate-50 px-2.5 py-1 text-xs text-slate-700 hover:bg-slate-100 cursor-pointer dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200 dark:hover:bg-slate-700"
            >
              复制日志
            </button>
          }
        >
          <div className="max-h-[520px] overflow-y-auto rounded-lg border border-slate-200 bg-slate-50 p-3 font-mono text-xs leading-relaxed dark:border-slate-800 dark:bg-slate-950">
            {logs.length === 0 ? (
              <div className="text-slate-500">暂无日志</div>
            ) : (
              logs.map((l, idx) => (
                <div key={idx} className="text-slate-700 dark:text-slate-300">
                  <span className="text-slate-400 dark:text-slate-500">[{l.ts}]</span>{' '}
                  <span className={l.level === 'ERROR' ? 'text-rose-600 dark:text-rose-400' : 'text-sky-600 dark:text-sky-400'}>
                    [{l.level}]
                  </span>{' '}
                  {l.message}
                </div>
              ))
            )}
          </div>
        </SectionCard>
      )}
    </div>
  );
};
