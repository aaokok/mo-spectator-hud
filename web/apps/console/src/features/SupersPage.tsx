import React, { useMemo, useState } from 'react';
import {
  resolveSuperIconUrl,
  type ControlState,
  type SuperCatalog,
  type SuperCatalogItem
} from '@mo-hud/shared';
import { SwitchRow } from '../components/ui';

type CostGroup = 'cost' | 'free' | 'gain';
type SortMode = 'hud' | 'group' | 'name' | 'rech' | 'rechd';

const COST_CN: Record<CostGroup, string> = { cost: '发射扣款', free: '免费', gain: '返还资金' };
const COST_ORDER: CostGroup[] = ['cost', 'free', 'gain'];

function costGroupOf(it: SuperCatalogItem): CostGroup {
  return it.cost < 0 ? 'cost' : it.cost > 0 ? 'gain' : 'free';
}

function parseRecharge(raw: number | string | undefined): number {
  const n = typeof raw === 'number' ? raw : Number.parseFloat(String(raw ?? ''));
  return Number.isFinite(n) ? n : Number.POSITIVE_INFINITY;
}

function formatRecharge(raw: number | string | undefined): string {
  const minutes = parseRecharge(raw);
  if (!Number.isFinite(minutes) || minutes <= 0) return '—';
  return minutes < 1 ? `${Math.round(minutes * 60)} 秒` : `${minutes} 分钟`;
}

function formatCond(it: SuperCatalogItem): string {
  const money = it.cost < 0 ? `发射扣 $${Math.abs(it.cost)}` : it.cost > 0 ? `发射得 $${it.cost}` : '免费';
  return `${money} · ${it.power ? '需电力' : '不耗电'}`;
}

interface SupersPageProps {
  control: ControlState;
  catalog: SuperCatalog | null;
  onPatchControl: (patch: Partial<ControlState>, toast?: string) => void;
}

