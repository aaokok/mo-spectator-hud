import React, { useEffect, useMemo, useState } from 'react';

interface UnitIconPickerModalProps {
  unitId: string;
  currentValue: string;
  allIds: string[];
  onClose: () => void;
  onApply: (value: string) => void;
}

/**
 * 单位换图标弹窗：支持从 450+ 内置图库挑图，或输入 custom/xxx.png 使用自备图，留空即恢复默认。
 */
export const UnitIconPickerModal: React.FC<UnitIconPickerModalProps> = ({
  unitId,
  currentValue,
  allIds,
  onClose,
  onApply
}) => {
  const [search, setSearch] = useState('');
  const [val, setVal] = useState(currentValue);

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [onClose]);

  const gallery = useMemo(() => {
    const q = search.trim().toUpperCase();
    return allIds.filter(id => !q || id.includes(q)).slice(0, 240);
  }, [allIds, search]);

  const normalizedVal = val.trim().toUpperCase();

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/50 p-4 backdrop-blur-[2px] dark:bg-black/70"
      onClick={e => {
        if (e.target === e.currentTarget) onClose();
      }}
    >
      <div className="flex max-h-[82vh] w-full max-w-[740px] flex-col overflow-hidden rounded-xl border border-slate-200 bg-white shadow-2xl dark:border-slate-700 dark:bg-slate-900">
        <div className="flex items-center justify-between border-b border-slate-200 px-4 py-3 dark:border-slate-800">
          <div>
            <h3 className="text-sm font-semibold text-slate-900 dark:text-slate-100">为「{unitId}」更换图标</h3>
            <p className="text-[11px] text-slate-500 dark:text-slate-400">
              从下方图库点选，或输入{' '}
              <code className="text-sky-700 dark:text-sky-300">custom/xxx.png</code>（放入 assets/custom_icons/）
            </p>
          </div>
          <button
            type="button"
            onClick={onClose}
            className="rounded-lg border border-slate-300 px-2.5 py-1 text-xs text-slate-700 hover:bg-slate-100 cursor-pointer dark:border-slate-700 dark:text-slate-300 dark:hover:bg-slate-800"
          >
            关闭
          </button>
        </div>

        <div className="flex flex-wrap items-center gap-2 border-b border-slate-200 bg-slate-50 px-4 py-2.5 dark:border-slate-800 dark:bg-slate-950/60">
          <input
            type="text"
            value={search}
            onChange={e => setSearch(e.target.value)}
            placeholder="过滤图库 ID（如 APOC / TANY / FLAKT）"
            autoFocus
            className="min-w-[180px] flex-1 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs text-slate-900 outline-none focus:border-sky-500 dark:border-slate-700 dark:bg-slate-950 dark:text-slate-100"
          />
          <input
            type="text"
            value={val}
            onChange={e => setVal(e.target.value)}
            placeholder="留空=恢复默认，或填 ID / custom/xx.png"
            className="w-60 rounded-lg border border-slate-300 bg-white px-3 py-1.5 font-mono text-xs text-slate-900 outline-none focus:border-sky-500 dark:border-slate-700 dark:bg-slate-950 dark:text-slate-100"
          />
          <button
            type="button"
            onClick={() => onApply('')}
            className="rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs text-slate-700 hover:bg-slate-100 cursor-pointer dark:border-slate-700 dark:bg-slate-800 dark:text-slate-300 dark:hover:bg-slate-700"
          >
            恢复默认
          </button>
          <button
            type="button"
            onClick={() => onApply(val.trim())}
            className="rounded-lg bg-sky-600 px-3.5 py-1.5 text-xs font-semibold text-white hover:bg-sky-500 cursor-pointer dark:bg-sky-500 dark:text-slate-950 dark:hover:bg-sky-400"
          >
            应用
          </button>
        </div>

        <div className="grid flex-1 grid-cols-4 gap-2 overflow-y-auto p-4 sm:grid-cols-6">
          {gallery.map(id => {
            const selected = id === normalizedVal;
            return (
              <button
                key={id}
                type="button"
                onClick={() => setVal(id)}
                className={`flex flex-col items-center rounded-lg border p-1.5 transition-colors cursor-pointer ${
                  selected
                    ? 'border-sky-500 bg-sky-50 dark:border-sky-400 dark:bg-sky-500/15'
                    : 'border-slate-200 bg-slate-50 hover:border-slate-400 dark:border-slate-800 dark:bg-slate-950/70 dark:hover:border-slate-600'
                }`}
              >
                <img
                  src={`/icons/byid/${id}.png`}
                  alt={id}
                  loading="lazy"
                  className="h-[40px] w-[50px] rounded-[2px] bg-slate-900 pixelated"
                />
                <span className="mt-1 w-full truncate text-center font-mono text-[10px] text-slate-700 dark:text-slate-300">
                  {id}
                </span>
              </button>
            );
          })}
          {gallery.length === 0 && (
            <div className="col-span-full py-10 text-center text-xs text-slate-500">无匹配图标</div>
          )}
        </div>
      </div>
    </div>
  );
};
