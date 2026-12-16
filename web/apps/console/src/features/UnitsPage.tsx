import React, { useMemo, useState } from 'react';
import {
  CLONE_UNITS,
  isUnitHidden,
  isUnitTagHidden,
  matchesUnitSearch,
  unitChoices,
  unitFormsFor,
  parseUnitCat,
  resolveUnitIconUrl,
  type ControlState,
  type UnitCatalog
} from '@mo-hud/shared';
import { UnitIconPickerModal } from './UnitIconPickerModal';

const CLASS_CN: Record<string, string> = {
  bld: '建筑', def: '防御', inf: '步兵', veh: '载具', shi: '舰船', air: '飞机'
};
const SIDE_CN: Record<string, string> = {
  al: '盟军', sv: '苏军', ep: '厄普西隆', fo: '焚风', multi: '多阵营', gen: '通用'
};
const TAG_CN: Record<string, string> = {
  hero: '英雄', one: '限造1个', clone: '克隆体', sync: '纳米同步', morph: '部署变形'
};
const PRIO_RULE_META: Record<string, { label: string; desc: string }> = {
  hero: { label: '英雄单位', desc: 'Hero=yes（如谭雅/鲍里斯/天秤）' },
  one: { label: '限造 1 个', desc: 'BuildLimit=1 关键单位' },
  cnt: { label: '按数量降序', desc: '其余兵种按存活数量排' }
};
const SIDE_ORDER = ['al', 'sv', 'ep', 'fo', 'multi', 'gen'];
const CLASS_ORDER = ['inf', 'veh', 'shi', 'air', 'bld', 'def'];

const HIDE_CHIP_GROUPS = [
  { group: '按形态隐藏', codes: ['inf', 'veh', 'shi', 'air', 'bld', 'def'], labels: CLASS_CN },
  { group: '按阵营隐藏', codes: ['al', 'sv', 'ep', 'fo'], labels: SIDE_CN },
  { group: '按特征隐藏', codes: ['hero', 'clone', 'sync', 'morph'], labels: TAG_CN }
] as const;

interface UnitsPageProps {
  control: Pick<ControlState,
    'hidden_count_mode' | 'unit_priority' | 'pinned_units' | 'hidden_units' | 'hidden_tags' | 'unit_icon_overrides'>;
  catalog: UnitCatalog | null;
  onPatchControl: (patch: Partial<ControlState>, toast?: string) => void;
}