export const SupersPage: React.FC<SupersPageProps> = ({ control, catalog, onPatchControl }) => {
  const [query, setQuery] = useState('');
  const [sortMode, setSortMode] = useState<SortMode>('hud');
  const [stateFilter, setStateFilter] = useState<'' | 'prio' | 'hid' | 'mod'>('');
  const [costFilter, setCostFilter] = useState<'' | CostGroup>('');
  const [powerFilter, setPowerFilter] = useState<'' | 'on' | 'off'>('');
  const [selectedId, setSelectedId] = useState<string | null>(null);

  const allItems = catalog?.items ?? [];
  const byId = useMemo(() => new Map(allItems.map(it => [it.id, it])), [allItems]);
  const hiddenSet = useMemo(() => new Set(control.hidden_supers), [control.hidden_supers]);
  const prioMap = useMemo(() => new Map(control.super_priority.map((id, i) => [id, i])), [control.super_priority]);

  // HUD 实际显示顺序：优先队列在前 + 其余按原表顺序
  const orderedAll = useMemo(() => {
    const out: SuperCatalogItem[] = [];
    const seen = new Set<string>();
    for (const id of control.super_priority) {
      const it = byId.get(id);
      if (it && !seen.has(id)) {
        out.push(it);
        seen.add(id);
      }
    }
    for (const it of allItems) {
      if (!seen.has(it.id)) {
        out.push(it);
        seen.add(it.id);
      }
    }
    return out;
  }, [allItems, byId, control.super_priority]);

  const filtered = useMemo(() => {
    const q = query.trim().toUpperCase();
    const list = orderedAll.filter(it => {
      if (
        q &&
        !(
          it.id.toUpperCase().includes(q) ||
          (it.name || '').toUpperCase().includes(q) ||
          (it.uiname || '').toUpperCase().includes(q)
        )
      ) {
        return false;
      }
      if (costFilter && costGroupOf(it) !== costFilter) return false;
      if (powerFilter === 'on' && !it.power) return false;
      if (powerFilter === 'off' && it.power) return false;
      if (stateFilter === 'hid' && !hiddenSet.has(it.id)) return false;
      if (stateFilter === 'prio' && !prioMap.has(it.id)) return false;
      if (stateFilter === 'mod' && !(hiddenSet.has(it.id) || prioMap.has(it.id))) return false;
      return true;
    });

    if (sortMode === 'name') {
      return [...list].sort((a, b) => (a.name || a.id).localeCompare(b.name || b.id, 'en', { sensitivity: 'base' }));
    }
    if (sortMode === 'rech' || sortMode === 'rechd') {
      const dir = sortMode === 'rech' ? 1 : -1;
      return [...list].sort((a, b) => (parseRecharge(a.recharge) - parseRecharge(b.recharge)) * dir);
    }
    if (sortMode === 'group') {
      return [...list].sort(
        (a, b) =>
          COST_ORDER.indexOf(costGroupOf(a)) - COST_ORDER.indexOf(costGroupOf(b)) ||
          (a.name || a.id).localeCompare(b.name || b.id, 'en', { sensitivity: 'base' })
      );
    }
    return list;
  }, [costFilter, hiddenSet, orderedAll, powerFilter, prioMap, query, sortMode, stateFilter]);

  const activeSelectedId = selectedId ?? filtered[0]?.id ?? null;
  const selectedItem = activeSelectedId ? byId.get(activeSelectedId) ?? null : null;

  const toggleHidden = (id: string) => {
    const hid = hiddenSet.has(id);
    const next = hid ? control.hidden_supers.filter(x => x !== id) : [...control.hidden_supers, id];
    onPatchControl({ hidden_supers: next }, hid ? `「${id}」已恢复显示` : `「${id}」已隐藏`);
  };

  const pushToTopPriority = (id: string) => {
    const next = [id, ...control.super_priority.filter(x => x !== id)];
    onPatchControl({ super_priority: next }, `「${id}」已提到优先队列最前`);
  };

  const removePriority = (id: string) => {
    onPatchControl({ super_priority: control.super_priority.filter(x => x !== id) });
  };

  const movePriority = (index: number, delta: -1 | 1) => {
    const target = index + delta;
    if (target < 0 || target >= control.super_priority.length) return;
    const next = [...control.super_priority];
    [next[index], next[target]] = [next[target], next[index]];
    onPatchControl({ super_priority: next });
  };

  const resetAll = () => {
    setQuery('');
    setSortMode('hud');
    setStateFilter('');
    setCostFilter('');
    setPowerFilter('');
    onPatchControl({ super_priority: [], hidden_supers: [] }, '已恢复默认支援技能配置');
  };

  const selectClass =
    'rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs text-slate-700 focus:border-sky-500 focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-sky-500 dark:border-slate-700 dark:bg-slate-950 dark:text-slate-200';

  return (
    <div className="flex h-[calc(100vh-118px)] flex-col overflow-hidden rounded-xl border border-slate-200 bg-white shadow-xs dark:border-slate-800 dark:bg-slate-900/75">
      {/* 顶部总开关（清晰说明仅 1v1 生效，且与单位页独立） */}
      <div className="border-b border-slate-200 bg-slate-50/70 px-4 py-1 dark:border-slate-800 dark:bg-slate-950/50">
        <SwitchRow
          label="支援技能栏（仅 1v1 生效）"
          description="开启后在 1v1 玩家单位格下方显示支援技能，1v1 单位栏自动放宽为 2 列；2v2 及以上不插入"
          badge="OBS + 桌面同步"
          checked={control.show_supers}
          onChange={v => onPatchControl({ show_supers: v })}
        />
      </div>

      {/* 工具栏：搜索 + 排序 + 状态过滤 + 恢复默认 */}
      <search
        aria-label="支援技能筛选"
        className="flex flex-wrap items-center gap-2 border-b border-slate-200 bg-slate-50 px-3.5 py-2.5 dark:border-slate-800 dark:bg-slate-950/60"
      >
        <input
          type="search"
          aria-label="搜索支援技能节名或名称"
          value={query}
          onChange={e => setQuery(e.target.value)}
          placeholder="搜索节名或名称（如 Nuke / Iron / Chrono）"
          spellCheck={false}
          autoCorrect="off"
          autoCapitalize="none"
          className="min-w-[160px] flex-1 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs text-slate-900 focus:border-sky-500 focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-sky-500 dark:border-slate-700 dark:bg-slate-950 dark:text-slate-100"
        />

        <select aria-label="排序方式" value={sortMode} onChange={e => setSortMode(e.target.value as SortMode)} className={selectClass}>
          <option value="hud">排序：HUD 显示顺序</option>
          <option value="group">排序：按费用分组</option>
          <option value="name">排序：名称 A→Z</option>
          <option value="rech">排序：充能短→长</option>
          <option value="rechd">排序：充能长→短</option>
        </select>

        <select
          aria-label="按状态筛选"
          value={stateFilter}
          onChange={e => setStateFilter(e.target.value as typeof stateFilter)}
          className={selectClass}
        >
          <option value="">状态：全部</option>
          <option value="prio">已优先 ({control.super_priority.length})</option>
          <option value="hid">已隐藏 ({control.hidden_supers.length})</option>
          <option value="mod">全部已修改</option>
        </select>

        <button
          type="button"
          onClick={resetAll}
          className="ml-auto rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs text-slate-700 hover:border-slate-400 hover:bg-slate-50 cursor-pointer dark:border-slate-700 dark:bg-slate-900 dark:text-slate-300 dark:hover:border-slate-500 dark:hover:text-white"
        >
          恢复默认
        </button>
      </search>

      {/* 快捷条件筛选芯片（蓝色点亮 = 只看这一类） */}
      <div className="flex flex-wrap items-center gap-x-4 gap-y-1.5 border-b border-slate-200 bg-slate-50/60 px-3.5 py-2 text-[11px] dark:border-slate-800 dark:bg-slate-950/35">
        <div className="flex items-center gap-1">
          <span className="text-[10px] font-medium text-slate-500">费用筛选</span>
          {COST_ORDER.map(code => {
            const on = costFilter === code;
            return (
              <button
                key={code}
                type="button"
                aria-pressed={on}
                onClick={() => setCostFilter(on ? '' : code)}
                className={`rounded-full border px-2.5 py-0.5 transition-colors cursor-pointer ${
                  on
                    ? 'border-sky-400 bg-sky-50 text-sky-700 dark:border-sky-400/60 dark:bg-sky-500/20 dark:text-sky-300'
                    : 'border-slate-300 bg-white text-slate-700 hover:border-sky-500 dark:border-slate-700/80 dark:bg-slate-900 dark:text-slate-300 dark:hover:border-sky-500/60'
                }`}
              >
                {COST_CN[code]}
              </button>
            );
          })}
        </div>

        <div className="flex items-center gap-1">
          <span className="text-[10px] font-medium text-slate-500">电力条件</span>
          {(
            [
              ['on', '需电力'],
              ['off', '不耗电']
            ] as const
          ).map(([code, label]) => {
            const on = powerFilter === code;
            return (
              <button
                key={code}
                type="button"
                aria-pressed={on}
                onClick={() => setPowerFilter(on ? '' : code)}
                className={`rounded-full border px-2.5 py-0.5 transition-colors cursor-pointer ${
                  on
                    ? 'border-sky-400 bg-sky-50 text-sky-700 dark:border-sky-400/60 dark:bg-sky-500/20 dark:text-sky-300'
                    : 'border-slate-300 bg-white text-slate-700 hover:border-sky-500 dark:border-slate-700/80 dark:bg-slate-900 dark:text-slate-300 dark:hover:border-sky-500/60'
                }`}
              >
                {label}
              </button>
            );
          })}
        </div>
      </div>

      {/* 主双栏：左侧自然清单 + 右侧优先队列与详情 */}
      <div
        className={`grid min-h-0 flex-1 grid-cols-1 transition-opacity lg:grid-cols-[1fr_310px] ${
          control.show_supers ? 'opacity-100' : 'opacity-65'
        }`}
      >
        {/* 左侧清单 */}
        <div className="flex min-h-0 flex-col border-r border-slate-200 dark:border-slate-800">
          <div className="flex-1 space-y-1 overflow-y-auto p-2.5">
            {filtered.map((it, idx) => {
              const hid = hiddenSet.has(it.id);
              const rank = prioMap.get(it.id);
              const selected = it.id === activeSelectedId;
              const prevGroup = idx > 0 ? costGroupOf(filtered[idx - 1]) : null;
              const curGroup = costGroupOf(it);
              const belowFold = idx >= 16;

              return (
                <React.Fragment key={it.id}>
                  {sortMode === 'group' && curGroup !== prevGroup && (
                    <div className="sticky top-0 z-10 bg-white/95 px-2 pt-2.5 pb-1 text-[11px] font-semibold text-slate-500 dark:bg-slate-900/95 dark:text-slate-400">
                      {COST_CN[curGroup]}
                    </div>
                  )}
                  <div
                    onClick={() => setSelectedId(it.id)}
                    className={`flex items-center gap-2.5 rounded-lg border px-2 py-1.5 transition-colors cursor-pointer ${
                      belowFold ? 'deferred-list-row ' : ''
                    }${
                      selected
                        ? 'border-sky-400 bg-sky-50/90 dark:border-sky-500/50 dark:bg-sky-500/10'
                        : hid
                          ? 'border-transparent bg-rose-50/60 opacity-75 hover:border-slate-300 dark:bg-rose-950/15 dark:opacity-65 dark:hover:border-slate-700'
                          : 'border-transparent hover:border-slate-200 hover:bg-slate-50 dark:hover:border-slate-700/80 dark:hover:bg-slate-800/40'
                    }`}
                  >
                    <button
                      type="button"
                      onClick={e => {
                        e.stopPropagation();
                        setSelectedId(it.id);
                      }}
                      aria-current={selected ? 'true' : undefined}
                      className="flex min-w-0 flex-1 items-center gap-2.5 rounded text-left cursor-pointer focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-sky-500"
                    >
                      <img
                        src={resolveSuperIconUrl(it.id)}
                        alt={it.name || it.id}
                        width={42}
                        height={34}
                        decoding="async"
                        loading={belowFold ? 'lazy' : 'eager'}
                        className="h-[34px] w-[42px] shrink-0 rounded-[3px] bg-slate-900 pixelated"
                      />
                      <div className="min-w-0 flex-1">
                        <div className="flex items-center gap-1.5">
                          <span className="truncate font-mono text-xs font-semibold text-slate-900 dark:text-slate-100">
                            {it.id}
                          </span>
                          {rank !== undefined && (
                            <span className="shrink-0 rounded bg-amber-100 px-1.5 py-0.5 text-[10px] font-semibold text-amber-800 dark:bg-amber-500/20 dark:text-amber-300">
                              优先 #{rank + 1}
                            </span>
                          )}
                          {hid && (
                            <span className="shrink-0 rounded bg-rose-100 px-1.5 py-0.5 text-[10px] text-rose-700 dark:bg-rose-500/20 dark:text-rose-300">
                              不显示
                            </span>
                          )}
                          {!it.power && (
                            <span className="shrink-0 rounded bg-emerald-100 px-1.5 py-0.5 text-[10px] text-emerald-700 dark:bg-emerald-500/15 dark:text-emerald-300">
                              不耗电
                            </span>
                          )}
                        </div>
                        <div className="mt-0.5 truncate text-[10px] text-slate-500 dark:text-slate-400">
                          {it.name || it.uiname || '—'} · {formatCond(it)} · 充能 {formatRecharge(it.recharge)}
                        </div>
                      </div>
                    </button>

                    <div className="flex shrink-0 items-center gap-1">
                      <button
                        type="button"
                        onClick={e => {
                          e.stopPropagation();
                          if (rank === 0) removePriority(it.id);
                          else pushToTopPriority(it.id);
                        }}
                        className={`rounded border px-2 py-1 text-[11px] cursor-pointer ${
                          rank !== undefined
                            ? 'border-amber-400 bg-amber-50 text-amber-800 hover:bg-amber-100 dark:border-amber-500/50 dark:bg-amber-500/15 dark:text-amber-300 dark:hover:bg-amber-500/25'
                            : 'border-slate-300 bg-white text-slate-700 hover:border-sky-500 hover:text-sky-700 dark:border-slate-700 dark:bg-slate-900 dark:text-slate-300 dark:hover:border-sky-500 dark:hover:text-white'
                        }`}
                      >
                        {rank === 0 ? '移出优先' : rank !== undefined ? '置顶' : '优先'}
                      </button>
                      <button
                        type="button"
                        onClick={e => {
                          e.stopPropagation();
                          toggleHidden(it.id);
                        }}
                        className={`rounded border px-2 py-1 text-[11px] cursor-pointer ${
                          hid
                            ? 'border-emerald-400 bg-emerald-50 text-emerald-700 hover:bg-emerald-100 dark:border-emerald-500/50 dark:bg-emerald-500/15 dark:text-emerald-300 dark:hover:bg-emerald-500/25'
                            : 'border-slate-300 bg-white text-slate-700 hover:border-rose-400 hover:text-rose-700 dark:border-slate-700 dark:bg-slate-900 dark:text-slate-300 dark:hover:border-rose-500 dark:hover:text-rose-200'
                        }`}
                      >
                        {hid ? '恢复' : '隐藏'}
                      </button>
                    </div>
                  </div>
                </React.Fragment>
              );
            })}
            {filtered.length === 0 && (
              <div className="py-12 text-center text-xs text-slate-500">没有匹配的支援技能，请调整筛选条件</div>
            )}
          </div>

          <div className="flex items-center gap-3 border-t border-slate-200 bg-slate-50 px-3.5 py-2 font-mono text-[11px] text-slate-500 dark:border-slate-800 dark:bg-slate-950/60 dark:text-slate-400">
            <span>
              显示 <b className="text-slate-900 dark:text-slate-200">{filtered.length}</b> / {allItems.length}
            </span>
            <span>
              优先 <b className="text-amber-600 dark:text-amber-300">{control.super_priority.length}</b>
            </span>
            <span>
              隐藏 <b className="text-rose-600 dark:text-rose-300">{control.hidden_supers.length}</b>
            </span>
          </div>
        </div>

        {/* 右侧抽屉：可调顺序的优先队列 + 选中技能详情 */}
        <aside className="flex min-h-0 flex-col space-y-4 overflow-y-auto bg-slate-50/75 p-3.5 dark:bg-slate-950/45">
          {/* 1. 优先显示队列（支持 ↑ ↓ ✕ 实时调序） */}
          <div className="rounded-lg border border-slate-200 bg-white p-3 shadow-2xs dark:border-slate-800 dark:bg-slate-900/70">
            <div className="mb-2 flex items-center justify-between">
              <span className="text-xs font-semibold text-amber-700 dark:text-amber-300">
                优先显示队列 ({control.super_priority.length})
              </span>
              {control.super_priority.length > 0 && (
                <button
                  type="button"
                  onClick={() => onPatchControl({ super_priority: [] }, '已清空技能优先队列')}
                  className="text-[10px] text-slate-500 hover:text-rose-600 cursor-pointer dark:text-slate-400 dark:hover:text-rose-300"
                >
                  清空
                </button>
              )}
            </div>
            {control.super_priority.length === 0 ? (
              <p className="text-[11px] leading-relaxed text-slate-500">
                尚未设置优先顺序，默认按游戏引擎输出顺序显示；点击左侧「优先」即可加入并用 ↑ ↓ 调整前后次序。
              </p>
            ) : (
              <div className="max-h-60 space-y-1 overflow-y-auto">
                {control.super_priority.map((id, idx) => {
                  const it = byId.get(id);
                  return (
                    <div
                      key={id}
                      onClick={() => setSelectedId(id)}
                      className="flex items-center gap-2 rounded border border-slate-200 bg-slate-50 px-2 py-1 hover:border-slate-300 cursor-pointer dark:border-slate-800 dark:bg-slate-950/75 dark:hover:border-slate-700"
                    >
                      <button
                        type="button"
                        onClick={e => {
                          e.stopPropagation();
                          setSelectedId(id);
                        }}
                        className="flex min-w-0 flex-1 items-center gap-2 rounded text-left cursor-pointer focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-sky-500"
                      >
                        <span className="w-4 font-mono text-[10px] font-bold text-amber-600 dark:text-amber-300">
                          {idx + 1}
                        </span>
                        <img
                          src={resolveSuperIconUrl(id)}
                          alt={id}
                          width={28}
                          height={22}
                          decoding="async"
                          className="h-[22px] w-[28px] shrink-0 rounded-[2px] bg-slate-900 pixelated"
                        />
                        <div className="min-w-0 flex-1">
                          <div className="truncate text-[11px] font-medium text-slate-800 dark:text-slate-200">
                            {it?.name || id}
                          </div>
                          <div className="truncate font-mono text-[9px] text-slate-500">{id}</div>
                        </div>
                      </button>
                      <button
                        type="button"
                        aria-label={`上移 ${it?.name || id}`}
                        disabled={idx === 0}
                        onClick={e => {
                          e.stopPropagation();
                          movePriority(idx, -1);
                        }}
                        className="rounded px-1 text-[11px] text-slate-500 hover:bg-slate-200 hover:text-slate-900 disabled:opacity-25 cursor-pointer dark:text-slate-400 dark:hover:bg-slate-800 dark:hover:text-white"
                      >
                        ↑
                      </button>
                      <button
                        type="button"
                        aria-label={`下移 ${it?.name || id}`}
                        disabled={idx === control.super_priority.length - 1}
                        onClick={e => {
                          e.stopPropagation();
                          movePriority(idx, 1);
                        }}
                        className="rounded px-1 text-[11px] text-slate-500 hover:bg-slate-200 hover:text-slate-900 disabled:opacity-25 cursor-pointer dark:text-slate-400 dark:hover:bg-slate-800 dark:hover:text-white"
                      >
                        ↓
                      </button>
                      <button
                        type="button"
                        aria-label={`移除优先技能 ${it?.name || id}`}
                        onClick={e => {
                          e.stopPropagation();
                          removePriority(id);
                        }}
                        className="rounded px-1 text-[11px] text-slate-500 hover:bg-rose-100 hover:text-rose-600 cursor-pointer dark:text-slate-400 dark:hover:bg-rose-500/20 dark:hover:text-rose-300"
                      >
                        ✕
                      </button>
                    </div>
                  );
                })}
              </div>
            )}
          </div>

          {/* 2. 选中技能详情 */}
          {selectedItem && (
            <div className="rounded-lg border border-slate-200 bg-white p-3 shadow-2xs dark:border-slate-800 dark:bg-slate-900/70">
              <div className="mb-2 font-mono text-[10px] uppercase tracking-wider text-slate-500">技能详情</div>
              <div className="mb-2.5 flex items-center gap-3">
                <div className="grid h-[58px] w-[72px] shrink-0 place-items-center rounded-lg border border-slate-300 bg-slate-900 dark:border-slate-700 dark:bg-slate-950">
                  <img
                    src={resolveSuperIconUrl(selectedItem.id)}
                    alt={selectedItem.name || selectedItem.id}
                    width={60}
                    height={48}
                    decoding="async"
                    className="h-[48px] w-[60px] pixelated"
                  />
                </div>
                <div className="min-w-0">
                  <div className="truncate text-sm font-bold text-slate-900 dark:text-slate-100">
                    {selectedItem.name || selectedItem.id}
                  </div>
                  <div className="truncate font-mono text-[11px] text-slate-500 dark:text-slate-400">
                    {selectedItem.id}
                  </div>
                  <div
                    className={`mt-0.5 text-[11px] font-medium ${
                      hiddenSet.has(selectedItem.id)
                        ? 'text-rose-600 dark:text-rose-400'
                        : 'text-emerald-600 dark:text-emerald-400'
                    }`}
                  >
                    {hiddenSet.has(selectedItem.id) ? '不显示' : '正常显示'}
                  </div>
                </div>
              </div>
              <div className="space-y-1 border-t border-slate-200 pt-2 text-[11px] dark:border-slate-800">
                <div className="flex justify-between gap-2">
                  <span className="text-slate-500">发射条件</span>
                  <span className="text-slate-700 dark:text-slate-300">{formatCond(selectedItem)}</span>
                </div>
                <div className="flex justify-between gap-2">
                  <span className="text-slate-500">充能时间</span>
                  <span className="font-mono text-slate-700 dark:text-slate-300">
                    {formatRecharge(selectedItem.recharge)}
                  </span>
                </div>
                <div className="flex justify-between gap-2">
                  <span className="text-slate-500">CSF 键名</span>
                  <span className="truncate font-mono text-slate-600 dark:text-slate-400">
                    {selectedItem.uiname || '—'}
                  </span>
                </div>
              </div>
              <div className="mt-3 grid grid-cols-2 gap-1.5">
                <button
                  type="button"
                  disabled={prioMap.get(selectedItem.id) === 0}
                  onClick={() => pushToTopPriority(selectedItem.id)}
                  className="rounded-lg border border-slate-300 bg-slate-50 py-1.5 text-xs text-slate-700 hover:border-amber-500 hover:bg-white disabled:opacity-40 cursor-pointer dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200"
                >
                  {prioMap.get(selectedItem.id) === 0 ? '已在最前' : '提到最前'}
                </button>
                <button
                  type="button"
                  onClick={() => toggleHidden(selectedItem.id)}
                  className="rounded-lg border border-slate-300 bg-slate-50 py-1.5 text-xs text-slate-700 hover:border-rose-500 hover:bg-white cursor-pointer dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200"
                >
                  {hiddenSet.has(selectedItem.id) ? '恢复显示' : '不显示'}
                </button>
              </div>
            </div>
          )}
        </aside>
      </div>
    </div>
  );
};
