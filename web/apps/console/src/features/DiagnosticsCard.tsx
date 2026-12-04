import React, { useCallback, useEffect, useState } from 'react';
import {
  hudApi,
  type DiagnosticsConfigPatch,
  type DiagnosticsMode,
  type DiagnosticsStatus
} from '@mo-hud/shared';
import { SectionCard, StatusPill, SwitchRow } from '../components/ui';

interface DiagnosticsCardProps {
  onToast?: (msg: string) => void;
  refreshSignal?: number;
}

const MODE_OPTIONS: ReadonlyArray<{ value: DiagnosticsMode; label: string; hint: string }> = [
  { value: 'events', label: '关键事件（推荐）', hint: '开局/阵营变化/异常 + 10s 低频关键帧' },
  { value: 'full', label: '高频精录', hint: '每 500ms 记录变化帧，用于深度排障' },
  { value: 'off', label: '关闭自动落盘', hint: '仅保留内存黑匣子缓冲，支持随时手动抓拍' }
];

const KIND_LABELS: Record<string, { label: string; tone: 'info' | 'ok' | 'warn' }> = {
  match: { label: '对局流', tone: 'info' },
  capture: { label: '抓拍包', tone: 'warn' },
  replay: { label: '单帧回放', tone: 'ok' }
};

function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
}