export const UnitsPage: React.FC<UnitsPageProps> = ({ control, catalog, onPatchControl }) => {
  const [query, setQuery] = useState('');
  const [sideFilter, setSideFilter] = useState('');
  const [clsFilter, setClsFilter] = useState('');
  const [stateFilter, setStateFilter] = useState<'' | 'pin' | 'hid' | 'ovr' | 'mod'>('');
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [pickerId, setPickerId] = useState<string | null>(null);

  const pinnedList = control.pinned_units ?? [];
  const ruleOrder = control.unit_priority.length ? control.unit_priority : ['hero', 'one', 'cnt'];

  const hiddenSet = useMemo(() => new Set(control.hidden_units), [control.hidden_units]);
  const hiddenTagSet = useMemo(() => new Set(control.hidden_tags), [control.hidden_tags]);
  const pinnedMap = useMemo(() => new Map(pinnedList.map((id, i) => [id, i])), [pinnedList]);
  const { unitIds, iconIds } = useMemo(() => unitChoices(catalog), [catalog]);

  const isTagHidden = (id: string) => isUnitTagHidden(id, catalog, control.hidden_tags);
  const hiddenIds = useMemo(() => new Set(unitIds.filter(id => isUnitHidden(id, control, catalog, hiddenSet))),
    [unitIds, catalog, hiddenSet, control.hidden_tags]);

  // 分组过滤列表（自然滚动）
  const grouped = useMemo(() => {
    const map = new Map<string, string[]>();

    for (const id of unitIds) {
      if (!matchesUnitSearch(id, query)) continue;
      const cat = parseUnitCat(catalog?.cats[id]);
      const cls = CLASS_CN[cat.cls] ? cat.cls : 'zz';
      const side = cat.side || 'gen';

      if (clsFilter && cls !== clsFilter) continue;
      if (sideFilter && side !== sideFilter) continue;
      if (stateFilter === 'pin' && !pinnedMap.has(id)) continue;
      if (stateFilter === 'hid' && !hiddenIds.has(id)) continue;
      if (stateFilter === 'ovr' && !control.unit_icon_overrides[id]) continue;
      if (stateFilter === 'mod' && !(pinnedMap.has(id) || hiddenIds.has(id) || control.unit_icon_overrides[id])) continue;

      const key = `${side}|${cls}`;
      const bucket = map.get(key);
      if (bucket) bucket.push(id);
      else map.set(key, [id]);
    }

    return [...map.entries()]
      .sort(([ka], [kb]) => {
        const [sa, ca] = ka.split('|');
        const [sb, cb] = kb.split('|');
        return (
          (SIDE_ORDER.indexOf(sa) === -1 ? 99 : SIDE_ORDER.indexOf(sa)) -
            (SIDE_ORDER.indexOf(sb) === -1 ? 99 : SIDE_ORDER.indexOf(sb)) ||
          (CLASS_ORDER.indexOf(ca) === -1 ? 99 : CLASS_ORDER.indexOf(ca)) -
            (CLASS_ORDER.indexOf(cb) === -1 ? 99 : CLASS_ORDER.indexOf(cb))
        );
      })
      .map(([key, ids]) => {
        const [side, cls] = key.split('|');
        return {
          key,
          title: `${SIDE_CN[side] ?? side} · ${CLASS_CN[cls] ?? '未分类'}`,
          ids
        };
      });
  }, [unitIds, catalog, clsFilter, hiddenIds, control.unit_icon_overrides, pinnedMap, query, sideFilter, stateFilter]);

  const totalShown = useMemo(() => grouped.reduce((s, g) => s + g.ids.length, 0), [grouped]);
  const activeSelectedId = selectedId && grouped.some(group => group.ids.includes(selectedId))
    ? selectedId : grouped[0]?.ids[0] ?? null;
  const activeForms = activeSelectedId ? unitFormsFor(activeSelectedId) : [];

  const toggleHidden = (id: string) => {
    const restoring = hiddenSet.has(id);
    const next = restoring ? control.hidden_units.filter(x => x !== id) : [...control.hidden_units, id];
    const message = !restoring ? '已隐藏' : isTagHidden(id) ? '仍由分类规则隐藏' : '已恢复显示';
    onPatchControl({ hidden_units: next }, `「${id}」${message}`);
  };

  const toggleHideTag = (code: string, label: string) => {
    const off = hiddenTagSet.has(code);
    const next = off ? control.hidden_tags.filter(t => t !== code) : [...control.hidden_tags, code];
    onPatchControl({ hidden_tags: next }, off ? `已取消「${label}」分类隐藏` : `已批量隐藏全部「${label}」`);
  };

  const pinToFront = (id: string) => {
    const next = [id, ...pinnedList.filter(x => x !== id)];
    onPatchControl({ pinned_units: next }, `「${id}」已移至优先队列首位`);
  };

  const removePinned = (id: string) => {
    onPatchControl({ pinned_units: pinnedList.filter(x => x !== id) }, `「${id}」已移出优先队列`);
  };

  const movePinned = (index: number, delta: -1 | 1) => {
    const target = index + delta;
    if (target < 0 || target >= pinnedList.length) return;
    const next = [...pinnedList];
    [next[index], next[target]] = [next[target], next[index]];
    onPatchControl({ pinned_units: next });
  };

  const moveRuleOrder = (index: number, delta: -1 | 1) => {
    const target = index + delta;
    if (target < 0 || target >= ruleOrder.length) return;
    const next = [...ruleOrder];
    [next[index], next[target]] = [next[target], next[index]];
    onPatchControl({ unit_priority: next }, '全局单位排序规则已更新');
  };

  const applyIconOverride = (id: string, value: string) => {
    const next = { ...control.unit_icon_overrides };
    if (!value) delete next[id];
    else next[id] = value;
    onPatchControl({ unit_icon_overrides: next }, value ? `「${id}」图标已替换` : `「${id}」已恢复默认图标`);
    setPickerId(null);
  };

  const resetAll = () => {
    onPatchControl(
      {
        unit_icon_overrides: {},
        hidden_units: [],
        hidden_tags: [],
        hidden_count_mode: 'keep',
        unit_priority: ['hero', 'one', 'cnt'],
        pinned_units: []
      },
      '已恢复默认单位配置'
    );
  };

  const modCount =
    Object.keys(control.unit_icon_overrides).length +
    control.hidden_units.length +
    control.hidden_tags.length +
    pinnedList.length +
    (control.hidden_count_mode === 'drop' ? 1 : 0);

  const selCat = activeSelectedId ? parseUnitCat(catalog?.cats[activeSelectedId]) : null;
  const selIcon = activeSelectedId
    ? resolveUnitIconUrl(activeSelectedId, catalog, { overrides: control.unit_icon_overrides })
    : '';
  const selTagHidden = activeSelectedId ? isTagHidden(activeSelectedId) : false;
  const selIndividuallyHidden = activeSelectedId ? hiddenSet.has(activeSelectedId) : false;
  const selHid = selIndividuallyHidden || selTagHidden;
  const visibilityAction = selTagHidden
    ? (selIndividuallyHidden ? '取消单独隐藏' : '分类隐藏中')
    : (selIndividuallyHidden ? '恢复显示' : '隐藏此单位');
  const selPinRank = activeSelectedId ? pinnedMap.get(activeSelectedId) : undefined;

  const selectClass =
    'rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs text-slate-700 focus:border-sky-500 focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-sky-500 dark:border-slate-700 dark:bg-slate-950 dark:text-slate-200';

  let renderedRowCount = 0;

  return (
    <div className="flex h-[calc(100vh-118px)] flex-col overflow-hidden rounded-xl border border-slate-200 bg-white shadow-xs dark:border-slate-800 dark:bg-slate-900/75">
      {/* 顶部工具栏：搜索 + 筛选 + 计数口径 + 恢复默认 */}
      <search
        aria-label="单位筛选"
        className="flex flex-wrap items-center gap-2 border-b border-slate-200 bg-slate-50 px-3.5 py-2.5 dark:border-slate-800 dark:bg-slate-950/60"
      >
        <input
          type="search"
          aria-label="搜索单位 ID"
          value={query}
          onChange={e => setQuery(e.target.value)}
          placeholder="搜索单位或形态 ID（如 ARCHW）"
          spellCheck={false}
          autoCorrect="off"
          autoCapitalize="none"
          className="min-w-[160px] flex-1 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs text-slate-900 focus:border-sky-500 focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-sky-500 dark:border-slate-700 dark:bg-slate-950 dark:text-slate-100"
        />

        <select aria-label="按阵营筛选" value={sideFilter} onChange={e => setSideFilter(e.target.value)} className={selectClass}>
          <option value="">阵营：全部</option>
          {SIDE_ORDER.map(k => (
            <option key={k} value={k}>
              {SIDE_CN[k]}
            </option>
          ))}
        </select>

        <select aria-label="按形态筛选" value={clsFilter} onChange={e => setClsFilter(e.target.value)} className={selectClass}>
          <option value="">形态：全部</option>
          {CLASS_ORDER.map(k => (
            <option key={k} value={k}>
              {CLASS_CN[k]}
            </option>
          ))}
        </select>

        <select
          aria-label="按状态筛选"
          value={stateFilter}
          onChange={e => setStateFilter(e.target.value as typeof stateFilter)}
          className={selectClass}
        >
          <option value="">状态：全部</option>
          <option value="pin">优先显示 ({pinnedList.length})</option>
          <option value="hid">已隐藏 ({hiddenIds.size})</option>
          <option value="ovr">已换图 ({Object.keys(control.unit_icon_overrides).length})</option>
          <option value="mod">全部已修改</option>
        </select>

        <select
          aria-label="隐藏单位计数口径"
          value={control.hidden_count_mode}
          onChange={e =>
            onPatchControl(
              { hidden_count_mode: e.target.value === 'drop' ? 'drop' : 'keep' },
              e.target.value === 'drop' ? '隐藏单位不再计入 +N' : '隐藏单位仍计入 +N'
            )
          }
          className={selectClass}
        >
          <option value="keep">隐藏计数：保留在 +N</option>
          <option value="drop">隐藏计数：完全剔除</option>
        </select>

        <div className="ml-auto flex items-center gap-2">
          {modCount > 0 && (
            <span className="rounded-full border border-amber-300 bg-amber-50 px-2.5 py-0.5 text-[11px] font-medium text-amber-700 dark:border-amber-500/40 dark:bg-amber-500/10 dark:text-amber-300">
              {modCount} 项已改
            </span>
          )}
          <button
            type="button"
            onClick={resetAll}
            className="rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs text-slate-700 hover:border-slate-400 hover:bg-slate-50 cursor-pointer dark:border-slate-700 dark:bg-slate-900 dark:text-slate-300 dark:hover:border-slate-500 dark:hover:text-white"
          >
            恢复默认
          </button>
        </div>
      </search>

      {/* 批量分类隐藏条（红色横线 = 整类已在浮层隐藏） */}
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1.5 border-b border-slate-200 bg-slate-50/60 px-3.5 py-2 text-[11px] dark:border-slate-800 dark:bg-slate-950/35">
        {HIDE_CHIP_GROUPS.map(g => (
          <div key={g.group} className="flex flex-wrap items-center gap-1">
            <span className="text-[10px] font-medium text-slate-500">{g.group}</span>
            {g.codes.map(code => {
              const off = hiddenTagSet.has(code);
              const label = g.labels[code as keyof typeof g.labels];
              return (
                <button
                  key={code}
                  type="button"
                  aria-pressed={off}
                  onClick={() => toggleHideTag(code, label)}
                  title={off ? `点击恢复显示全部「${label}」` : `点击在浮层中批量隐藏全部「${label}」`}
                  className={`rounded-full border px-2.5 py-0.5 transition-colors cursor-pointer ${
                    off
                      ? 'border-rose-300 bg-rose-50 text-rose-700 line-through dark:border-rose-500/50 dark:bg-rose-500/15 dark:text-rose-300'
                      : 'border-slate-300 bg-white text-slate-700 hover:border-sky-500 hover:text-sky-700 dark:border-slate-700/80 dark:bg-slate-900 dark:text-slate-300 dark:hover:border-sky-500/60 dark:hover:text-white'
                  }`}
                >
                  {label}
                </button>
              );
            })}
          </div>
        ))}
      </div>

      {/* 主双栏：左侧自然分组清单 + 右侧优先队列与详情抽屉 */}
      <div className="grid min-h-0 flex-1 grid-cols-1 lg:grid-cols-[1fr_310px]">
        {/* 左侧自然滚动清单 */}
        <div className="flex min-h-0 flex-col border-r border-slate-200 dark:border-slate-800">
          <div className="flex-1 overflow-y-auto px-2.5 pb-3">
            {grouped.map(group => (
              <div key={group.key}>
                <div className="sticky top-0 z-10 bg-white/95 px-2 pt-3 pb-1.5 text-[11px] font-semibold text-slate-500 backdrop-blur-xs dark:bg-slate-900/95 dark:text-slate-400">
                  {group.title}（{group.ids.length}）
                </div>
                <div className="space-y-1">
                  {group.ids.map(id => {
                    const cat = parseUnitCat(catalog?.cats[id]);
                    const hid = hiddenIds.has(id);
                    const tagHid = hid && !hiddenSet.has(id);
                    const hideAction = tagHid ? '分类隐藏' : !hid ? '隐藏' : isTagHidden(id) ? '取消单独隐藏' : '恢复';
                    const pinRank = pinnedMap.get(id);
                    const hasOvr = Boolean(control.unit_icon_overrides[id]);
                    const isHero = cat.tags.includes('hero') || Boolean(catalog?.heroes.includes(id));
                    const isOne = cat.tags.includes('one');
                    const isSync = Boolean(catalog?.sync?.[id]) || cat.tags.includes('sync');
                    const isClone = Boolean(CLONE_UNITS[id]) || cat.tags.includes('clone');
                    const icon = resolveUnitIconUrl(id, catalog, { overrides: control.unit_icon_overrides });
                    const selected = id === activeSelectedId;
                    const belowFold = renderedRowCount++ >= 16;

                    return (
                      <div
                        key={id}
                        onClick={() => setSelectedId(id)}
                        className={`flex items-center gap-2.5 rounded-lg border px-2 py-1.5 transition-colors cursor-pointer ${
                          belowFold ? 'deferred-list-row ' : ''
                        }${
                          selected
                            ? 'border-sky-400 bg-sky-50/90 dark:border-sky-500/50 dark:bg-sky-500/10'
                            : hid
                              ? 'border-transparent bg-rose-50/60 opacity-75 hover:border-slate-300 dark:bg-rose-950/15 dark:opacity-70 dark:hover:border-slate-700'
                              : 'border-transparent hover:border-slate-200 hover:bg-slate-50 dark:hover:border-slate-700/80 dark:hover:bg-slate-800/40'
                        }`}
                      >
                        <button
                          type="button"
                          onClick={e => {
                            e.stopPropagation();
                            setSelectedId(id);
                          }}
                          aria-current={selected ? 'true' : undefined}
                          className="flex min-w-0 flex-1 items-center gap-2.5 rounded text-left cursor-pointer focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-sky-500"
                        >
                          {icon ? (
                            <img
                              src={icon}
                              alt={id}
                              width={42}
                              height={34}
                              decoding="async"
                              loading={belowFold ? 'lazy' : 'eager'}
                              className="h-[34px] w-[42px] shrink-0 rounded-[3px] bg-slate-900 pixelated"
                            />
                          ) : (
                            <div className="grid h-[34px] w-[42px] shrink-0 place-items-center rounded-[3px] bg-slate-200 font-mono text-[9px] text-slate-500 dark:bg-slate-950">
                              无图
                            </div>
                          )}

                          <div className="min-w-0 flex-1">
                            <div className="flex items-center gap-1.5">
                              <span className="font-mono text-xs font-semibold text-slate-900 dark:text-slate-100">{id}</span>
                              {pinRank !== undefined && (
                                <span className="rounded bg-amber-100 px-1.5 py-0.5 text-[10px] font-semibold text-amber-800 dark:bg-amber-500/20 dark:text-amber-300">
                                  优先 #{pinRank + 1}
                                </span>
                              )}
                              {hid && (
                                <span className="rounded bg-rose-100 px-1.5 py-0.5 text-[10px] text-rose-700 dark:bg-rose-500/20 dark:text-rose-300">
                                  {tagHid ? '分类隐藏' : '已隐藏'}
                                </span>
                              )}
                              {hasOvr && (
                                <span className="rounded bg-purple-100 px-1.5 py-0.5 text-[10px] text-purple-700 dark:bg-purple-500/20 dark:text-purple-300">
                                  已换图
                                </span>
                              )}
                            </div>
                            <div className="mt-0.5 flex flex-wrap items-center gap-1 text-[10px] text-slate-500 dark:text-slate-400">
                              <span>
                                {SIDE_CN[cat.side] ?? '通用'} · {CLASS_CN[cat.cls] ?? '未分类'}
                              </span>
                              {unitFormsFor(id).length > 0 && <span className="font-medium text-sky-700 dark:text-sky-300">· 多形态</span>}
                              {isHero && <span className="font-medium text-amber-600 dark:text-amber-300">· 英雄</span>}
                              {isOne && <span className="font-medium text-sky-600 dark:text-sky-300">· 限1</span>}
                              {isSync && <span className="font-medium text-cyan-700 dark:text-cyan-300">· 纳米同步</span>}
                              {isClone && <span className="font-medium text-indigo-600 dark:text-indigo-300">· 复制体</span>}
                            </div>
                          </div>
                        </button>

                        {/* 明确的操作按钮：优先 / 换图 / 隐藏 */}
                        <div className="flex shrink-0 items-center gap-1">
                          <button
                            type="button"
                            onClick={e => {
                              e.stopPropagation();
                              if (pinRank === 0) removePinned(id);
                              else pinToFront(id);
                            }}
                            title={pinRank === 0 ? '移出优先队列' : '移至优先队列首位'}
                            className={`rounded border px-2 py-1 text-[11px] cursor-pointer ${
                              pinRank !== undefined
                                ? 'border-amber-400 bg-amber-50 text-amber-800 hover:bg-amber-100 dark:border-amber-500/50 dark:bg-amber-500/15 dark:text-amber-300 dark:hover:bg-amber-500/25'
                                : 'border-slate-300 bg-white text-slate-700 hover:border-sky-500 hover:text-sky-700 dark:border-slate-700 dark:bg-slate-900 dark:text-slate-300 dark:hover:border-sky-500 dark:hover:text-white'
                            }`}
                          >
                            {pinRank === 0 ? '取消优先' : pinRank !== undefined ? '置顶' : '优先'}
                          </button>
                          <button
                            type="button"
                            onClick={e => {
                              e.stopPropagation();
                              setPickerId(id);
                            }}
                            className="rounded border border-slate-300 bg-white px-2 py-1 text-[11px] text-slate-700 hover:border-sky-500 hover:text-sky-700 cursor-pointer dark:border-slate-700 dark:bg-slate-900 dark:text-slate-300 dark:hover:border-sky-500 dark:hover:text-white"
                          >
                            换图
                          </button>
                          <button
                            type="button"
                            disabled={tagHid}
                            onClick={e => {
                              e.stopPropagation();
                              toggleHidden(id);
                            }}
                            title={tagHid ? '由上方分类开关隐藏，请取消对应分类芯片' : undefined}
                            className={`rounded border px-2 py-1 text-[11px] cursor-pointer disabled:cursor-not-allowed disabled:opacity-40 ${
                              hid && !tagHid
                                ? 'border-emerald-400 bg-emerald-50 text-emerald-700 hover:bg-emerald-100 dark:border-emerald-500/50 dark:bg-emerald-500/15 dark:text-emerald-300 dark:hover:bg-emerald-500/25'
                                : 'border-slate-300 bg-white text-slate-700 hover:border-rose-400 hover:text-rose-700 dark:border-slate-700 dark:bg-slate-900 dark:text-slate-300 dark:hover:border-rose-500 dark:hover:text-rose-200'
                            }`}
                          >
                            {hideAction}
                          </button>
                        </div>
                      </div>
                    );
                  })}
                </div>
              </div>
            ))}

            {totalShown === 0 && (
              <div className="py-12 text-center text-xs text-slate-500">没有匹配的单位，请调整搜索或筛选条件</div>
            )}
          </div>

          <div className="flex items-center gap-3 border-t border-slate-200 bg-slate-50 px-3.5 py-2 font-mono text-[11px] text-slate-500 dark:border-slate-800 dark:bg-slate-950/60 dark:text-slate-400">
            <span>
              显示 <b className="text-slate-900 dark:text-slate-200">{totalShown}</b> / {unitIds.length}
            </span>
            <span>
              优先 <b className="text-amber-600 dark:text-amber-300">{pinnedList.length}</b>
            </span>
            <span>
              隐藏 <b className="text-rose-600 dark:text-rose-300">{hiddenIds.size}</b>
            </span>
            <span>
              换图 <b className="text-purple-600 dark:text-purple-300">{Object.keys(control.unit_icon_overrides).length}</b>
            </span>
          </div>
        </div>

        {/* 右侧抽屉：优先显示顺序队列（规则层 + 置顶单位）+ 选中单位详情 */}
        <aside className="flex min-h-0 flex-col space-y-4 overflow-y-auto bg-slate-50/75 p-3.5 dark:bg-slate-950/45">
          {/* 1. 全局优先规则顺序（可上下调序） */}
          <div className="rounded-lg border border-slate-200 bg-white p-3 shadow-2xs dark:border-slate-800 dark:bg-slate-900/70">
            <div className="mb-2 flex items-center justify-between">
              <span className="text-xs font-semibold text-slate-800 dark:text-slate-200">默认排序规则队列</span>
              <span className="text-[10px] text-slate-500">↑ ↓ 调优先级</span>
            </div>
            <div className="space-y-1.5">
              {ruleOrder.map((code, idx) => {
                const meta = PRIO_RULE_META[code] ?? { label: code, desc: '' };
                return (
                  <div
                    key={code}
                    className="flex items-center gap-2 rounded-md border border-slate-200 bg-slate-50 px-2 py-1.5 dark:border-slate-800 dark:bg-slate-950/70"
                  >
                    <span className="grid h-4 w-4 shrink-0 place-items-center rounded bg-sky-100 font-mono text-[10px] font-bold text-sky-700 dark:bg-sky-500/20 dark:text-sky-300">
                      {idx + 1}
                    </span>
                    <div className="min-w-0 flex-1">
                      <div className="text-xs font-medium text-slate-800 dark:text-slate-200">{meta.label}</div>
                      <div className="truncate text-[10px] text-slate-500">{meta.desc}</div>
                    </div>
                    <div className="flex gap-1">
                      <button
                        type="button"
                        aria-label={`上移规则 ${meta.label}`}
                        disabled={idx === 0}
                        onClick={() => moveRuleOrder(idx, -1)}
                        className="rounded border border-slate-300 bg-white px-1.5 py-0.5 text-[11px] text-slate-700 hover:border-sky-500 disabled:opacity-30 cursor-pointer dark:border-slate-700 dark:bg-transparent dark:text-slate-300"
                      >
                        ↑
                      </button>
                      <button
                        type="button"
                        aria-label={`下移规则 ${meta.label}`}
                        disabled={idx === ruleOrder.length - 1}
                        onClick={() => moveRuleOrder(idx, 1)}
                        className="rounded border border-slate-300 bg-white px-1.5 py-0.5 text-[11px] text-slate-700 hover:border-sky-500 disabled:opacity-30 cursor-pointer dark:border-slate-700 dark:bg-transparent dark:text-slate-300"
                      >
                        ↓
                      </button>
                    </div>
                  </div>
                );
              })}
            </div>
          </div>

          {/* 2. 指定单位优先队列（最优先，可自由上下移/移除） */}
          <div className="rounded-lg border border-slate-200 bg-white p-3 shadow-2xs dark:border-slate-800 dark:bg-slate-900/70">
            <div className="mb-2 flex items-center justify-between">
              <span className="text-xs font-semibold text-amber-700 dark:text-amber-300">
                优先显示队列 ({pinnedList.length})
              </span>
              {pinnedList.length > 0 && (
                <button
                  type="button"
                  onClick={() => onPatchControl({ pinned_units: [] }, '已清空优先队列')}
                  className="text-[10px] text-slate-500 hover:text-rose-600 cursor-pointer dark:text-slate-400 dark:hover:text-rose-300"
                >
                  清空
                </button>
              )}
            </div>
            {pinnedList.length === 0 ? (
              <p className="text-[11px] leading-relaxed text-slate-500">
                在左侧点任意单位的「优先」即可加入此队列；队列内单位排在所有常规单位之前，可随时用 ↑ ↓ 调序。
              </p>
            ) : (
              <div className="max-h-48 space-y-1 overflow-y-auto">
                {pinnedList.map((id, idx) => {
                  const icon = resolveUnitIconUrl(id, catalog, { overrides: control.unit_icon_overrides });
                  return (
                    <div
                      key={id}
                      className="flex items-center gap-2 rounded border border-slate-200 bg-slate-50 px-2 py-1 dark:border-slate-800 dark:bg-slate-950/75"
                    >
                      <span className="w-4 font-mono text-[10px] font-bold text-amber-600 dark:text-amber-300">
                        {idx + 1}
                      </span>
                      {icon && (
                        <img
                          src={icon}
                          alt={id}
                          width={28}
                          height={22}
                          decoding="async"
                          className="h-[22px] w-[28px] rounded-[2px] bg-slate-900 pixelated"
                        />
                      )}
                      <span className="min-w-0 flex-1 truncate font-mono text-[11px] text-slate-800 dark:text-slate-200">
                        {id}
                      </span>
                      <button
                        type="button"
                        aria-label={`上移 ${id}`}
                        disabled={idx === 0}
                        onClick={() => movePinned(idx, -1)}
                        className="rounded px-1 text-[11px] text-slate-500 hover:bg-slate-200 hover:text-slate-900 disabled:opacity-25 cursor-pointer dark:text-slate-400 dark:hover:bg-slate-800 dark:hover:text-white"
                      >
                        ↑
                      </button>
                      <button
                        type="button"
                        aria-label={`下移 ${id}`}
                        disabled={idx === pinnedList.length - 1}
                        onClick={() => movePinned(idx, 1)}
                        className="rounded px-1 text-[11px] text-slate-500 hover:bg-slate-200 hover:text-slate-900 disabled:opacity-25 cursor-pointer dark:text-slate-400 dark:hover:bg-slate-800 dark:hover:text-white"
                      >
                        ↓
                      </button>
                      <button
                        type="button"
                        aria-label={`将 ${id} 移出优先队列`}
                        onClick={() => removePinned(id)}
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

          {/* 3. 选中单位详情卡 */}
          {activeSelectedId && (
            <div className="rounded-lg border border-slate-200 bg-white p-3 shadow-2xs dark:border-slate-800 dark:bg-slate-900/70">
              <div className="mb-2 font-mono text-[10px] uppercase tracking-wider text-slate-500">单位详情</div>
              <div className="mb-2.5 flex items-center gap-3">
                <div className="grid h-[58px] w-[72px] shrink-0 place-items-center rounded-lg border border-slate-300 bg-slate-900 dark:border-slate-700 dark:bg-slate-950">
                  {selIcon ? (
                    <img src={selIcon} alt={activeSelectedId} width={60} height={48} decoding="async" className="h-[48px] w-[60px] pixelated" />
                  ) : (
                    <span className="text-[10px] text-slate-400">无图</span>
                  )}
                </div>
                <div className="min-w-0">
                  <div className="font-mono text-sm font-bold text-slate-900 dark:text-slate-100">{activeSelectedId}</div>
                  <div className="text-[11px] text-slate-500 dark:text-slate-400">
                    {SIDE_CN[selCat?.side ?? 'gen'] ?? '通用'} · {CLASS_CN[selCat?.cls ?? ''] ?? '未分类'}
                  </div>
                  <div
                    className={`mt-0.5 text-[11px] font-medium ${
                      selHid ? 'text-rose-600 dark:text-rose-400' : 'text-emerald-600 dark:text-emerald-400'
                    }`}
                  >
                    {selHid ? (selIndividuallyHidden ? '已隐藏' : '分类隐藏中') : '正常显示'}
                  </div>
                </div>
              </div>
              {activeForms.length > 0 && (
                <div className="mb-2 rounded-md bg-slate-50 px-2 py-1.5 text-[11px] text-slate-600 dark:bg-slate-950/60 dark:text-slate-300">
                  <div className="mb-1">关联形态共享统计和显示配置</div>
                  {activeForms.map(form => (
                    <div key={form.id} className="flex justify-between gap-2">
                      <span className="font-mono">{form.id}</span><span>{form.label}</span>
                    </div>
                  ))}
                </div>
              )}
              <div className="space-y-1 border-t border-slate-200 pt-2 text-[11px] dark:border-slate-800">
                <div className="flex justify-between gap-2">
                  <span className="text-slate-500">图标来源</span>
                  <span className="truncate font-mono text-slate-700 dark:text-slate-300">
                    {control.unit_icon_overrides[activeSelectedId] || catalog?.base[activeSelectedId] || '—'}
                  </span>
                </div>
                <div className="flex justify-between gap-2">
                  <span className="text-slate-500">优先顺序</span>
                  <span className="font-mono text-slate-700 dark:text-slate-300">
                    {selPinRank !== undefined ? `第 ${selPinRank + 1} 位` : '按默认规则'}
                  </span>
                </div>
              </div>
              <div className="mt-3 grid grid-cols-2 gap-1.5">
                <button
                  type="button"
                  onClick={() => setPickerId(activeSelectedId)}
                  className="rounded-lg border border-slate-300 bg-slate-50 py-1.5 text-xs text-slate-700 hover:border-sky-500 hover:bg-white cursor-pointer dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200"
                >
                  更换图标…
                </button>
                <button
                  type="button"
                  disabled={selTagHidden && !selIndividuallyHidden}
                  onClick={() => toggleHidden(activeSelectedId)}
                  className="rounded-lg border border-slate-300 bg-slate-50 py-1.5 text-xs text-slate-700 hover:border-rose-500 hover:bg-white disabled:opacity-40 cursor-pointer dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200"
                >
                  {visibilityAction}
                </button>
              </div>
            </div>
          )}
        </aside>
      </div>

      {pickerId && (
        <UnitIconPickerModal
          unitId={pickerId}
          currentValue={control.unit_icon_overrides[pickerId] ?? ''}
          allIds={iconIds}
          onClose={() => setPickerId(null)}
          onApply={v => applyIconOverride(pickerId, v)}
        />
      )}
    </div>
  );
};