export const DiagnosticsCard: React.FC<DiagnosticsCardProps> = ({ onToast, refreshSignal }) => {
  const [status, setStatus] = useState<DiagnosticsStatus | null>(null);
  const [note, setNote] = useState('');
  const [capturing, setCapturing] = useState(false);
  const [saving, setSaving] = useState(false);

  const loadStatus = useCallback(() => {
    hudApi.getDiagnosticsStatus().then(setStatus).catch(() => undefined);
  }, []);

  useEffect(() => {
    loadStatus();
    const id = setInterval(loadStatus, 4000);
    return () => clearInterval(id);
  }, [loadStatus, refreshSignal]);

  const patchConfig = async (patch: DiagnosticsConfigPatch, toastText?: string) => {
    setSaving(true);
    try {
      const updated = await hudApi.updateDiagnosticsConfig(patch);
      setStatus(updated);
      if (toastText) onToast?.(toastText);
    } catch {
      onToast?.('诊断配置更新失败');
    } finally {
      setSaving(false);
    }
  };

  const handleCapture = async () => {
    setCapturing(true);
    try {
      const res = await hudApi.captureDiagnostics({
        note: note.trim(),
        include_ring_buffer: true,
        export_replay: true
      });
      setNote('');
      loadStatus();
      onToast?.(
        res.replay_file
          ? `抓拍成功（${res.frame_count} 帧），已生成回放 ${res.replay_file}`
          : `抓拍成功（${res.frame_count} 帧）`
      );
    } catch {
      onToast?.('当前暂无可抓拍的快照帧');
    } finally {
      setCapturing(false);
    }
  };

  const handleOpenDir = () => {
    hudApi.openDiagnosticsDir().catch(() => onToast?.('无法打开诊断目录'));
  };

  const handleLoadReplay = async (fileName: string) => {
    try {
      await hudApi.setFeedMode('file', undefined, fileName);
      onToast?.(`已切换至回放文件：${fileName}`);
    } catch {
      onToast?.(`加载回放失败：${fileName}`);
    }
  };

  const cfg = status?.config;
  const maxBytes = (cfg?.max_total_mb ?? 50) * 1024 * 1024;
  const usagePct = maxBytes > 0 ? Math.min(100, Math.round(((status?.total_bytes ?? 0) / maxBytes) * 100)) : 0;

  return (
    <SectionCard
      title="快照诊断录制"
      subtitle="异步旁路录制关键帧与开局阵营摘要，严格受轮转上限约束，不阻塞实时采集"
      right={
        <div className="flex items-center gap-2">
          <StatusPill
            tone={cfg?.mode === 'off' ? 'info' : cfg?.mode === 'full' ? 'warn' : 'ok'}
            text={cfg?.mode === 'off' ? '仅内存缓冲' : cfg?.mode === 'full' ? '高频精录中' : '事件录制中'}
          />
          <button
            type="button"
            onClick={handleOpenDir}
            className="rounded-lg border border-slate-300 bg-white px-2.5 py-1 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200 dark:hover:bg-slate-700"
          >
            打开目录
          </button>
        </div>
      }
    >
      <div className="space-y-4">
        {/* 模式切换 + 指标摘要 */}
        <div className="grid gap-3 md:grid-cols-3">
          {MODE_OPTIONS.map(opt => {
            const active = (cfg?.mode ?? 'events') === opt.value;
            return (
              <button
                key={opt.value}
                type="button"
                disabled={saving}
                onClick={() => patchConfig({ mode: opt.value }, `录制模式已切换为：${opt.label}`)}
                className={`rounded-lg border px-3 py-2 text-left transition cursor-pointer ${
                  active
                    ? 'border-sky-500 bg-sky-50/80 dark:border-sky-400/70 dark:bg-sky-500/15'
                    : 'border-slate-200 bg-slate-50 hover:bg-slate-100 dark:border-slate-800 dark:bg-slate-950/50 dark:hover:bg-slate-900'
                }`}
              >
                <div className="text-xs font-semibold text-slate-900 dark:text-slate-100">{opt.label}</div>
                <div className="mt-0.5 text-[11px] text-slate-500 dark:text-slate-400">{opt.hint}</div>
              </button>
            );
          })}
        </div>

        {/* 轮转上限与实时占用 */}
        <div className="grid gap-3 rounded-lg border border-slate-200 bg-slate-50 p-3 text-xs sm:grid-cols-4 dark:border-slate-800 dark:bg-slate-950/60">
          <div>
            <div className="text-[11px] text-slate-500 dark:text-slate-400">已录 / 缓冲帧</div>
            <div className="mt-0.5 font-mono font-semibold text-slate-900 dark:text-slate-100">
              {status?.recorded_frames ?? 0} / {status?.ring_buffer_count ?? 0}
              {(status?.dropped_frames ?? 0) > 0 && (
                <span className="ml-1 text-[10px] text-amber-600 dark:text-amber-400">
                  (丢 {status?.dropped_frames})
                </span>
              )}
            </div>
          </div>
          <div>
            <div className="text-[11px] text-slate-500 dark:text-slate-400">磁盘占用 / 配额 ({usagePct}%)</div>
            <div className="mt-0.5 font-mono font-semibold text-slate-900 dark:text-slate-100">
              {formatBytes(status?.total_bytes ?? 0)} / {cfg?.max_total_mb ?? 50} MB
            </div>
          </div>
          <label className="block">
            <span className="text-[11px] text-slate-500 dark:text-slate-400">最多保留局数</span>
            <select
              aria-label="最多保留局数"
              disabled={saving || !cfg}
              value={cfg?.max_match_files ?? 20}
              onChange={e => patchConfig({ max_match_files: Number(e.target.value) }, '已更新保留局数上限')}
              className="mt-0.5 block w-full rounded border border-slate-300 bg-white px-2 py-0.5 font-mono text-xs text-slate-800 dark:border-slate-700 dark:bg-slate-900 dark:text-slate-100"
            >
              {[10, 20, 30, 50].map(n => (
                <option key={n} value={n}>
                  最近 {n} 局
                </option>
              ))}
            </select>
          </label>
          <label className="block">
            <span className="text-[11px] text-slate-500 dark:text-slate-400">总容量上限</span>
            <select
              aria-label="总容量上限"
              disabled={saving || !cfg}
              value={cfg?.max_total_mb ?? 50}
              onChange={e => patchConfig({ max_total_mb: Number(e.target.value) }, '已更新诊断目录容量上限')}
              className="mt-0.5 block w-full rounded border border-slate-300 bg-white px-2 py-0.5 font-mono text-xs text-slate-800 dark:border-slate-700 dark:bg-slate-900 dark:text-slate-100"
            >
              {[20, 50, 100, 200].map(mb => (
                <option key={mb} value={mb}>
                  {mb} MB / {cfg?.retention_days ?? 7} 天
                </option>
              ))}
            </select>
          </label>
        </div>

        <SwitchRow
          label="开局与阵营异动写入运行日志"
          description="每局进入对局或玩家国家/阵营字段变动时，在 mo_hud.log 输出单行摘要，方便直接核对国旗与分队"
          checked={cfg?.log_match_summary ?? true}
          onChange={v => patchConfig({ log_match_summary: v })}
        />

        {/* 一键抓拍现场 */}
        <div className="flex flex-col gap-2 sm:flex-row">
          <input
            type="text"
            aria-label="抓拍备注"
            value={note}
            onChange={e => setNote(e.target.value)}
            placeholder="可选备注，例如：第一局国旗显示异常 / 单位缺失"
            maxLength={200}
            className="flex-1 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs text-slate-900 placeholder:text-slate-400 focus:border-sky-500 focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-sky-500 dark:border-slate-700 dark:bg-slate-900 dark:text-slate-100"
          />
          <button
            type="button"
            disabled={capturing}
            onClick={handleCapture}
            className="shrink-0 rounded-lg bg-sky-600 px-3.5 py-1.5 text-xs font-semibold text-white hover:bg-sky-500 disabled:opacity-50 cursor-pointer dark:bg-sky-500 dark:text-slate-950 dark:hover:bg-sky-400"
          >
            {capturing ? '正在抓拍...' : '一键抓拍现场'}
          </button>
        </div>

        {/* 最近记录文件列表 */}
        {status && status.sessions.length > 0 && (
          <div className="space-y-1.5">
            <div className="flex items-center justify-between text-[11px] font-medium text-slate-500 dark:text-slate-400">
              <span>最近记录文件（共 {status.total_files} 个）</span>
              {status.active_match_file && (
                <span className="truncate font-mono text-[10px] text-sky-600 dark:text-sky-400">
                  当前写入：{status.active_match_file}
                </span>
              )}
            </div>
            <div className="max-h-44 space-y-1 overflow-y-auto rounded-lg border border-slate-200 bg-slate-50 p-2 dark:border-slate-800 dark:bg-slate-950/60">
              {status.sessions.slice(0, 10).map(item => {
                const badge = KIND_LABELS[item.kind] ?? { label: item.kind, tone: 'info' as const };
                return (
                  <div
                    key={`${item.kind}:${item.file_name}`}
                    className="flex items-center justify-between gap-2 rounded px-2 py-1 text-[11px] hover:bg-white dark:hover:bg-slate-900"
                  >
                    <div className="flex min-w-0 items-center gap-2">
                      <StatusPill tone={badge.tone} text={badge.label} />
                      <span className="truncate font-mono text-slate-800 dark:text-slate-200" title={item.file_name}>
                        {item.file_name}
                      </span>
                    </div>
                    <div className="flex shrink-0 items-center gap-2 font-mono text-[10px] text-slate-500 dark:text-slate-400">
                      <span>{formatBytes(item.size_bytes)}</span>
                      <span>{item.updated_at.slice(5)}</span>
                      {item.kind === 'replay' && (
                        <button
                          type="button"
                          onClick={() => handleLoadReplay(item.file_name)}
                          className="rounded border border-emerald-500/40 bg-emerald-500/10 px-1.5 py-0.5 font-sans text-[10px] font-semibold text-emerald-700 hover:bg-emerald-500/20 cursor-pointer dark:text-emerald-300"
                        >
                          回放
                        </button>
                      )}
                    </div>
                  </div>
                );
              })}
            </div>
          </div>
        )}
      </div>
    </SectionCard>
  );
};
