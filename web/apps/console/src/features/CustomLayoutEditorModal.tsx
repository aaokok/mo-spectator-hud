import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  computeCanvasFrames,
  computeIconGridMetrics,
  computeIdealGridBoxSize,
  createDefaultCustomLayout,
  createEditorDemoSnapshot,
  CUSTOM_WIDGET_CATALOG,
  CUSTOM_WIDGET_MAP,
  EFFECT_PRESETS,
  isIconGridWidget,
  normalizeCustomLayout,
  normalizeEffectSettings,
  placeWidgetFromRect,
  rectToAnchorOffset,
  resolveEffectiveOrientation,
  resolveWidgetRect,
  snapWidgetRect,
  type ControlState,
  type CustomLayoutConfig,
  type CustomWidgetCategory,
  type CustomWidgetId,
  type CustomWidgetPlacement,
  type EffectPresetId,
  type HudEffectSettings,
  type HudSnapshot,
  type SnapGuide,
  type SnapTargetRect,
  type WidgetAnchor,
  type WidgetOrientation,
  type WidgetVariantChoice
} from '@mo-hud/shared';
import {
  ArrowDownToLine,
  Eye,
  EyeOff,
  LayoutGrid,
  Magnet,
  Play,
  Plus,
  RotateCcw,
  Save,
  Sliders,
  Sparkles,
  Trash2,
  X
} from 'lucide-react';

interface CustomLayoutEditorModalProps {
  open: boolean;
  standalone?: boolean;
  control: ControlState;
  liveSnapshot: HudSnapshot | null;
  onClose: () => void;
  onSave: (patch: Partial<ControlState>, toast?: string) => void;
}

const CATEGORY_SECTIONS: ReadonlyArray<{ id: CustomWidgetCategory; label: string }> = [
  { id: 'topbar', label: '顶栏与经济模块' },
  { id: 'combat', label: '战力与支援模块' },
  { id: 'queue', label: '建造与渗透模块' }
];

const ANCHOR_LABELS: Record<WidgetAnchor, string> = {
  'top-left': '左上角',
  'top-center': '顶部居中',
  'top-right': '右上角',
  'bottom-left': '左下角',
  'bottom-center': '底部居中',
  'bottom-right': '右下角',
  'game-sidebar': '游戏原生侧栏'
};

type RightTab = 'widget' | 'effects';

export const CustomLayoutEditorModal: React.FC<CustomLayoutEditorModalProps> = ({
  open,
  standalone = false,
  control,
  liveSnapshot,
  onClose,
  onSave
}) => {
  const [draftLayout, setDraftLayout] = useState<CustomLayoutConfig>(() =>
    normalizeCustomLayout(control.custom_layout)
  );
  const [draftEffects, setDraftEffects] = useState<HudEffectSettings>(() =>
    normalizeEffectSettings(control.effect_settings, control.enable_unit_effects)
  );
  const [selectedId, setSelectedId] = useState<CustomWidgetId | null>('top-scoreboard');
  const [rightTab, setRightTab] = useState<RightTab>('widget');
  const [previewMode, setPreviewMode] = useState<'1v1' | '2v2' | '3v3' | 'live'>('1v1');
  const [showSafeZones, setShowSafeZones] = useState(true);
  const [snapEnabled, setSnapEnabled] = useState(true);
  const [activeGuides, setActiveGuides] = useState<SnapGuide[]>([]);
  const [dirty, setDirty] = useState(false);

  // 特效试播状态
  const [demoFrame, setDemoFrame] = useState(1200);
  const [demoSwap, setDemoSwap] = useState(false);
  const [demoDeltaPulse, setDemoDeltaPulse] = useState(0);

  // 画布缩放与拖拽状态
  const stageRef = useRef<HTMLDivElement | null>(null);
  const iframeRef = useRef<HTMLIFrameElement | null>(null);
  const [stageSize, setStageSize] = useState({ w: 960, h: 540 });
  const dragRef = useRef<{
    id: CustomWidgetId;
    pointerId: number;
    startClientX: number;
    startClientY: number;
    origLeft: number;
    origTop: number;
    otherRects: SnapTargetRect[];
  } | null>(null);
  const [draggingId, setDraggingId] = useState<CustomWidgetId | null>(null);
  const dirtyRef = useRef(false);
  dirtyRef.current = dirty;
  const layoutRef = useRef(draftLayout);
  layoutRef.current = draftLayout;

  // 打开时或未产生本地脏修改时，从远端 control 同步草稿（防止独立窗口编辑中途被外部 SSE 覆盖）
  useEffect(() => {
    if (!open) return;
    if (dirtyRef.current) return;
    const normLayout = normalizeCustomLayout(control.custom_layout);
    const normEffects = normalizeEffectSettings(control.effect_settings, control.enable_unit_effects);
    setDraftLayout(normLayout);
    setDraftEffects(normEffects);
    setSelectedId(cur => (cur && normLayout.widgets.some(w => w.id === cur) ? cur : normLayout.widgets[0]?.id ?? null));
    setDraggingId(null);
    setActiveGuides([]);
  }, [open, control.custom_layout, control.effect_settings, control.enable_unit_effects]);

  // 追踪画布容器真实尺寸，精确映射 1920×1080 坐标系
  useEffect(() => {
    if (!open) return;
    const el = stageRef.current;
    if (!el) return;
    const update = () => {
      const r = el.getBoundingClientRect();
      if (r.width > 0 && r.height > 0) setStageSize({ w: r.width, h: r.height });
    };
    update();
    const ro = new ResizeObserver(update);
    ro.observe(el);
    return () => ro.disconnect();
  }, [open]);

  const previewSnapshot = useMemo<HudSnapshot>(() => {
    if (previewMode === 'live' && liveSnapshot?.ok) {
      return liveSnapshot;
    }
    const perTeam: 1 | 2 | 3 = previewMode === '3v3' ? 3 : previewMode === '2v2' ? 2 : 1;
    return createEditorDemoSnapshot(perTeam, {
      frame: demoFrame,
      swapUnits: demoSwap,
      countDeltaPulse: demoDeltaPulse
    });
  }, [previewMode, liveSnapshot, demoFrame, demoSwap, demoDeltaPulse]);

  const previewControl = useMemo<ControlState>(
    () => ({
      ...control,
      layout_id: 'custom',
      enable_unit_effects: draftEffects.preset !== 'off',
      effect_settings: draftEffects,
      custom_layout: draftLayout
    }),
    [control, draftEffects, draftLayout]
  );

  // 通过 postMessage 零连接同步至内嵌 Overlay iframe
  const syncIframe = useCallback(() => {
    const win = iframeRef.current?.contentWindow;
    if (!win) return;
    win.postMessage(
      { type: 'hud-preview-sync', snapshot: previewSnapshot, control: previewControl },
      window.location.origin
    );
  }, [previewSnapshot, previewControl]);

  useEffect(() => {
    if (!open) return;
    syncIframe();
    const onMsg = (ev: MessageEvent) => {
      if (ev.origin === window.location.origin && ev.data?.type === 'hud-preview-ready') {
        syncIframe();
      }
    };
    window.addEventListener('message', onMsg);
    return () => window.removeEventListener('message', onMsg);
  }, [open, syncIframe]);

  const frames = useMemo(
    () => computeCanvasFrames(1920, 1080, previewSnapshot.screen),
    [previewSnapshot.screen]
  );

  const stageScale = stageSize.w / 1920;

  const updateLayout = useCallback((updater: (prev: CustomLayoutConfig) => CustomLayoutConfig) => {
    setDraftLayout(prev => updater(prev));
    setDirty(true);
  }, []);

  const updateEffects = useCallback((patch: Partial<HudEffectSettings>, nextPreset?: EffectPresetId) => {
    setDraftEffects(prev => ({
      ...prev,
      ...patch,
      preset: nextPreset ?? 'custom'
    }));
    setDirty(true);
  }, []);

  const applyEffectPreset = (preset: Exclude<EffectPresetId, 'custom'>) => {
    setDraftEffects({ ...EFFECT_PRESETS[preset] });
    setDirty(true);
  };

  const handleAddWidget = useCallback(
    (id: CustomWidgetId, toBottomBar = false) => {
      const meta = CUSTOM_WIDGET_MAP[id];
      updateLayout(prev => {
        if (prev.widgets.some(w => w.id === id)) return prev;
        let nextWidget: CustomWidgetPlacement = { ...meta.defaultPlacement };
        if (toBottomBar && meta.supportsBottomBar) {
          const w = meta.defaultHorizontalSize.w;
          const h = meta.defaultHorizontalSize.h;
          const bb = frames.bottomBar;
          const targetLeft =
            id.endsWith('-right')
              ? bb.x + bb.w - w
              : id === 'top-scoreboard' || id === 'build-queue'
                ? bb.x + (bb.w - w) / 2
                : bb.x;
          const targetTop = bb.y + Math.max(0, (bb.h - h) / 2);
          nextWidget = placeWidgetFromRect(
            {
              ...nextWidget,
              dock: 'bottom-bar',
              w,
              h,
              orientation: 'auto',
              ...(isIconGridWidget(id) ? { grid_cols: 0, grid_rows: 2 } : {})
            },
            targetLeft,
            targetTop,
            frames
          );
        }
        return { ...prev, widgets: [...prev.widgets, nextWidget] };
      });
      setSelectedId(id);
      setRightTab('widget');
    },
    [frames, updateLayout]
  );

  const handleRemoveWidget = useCallback(
    (id: CustomWidgetId) => {
      updateLayout(prev => ({
        ...prev,
        widgets: prev.widgets.filter(w => w.id !== id)
      }));
      setSelectedId(cur => (cur === id ? null : cur));
    },
    [updateLayout]
  );

  const selectedWidget = useMemo(
    () => draftLayout.widgets.find(w => w.id === selectedId) ?? null,
    [draftLayout.widgets, selectedId]
  );

  const updateSelectedWidget = useCallback(
    (patch: Partial<CustomWidgetPlacement>) => {
      if (!selectedId) return;
      updateLayout(prev => ({
        ...prev,
        widgets: prev.widgets.map(w => (w.id === selectedId ? { ...w, ...patch } : w))
      }));
    },
    [selectedId, updateLayout]
  );

  // 键盘快捷操作：Delete 删除选中组件，方向键微调位置，Esc 尝试关闭
  useEffect(() => {
    if (!open) return;
    const onKeyDown = (e: KeyboardEvent) => {
      const tag = (e.target as HTMLElement | null)?.tagName;
      if (tag === 'INPUT' || tag === 'SELECT' || tag === 'TEXTAREA') return;

      if ((e.key === 'Delete' || e.key === 'Backspace') && selectedId) {
        e.preventDefault();
        handleRemoveWidget(selectedId);
        return;
      }

      if (selectedWidget && ['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown'].includes(e.key)) {
        e.preventDefault();
        const step = e.shiftKey ? 16 : 4;
        const rect = resolveWidgetRect(selectedWidget, frames);
        const dx = e.key === 'ArrowLeft' ? -step : e.key === 'ArrowRight' ? step : 0;
        const dy = e.key === 'ArrowUp' ? -step : e.key === 'ArrowDown' ? step : 0;
        const moved = placeWidgetFromRect(selectedWidget, rect.left + dx, rect.top + dy, frames);
        updateLayout(prev => ({
          ...prev,
          widgets: prev.widgets.map(w => (w.id === selectedWidget.id ? moved : w))
        }));
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [open, selectedId, selectedWidget, frames, handleRemoveWidget, updateLayout]);

  const handleWidgetPointerDown = (e: React.PointerEvent<HTMLDivElement>, widget: CustomWidgetPlacement) => {
    if ((e.target as HTMLElement).closest('button')) return;
    e.preventDefault();
    e.stopPropagation();
    const rect = resolveWidgetRect(widget, frames);
    const otherRects: SnapTargetRect[] = draftLayout.widgets
      .filter(w => w.id !== widget.id)
      .map(w => {
        const r = resolveWidgetRect(w, frames);
        return { id: w.id, left: r.left, top: r.top, effWidth: r.effWidth, effHeight: r.effHeight };
      });
    e.currentTarget.setPointerCapture(e.pointerId);
    dragRef.current = {
      id: widget.id,
      pointerId: e.pointerId,
      startClientX: e.clientX,
      startClientY: e.clientY,
      origLeft: rect.left,
      origTop: rect.top,
      otherRects
    };
    setSelectedId(widget.id);
    setDraggingId(widget.id);
    setActiveGuides([]);
  };

  const handleWidgetPointerMove = (e: React.PointerEvent<HTMLDivElement>) => {
    const drag = dragRef.current;
    if (!drag || drag.pointerId !== e.pointerId) return;
    const target = layoutRef.current.widgets.find(w => w.id === drag.id);
    if (!target) return;

    const dx = (e.clientX - drag.startClientX) / Math.max(0.1, stageScale);
    const dy = (e.clientY - drag.startClientY) / Math.max(0.1, stageScale);
    const rawLeft = drag.origLeft + dx;
    const rawTop = drag.origTop + dy;
    const useSnap = snapEnabled && !e.altKey;
    const curRect = resolveWidgetRect(target, frames);

    let finalLeft = rawLeft;
    let finalTop = rawTop;
    let nextGuides: SnapGuide[] = [];
    if (useSnap) {
      const snapped = snapWidgetRect(rawLeft, rawTop, curRect.effWidth, curRect.effHeight, frames, drag.otherRects, 12);
      finalLeft = snapped.left;
      finalTop = snapped.top;
      nextGuides = snapped.guides;
    }

    const moved = placeWidgetFromRect(target, finalLeft, finalTop, frames);
    setDraftLayout(prev => ({
      ...prev,
      widgets: prev.widgets.map(w => (w.id === drag.id ? moved : w))
    }));
    setActiveGuides(nextGuides);
    setDirty(true);
  };

  const handleWidgetPointerUp = (e: React.PointerEvent<HTMLDivElement>) => {
    const drag = dragRef.current;
    if (!drag || drag.pointerId !== e.pointerId) return;
    if (e.currentTarget.hasPointerCapture(e.pointerId)) {
      e.currentTarget.releasePointerCapture(e.pointerId);
    }
    dragRef.current = null;
    setDraggingId(null);
    setActiveGuides([]);
  };

  // 从左侧组件库拖放到画布
  const handleCanvasDragOver = (e: React.DragEvent<HTMLDivElement>) => {
    if (e.dataTransfer.types.includes('application/x-mohud-widget')) {
      e.preventDefault();
      e.dataTransfer.dropEffect = 'copy';
    }
  };

  const handleCanvasDrop = (e: React.DragEvent<HTMLDivElement>) => {
    const rawId = e.dataTransfer.getData('application/x-mohud-widget') as CustomWidgetId;
    if (!rawId || !(rawId in CUSTOM_WIDGET_MAP)) return;
    e.preventDefault();
    const stage = stageRef.current;
    if (!stage) return;
    const r = stage.getBoundingClientRect();
    const dropX = (e.clientX - r.left) / Math.max(0.1, stageScale);
    const dropY = (e.clientY - r.top) / Math.max(0.1, stageScale);
    const meta = CUSTOM_WIDGET_MAP[rawId];
    const base = { ...meta.defaultPlacement };
    const placed = placeWidgetFromRect(base, dropX - base.w / 2, dropY - base.h / 2, frames);
    updateLayout(prev => {
      if (prev.widgets.some(w => w.id === rawId)) {
        return { ...prev, widgets: prev.widgets.map(w => (w.id === rawId ? placed : w)) };
      }
      return { ...prev, widgets: [...prev.widgets, placed] };
    });
    setSelectedId(rawId);
    setRightTab('widget');
  };

  const triggerDemo = (kind: 'count' | 'swap' | 'hero-ko' | 'queue-finish') => {
    if (kind === 'swap') {
      if (previewMode === 'live') setPreviewMode('1v1');
      setDemoSwap(v => !v);
      setDemoFrame(f => f + 30);
      return;
    }
    if (kind === 'count' && previewMode !== 'live') {
      setDemoDeltaPulse(v => (v === 2 ? -2 : 2));
      setDemoFrame(f => f + 30);
    }
    iframeRef.current?.contentWindow?.postMessage(
      { type: 'hud-preview-demo', kind },
      window.location.origin
    );
  };

  const handleChangeDock = (targetDock: 'free' | 'bottom-bar' | 'game-sidebar') => {
    if (!selectedWidget) return;
    const meta = CUSTOM_WIDGET_MAP[selectedWidget.id];
    if (targetDock === 'game-sidebar' && meta.supportsGameSidebar) {
      updateSelectedWidget({
        dock: 'game-sidebar',
        anchor: 'game-sidebar',
        x: 0,
        y: 0,
        w: meta.defaultVerticalSize.w,
        h: meta.defaultVerticalSize.h
      });
      return;
    }
    if (targetDock === 'bottom-bar' && meta.supportsBottomBar) {
      const bb = frames.bottomBar;
      const w = meta.defaultHorizontalSize.w;
      const h = meta.defaultHorizontalSize.h;
      const targetLeft =
        selectedWidget.id.endsWith('-right')
          ? bb.x + bb.w - w
          : selectedWidget.id === 'top-scoreboard' || selectedWidget.id === 'build-queue'
            ? bb.x + (bb.w - w) / 2
            : bb.x;
      const targetTop = bb.y + Math.max(0, (bb.h - h) / 2);
      const placed = placeWidgetFromRect(
        {
          ...selectedWidget,
          dock: 'bottom-bar',
          w,
          h,
          orientation: 'auto',
          ...(isIconGridWidget(selectedWidget.id) ? { grid_cols: 0, grid_rows: 2 } : {})
        },
        targetLeft,
        targetTop,
        frames
      );
      updateSelectedWidget(placed);
      return;
    }
    // 切回自由定位
    const def = meta.defaultPlacement;
    const isDefFree = def.dock === 'free';
    updateSelectedWidget({
      dock: 'free',
      anchor: isDefFree ? def.anchor : selectedWidget.id.endsWith('-right') ? 'top-right' : 'top-left',
      x: isDefFree ? def.x : 180,
      y: isDefFree ? def.y : 120,
      w: meta.defaultVerticalSize.w,
      h: meta.defaultVerticalSize.h,
      ...(isIconGridWidget(selectedWidget.id) ? { grid_cols: 0, grid_rows: 0 } : {})
    });
  };

  const handleChangeAnchor = (nextAnchor: WidgetAnchor) => {
    if (!selectedWidget) return;
    if (nextAnchor === 'game-sidebar') {
      handleChangeDock('game-sidebar');
      return;
    }
    const rect = resolveWidgetRect(selectedWidget, frames);
    const { x, y } = rectToAnchorOffset(rect.left, rect.top, rect.effWidth, rect.effHeight, nextAnchor, frames.playfield);
    updateSelectedWidget({
      anchor: nextAnchor,
      dock: selectedWidget.dock === 'game-sidebar' ? 'free' : selectedWidget.dock,
      x: Math.round(x),
      y: Math.round(y)
    });
  };

  const handleResetDefault = () => {
    setDraftLayout(createDefaultCustomLayout(draftLayout.base_variant));
    setSelectedId('top-scoreboard');
    setDirty(true);
  };

  const handleRequestClose = () => {
    if (dirty && !window.confirm('当前画布有尚未保存的修改，确定放弃修改并关闭编辑器吗？')) {
      return;
    }
    onClose();
  };

  const handleSaveAndApply = () => {
    onSave(
      {
        layout_id: 'custom',
        custom_layout: draftLayout,
        effect_settings: draftEffects,
        enable_unit_effects: draftEffects.preset !== 'off'
      },
      '已保存并应用自定义画布布局与特效参数'
    );
    setDirty(false);
    if (!standalone) {
      onClose();
    }
  };

  if (!open) return null;

  const placedIds = new Set(draftLayout.widgets.map(w => w.id));
  const draggingWidget = draggingId ? draftLayout.widgets.find(w => w.id === draggingId) : null;
  const bottomBarHighlighted = Boolean(draggingWidget && draggingWidget.dock === 'bottom-bar');
  const sidebarHighlighted = Boolean(draggingWidget && draggingWidget.dock === 'game-sidebar');

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-label="自定义 HUD 画布编辑器"
      className="fixed inset-0 z-50 flex flex-col bg-slate-950 text-slate-100"
    >
      {/* 顶部工具栏 */}
      <header className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-800 bg-slate-900/95 px-4 py-2.5">
        <div className="flex items-center gap-3">
          <div className="flex items-center gap-2">
            <LayoutGrid className="h-4 w-4 text-sky-400" />
            <h2 className="text-sm font-bold text-slate-100">HUD 可视化画布与特效编辑器</h2>
          </div>
          {dirty ? (
            <span className="rounded-full bg-amber-500/20 px-2 py-0.5 text-[11px] font-medium text-amber-300">
              未保存草稿（不影响当前直播浮层）
            </span>
          ) : (
            <span className="rounded-full bg-emerald-500/15 px-2 py-0.5 text-[11px] font-medium text-emerald-300">
              已同步
            </span>
          )}
        </div>

        <div className="flex flex-wrap items-center gap-2">
          {/* 预览规模切换 */}
          <div className="flex items-center rounded-lg border border-slate-700 bg-slate-950 p-0.5 text-xs">
            {(['1v1', '2v2', '3v3'] as const).map(m => (
              <button
                key={m}
                type="button"
                onClick={() => setPreviewMode(m)}
                className={`rounded-md px-2 py-1 font-medium cursor-pointer transition-colors ${
                  previewMode === m ? 'bg-sky-600 text-white' : 'text-slate-400 hover:text-slate-200'
                }`}
              >
                {m}
              </button>
            ))}
            {liveSnapshot?.ok && (
              <button
                type="button"
                onClick={() => setPreviewMode('live')}
                className={`rounded-md px-2 py-1 font-medium cursor-pointer transition-colors ${
                  previewMode === 'live' ? 'bg-emerald-600 text-white' : 'text-slate-400 hover:text-slate-200'
                }`}
              >
                实机
              </button>
            )}
          </div>

          {/* 基准视觉风格 */}
          <select
            aria-label="自定义画布基准视觉风格"
            value={draftLayout.base_variant}
            onChange={e =>
              updateLayout(prev => ({
                ...prev,
                base_variant: e.target.value as 'wing' | 'floating' | 'classic'
              }))
            }
            className="rounded-lg border border-slate-700 bg-slate-950 px-2.5 py-1 text-xs font-medium text-slate-200 cursor-pointer"
          >
            <option value="wing">基准风格：现代翼形</option>
            <option value="floating">基准风格：轻透悬浮</option>
            <option value="classic">基准风格：经典通栏</option>
          </select>

          <button
            type="button"
            onClick={() => setSnapEnabled(v => !v)}
            title="开启后靠近边缘、中线或相邻组件会自动小吸附（拖拽时按住 Alt 可临时取消吸附）"
            className={`inline-flex items-center gap-1.5 rounded-lg border px-2.5 py-1 text-xs font-medium cursor-pointer ${
              snapEnabled
                ? 'border-emerald-500/50 bg-emerald-500/15 text-emerald-300'
                : 'border-slate-700 bg-slate-900 text-slate-400 hover:text-slate-200'
            }`}
          >
            <Magnet className="h-3.5 w-3.5" />
            磁吸对齐
          </button>

          <button
            type="button"
            onClick={() => setShowSafeZones(v => !v)}
            className={`inline-flex items-center gap-1.5 rounded-lg border px-2.5 py-1 text-xs font-medium cursor-pointer ${
              showSafeZones
                ? 'border-sky-500/50 bg-sky-500/15 text-sky-300'
                : 'border-slate-700 bg-slate-900 text-slate-400 hover:text-slate-200'
            }`}
          >
            {showSafeZones ? <Eye className="h-3.5 w-3.5" /> : <EyeOff className="h-3.5 w-3.5" />}
            安全区与下边栏
          </button>

          <button
            type="button"
            onClick={handleResetDefault}
            className="inline-flex items-center gap-1 rounded-lg border border-slate-700 bg-slate-900 px-2.5 py-1 text-xs font-medium text-slate-300 hover:bg-slate-800 cursor-pointer"
          >
            <RotateCcw className="h-3.5 w-3.5" />
            恢复默认
          </button>

          <button
            type="button"
            onClick={handleRequestClose}
            className="inline-flex items-center gap-1 rounded-lg border border-slate-700 bg-slate-900 px-2.5 py-1 text-xs font-medium text-slate-300 hover:bg-slate-800 cursor-pointer"
          >
            <X className="h-3.5 w-3.5" />
            关闭
          </button>

          <button
            type="button"
            onClick={handleSaveAndApply}
            className="inline-flex items-center gap-1.5 rounded-lg bg-sky-500 px-3.5 py-1 text-xs font-bold text-slate-950 hover:bg-sky-400 cursor-pointer"
          >
            <Save className="h-3.5 w-3.5" />
            保存并应用
          </button>
        </div>
      </header>

      {/* 主三栏工作区 */}
      <div className="flex min-h-0 flex-1 overflow-hidden">
        {/* 左栏：组件库 */}
        <aside className="flex w-60 shrink-0 flex-col border-r border-slate-800 bg-slate-900/80 p-3">
          <div className="mb-2 flex items-center justify-between">
            <h3 className="text-xs font-bold uppercase tracking-wider text-slate-400">组件库</h3>
            <span className="font-mono text-[11px] text-slate-500">
              {draftLayout.widgets.length}/{CUSTOM_WIDGET_CATALOG.length}
            </span>
          </div>

          <div className="flex-1 space-y-3 overflow-y-auto pr-0.5">
            {CATEGORY_SECTIONS.map(section => {
              const items = CUSTOM_WIDGET_CATALOG.filter(m => m.category === section.id);
              return (
                <div key={section.id} className="space-y-1.5">
                  <div className="px-0.5 text-[10px] font-bold uppercase tracking-wider text-slate-500">
                    {section.label}
                  </div>
                  {items.map(meta => {
                    const placed = placedIds.has(meta.id);
                    const isSelected = selectedId === meta.id;
                    return (
                      <div
                        key={meta.id}
                        draggable={!placed}
                        onDragStart={e => {
                          e.dataTransfer.setData('application/x-mohud-widget', meta.id);
                          e.dataTransfer.effectAllowed = 'copy';
                        }}
                        onClick={() => {
                          if (placed) {
                            setSelectedId(meta.id);
                            setRightTab('widget');
                          }
                        }}
                        className={`rounded-lg border p-2 transition-colors ${
                          isSelected
                            ? 'border-sky-500 bg-sky-500/12'
                            : placed
                              ? 'border-slate-700/80 bg-slate-950/60 hover:border-slate-600 cursor-pointer'
                              : 'border-dashed border-slate-700 bg-slate-950/35 hover:border-sky-500/50 cursor-grab'
                        }`}
                      >
                        <div className="flex items-center justify-between gap-2">
                          <span className="text-xs font-semibold text-slate-100">{meta.name}</span>
                          {placed ? (
                            <div className="flex items-center gap-1">
                              <span className="rounded bg-emerald-500/15 px-1.5 py-0.5 text-[10px] font-medium text-emerald-300">
                                已添加
                              </span>
                              <button
                                type="button"
                                title={`移除${meta.name}`}
                                onClick={e => {
                                  e.stopPropagation();
                                  handleRemoveWidget(meta.id);
                                }}
                                className="rounded p-0.5 text-slate-400 hover:bg-rose-500/20 hover:text-rose-300 cursor-pointer"
                              >
                                <Trash2 className="h-3.5 w-3.5" />
                              </button>
                            </div>
                          ) : (
                            <button
                              type="button"
                              onClick={e => {
                                e.stopPropagation();
                                handleAddWidget(meta.id, false);
                              }}
                              className="inline-flex items-center gap-0.5 rounded bg-sky-500/20 px-1.5 py-0.5 text-[10px] font-semibold text-sky-300 hover:bg-sky-500/30 cursor-pointer"
                            >
                              <Plus className="h-3 w-3" />
                              添加
                            </button>
                          )}
                        </div>
                        <p className="mt-1 text-[10.5px] leading-snug text-slate-400">{meta.description}</p>
                        {!placed && meta.supportsBottomBar && (
                          <button
                            type="button"
                            onClick={e => {
                              e.stopPropagation();
                              handleAddWidget(meta.id, true);
                            }}
                            className="mt-1.5 inline-flex items-center gap-1 rounded border border-slate-700 bg-slate-900 px-2 py-0.5 text-[10px] font-medium text-slate-300 hover:border-emerald-500/50 hover:text-emerald-300 cursor-pointer"
                          >
                            <ArrowDownToLine className="h-3 w-3" />
                            放入下边栏
                          </button>
                        )}
                      </div>
                    );
                  })}
                </div>
              );
            })}
          </div>

          <div className="mt-2.5 rounded-lg border border-slate-800 bg-slate-950/70 p-2 text-[10.5px] leading-relaxed text-slate-400">
            <div className="font-semibold text-slate-300">快捷操作提示</div>
            <ul className="mt-1 space-y-0.5">
              <li>• 靠近边缘/中线/相邻组件自动小吸附（按住 <kbd className="rounded bg-slate-800 px-1 text-[10px]">Alt</kbd> 自由拖）</li>
              <li>• 拖入底部虚线区自动切「下边栏横排」</li>
              <li>• <kbd className="rounded bg-slate-800 px-1 text-[10px]">Delete</kbd> 移除 · 方向键微调 4px</li>
            </ul>
          </div>
        </aside>

        {/* 中栏：16:9 实时拖拽画布 */}
        <main
          className="flex min-w-0 flex-1 flex-col items-center justify-center bg-[radial-gradient(circle_at_center,#111a2c_0%,#060911_100%)] p-5"
          onClick={() => setSelectedId(null)}
        >
          <div
            ref={stageRef}
            onDragOver={handleCanvasDragOver}
            onDrop={handleCanvasDrop}
            className="relative aspect-video w-full max-w-[1280px] overflow-hidden rounded-xl border border-slate-700/90 bg-[radial-gradient(circle_at_50%_42%,#1c2c42_0%,#0e1624_58%,#070b12_100%)] shadow-2xl select-none"
          >
            {/* 底层：真实 Overlay 渲染核（100% 与桌面浮层和 OBS 同源） */}
            <iframe
              ref={iframeRef}
              title="Custom HUD Canvas Preview"
              src="/overlay?local=1&nocursor=1&preview=1&editor=1"
              className="pointer-events-none h-full w-full border-0"
            />

            {/* 中层：游戏安全区与下边栏停靠区参考线 */}
            {showSafeZones && (
              <div className="pointer-events-none absolute inset-0">
                {/* 左上消息播报区 */}
                <div
                  className="absolute rounded border border-dashed border-amber-400/35 bg-amber-400/[0.04]"
                  style={{
                    left: frames.topLeftSafe.x * stageScale,
                    top: frames.topLeftSafe.y * stageScale,
                    width: frames.topLeftSafe.w * stageScale,
                    height: frames.topLeftSafe.h * stageScale
                  }}
                >
                  <span className="inline-block rounded-br bg-amber-500/20 px-1.5 py-0.5 text-[10px] font-medium text-amber-200/80">
                    左上播报参考区
                  </span>
                </div>

                {/* 右上小地图 */}
                <div
                  className="absolute rounded border border-dashed border-rose-400/45 bg-rose-500/[0.07]"
                  style={{
                    left: frames.radar.x * stageScale,
                    top: frames.radar.y * stageScale,
                    width: frames.radar.w * stageScale,
                    height: frames.radar.h * stageScale
                  }}
                >
                  <span className="inline-block rounded-br bg-rose-500/25 px-1.5 py-0.5 text-[10px] font-medium text-rose-200">
                    小地图区
                  </span>
                </div>

                {/* 右侧原版建造栏 */}
                <div
                  className={`absolute rounded border border-dashed transition-colors ${
                    sidebarHighlighted
                      ? 'border-emerald-400 bg-emerald-500/18 shadow-[inset_0_0_24px_rgba(16,185,129,0.25)]'
                      : 'border-slate-400/35 bg-slate-500/[0.05]'
                  }`}
                  style={{
                    left: frames.sidebar.x * stageScale,
                    top: frames.sidebar.y * stageScale,
                    width: frames.sidebar.w * stageScale,
                    height: frames.sidebar.h * stageScale
                  }}
                >
                  <span className="inline-block rounded-br bg-slate-800/80 px-1.5 py-0.5 text-[10px] font-medium text-slate-300">
                    原版侧边栏
                  </span>
                </div>

                {/* 下边栏可放置空间（Bottom Bar Zone） */}
                <div
                  className={`absolute rounded-lg border-2 border-dashed transition-all ${
                    bottomBarHighlighted
                      ? 'border-emerald-400 bg-emerald-500/15 shadow-[inset_0_0_28px_rgba(16,185,129,0.25)]'
                      : 'border-sky-400/45 bg-sky-500/[0.05]'
                  }`}
                  style={{
                    left: frames.bottomBar.x * stageScale,
                    top: frames.bottomBar.y * stageScale,
                    width: frames.bottomBar.w * stageScale,
                    height: frames.bottomBar.h * stageScale
                  }}
                >
                  <div className="flex items-center justify-between px-2 py-0.5 text-[10px] font-semibold text-sky-200/85">
                    <span>下边栏可放置空间（拖入自动双行横排、去重隐藏玩家名仅留配色，自动避让右侧原生栏）</span>
                    {bottomBarHighlighted && <span className="text-emerald-300">松手即停靠下边栏</span>}
                  </div>
                </div>
              </div>
            )}

            {/* 磁性吸附对齐参考线 */}
            {activeGuides.length > 0 && (
              <div className="pointer-events-none absolute inset-0 z-40">
                {activeGuides.map((g, idx) => {
                  const colorCls =
                    g.kind === 'center'
                      ? 'bg-cyan-400 shadow-[0_0_8px_rgba(34,211,238,0.85)]'
                      : g.kind === 'widget'
                        ? 'bg-amber-400 shadow-[0_0_8px_rgba(251,191,36,0.85)]'
                        : 'bg-emerald-400 shadow-[0_0_8px_rgba(52,211,153,0.85)]';
                  const pillCls =
                    g.kind === 'center'
                      ? 'bg-cyan-500 text-slate-950'
                      : g.kind === 'widget'
                        ? 'bg-amber-400 text-slate-950'
                        : 'bg-emerald-400 text-slate-950';

                  return g.axis === 'x' ? (
                    <div
                      key={`x-${idx}`}
                      className={`absolute inset-y-0 w-[1.5px] ${colorCls}`}
                      style={{ left: g.pos * stageScale }}
                    >
                      {g.label && (
                        <span
                          className={`absolute top-2 left-1.5 rounded px-1.5 py-0.5 text-[9.5px] font-bold whitespace-nowrap shadow ${pillCls}`}
                        >
                          {g.label}
                        </span>
                      )}
                    </div>
                  ) : (
                    <div
                      key={`y-${idx}`}
                      className={`absolute inset-x-0 h-[1.5px] ${colorCls}`}
                      style={{ top: g.pos * stageScale }}
                    >
                      {g.label && (
                        <span
                          className={`absolute left-2 -top-4 rounded px-1.5 py-0.5 text-[9.5px] font-bold whitespace-nowrap shadow ${pillCls}`}
                        >
                          {g.label}
                        </span>
                      )}
                    </div>
                  );
                })}
              </div>
            )}

            {/* 顶层：可拖拽组件交互框 */}
            <div className="absolute inset-0">
              {draftLayout.widgets.map(widget => {
                const rect = resolveWidgetRect(widget, frames);
                const meta = CUSTOM_WIDGET_MAP[widget.id];
                const isSelected = selectedId === widget.id;
                const isDragging = draggingId === widget.id;
                const dockTag =
                  widget.dock === 'bottom-bar'
                    ? '下边栏横排'
                    : widget.dock === 'game-sidebar'
                      ? '贴合侧栏'
                      : ANCHOR_LABELS[widget.anchor];

                return (
                  <div
                    key={widget.id}
                    onPointerDown={e => handleWidgetPointerDown(e, widget)}
                    onPointerMove={handleWidgetPointerMove}
                    onPointerUp={handleWidgetPointerUp}
                    onPointerCancel={handleWidgetPointerUp}
                    onClick={e => {
                      e.stopPropagation();
                      setSelectedId(widget.id);
                    }}
                    style={{
                      left: rect.left * stageScale,
                      top: rect.top * stageScale,
                      width: Math.max(36, rect.effWidth * stageScale),
                      height: Math.max(28, rect.effHeight * stageScale)
                    }}
                    className={`group absolute rounded-md transition-shadow ${
                      isDragging
                        ? 'z-30 cursor-grabbing ring-2 ring-emerald-400 bg-emerald-400/10 shadow-[0_0_20px_rgba(16,185,129,0.35)]'
                        : isSelected
                          ? 'z-20 cursor-grab ring-2 ring-sky-400 bg-sky-400/[0.07] shadow-[0_0_16px_rgba(56,189,248,0.28)]'
                          : 'z-10 cursor-grab ring-1 ring-white/25 hover:ring-sky-300/80 hover:bg-sky-400/[0.05]'
                    }`}
                  >
                    <div
                      className={`absolute -top-5 left-0 flex items-center gap-1 rounded-t px-1.5 py-0.5 text-[10px] font-bold whitespace-nowrap shadow ${
                        isSelected || isDragging
                          ? 'bg-sky-500 text-slate-950 opacity-100'
                          : 'bg-slate-900/90 text-slate-200 opacity-0 group-hover:opacity-100'
                      }`}
                    >
                      <span>{meta.shortName}</span>
                      <span className="opacity-75">· {dockTag}</span>
                      <button
                        type="button"
                        title="从画布删除"
                        onClick={e => {
                          e.stopPropagation();
                          handleRemoveWidget(widget.id);
                        }}
                        className="ml-0.5 rounded p-0.5 hover:bg-black/20 cursor-pointer"
                      >
                        <X className="h-2.5 w-2.5" />
                      </button>
                    </div>
                  </div>
                );
              })}
            </div>
          </div>

          <div className="mt-2.5 flex items-center gap-4 text-[11px] text-slate-400">
            <span>基准坐标系：1920×1080（720p / 2K / 4K 自动等比缩放，非 16:9 自动按锚点对齐）</span>
          </div>
        </main>

        {/* 右栏：组件属性 + 特效强度与参数 */}
        <aside className="flex w-80 shrink-0 flex-col border-l border-slate-800 bg-slate-900/85">
          <div className="grid grid-cols-2 border-b border-slate-800 p-1.5 text-xs">
            <button
              type="button"
              onClick={() => setRightTab('widget')}
              className={`inline-flex items-center justify-center gap-1.5 rounded-md py-1.5 font-semibold cursor-pointer ${
                rightTab === 'widget' ? 'bg-slate-800 text-sky-300' : 'text-slate-400 hover:text-slate-200'
              }`}
            >
              <Sliders className="h-3.5 w-3.5" />
              组件属性
            </button>
            <button
              type="button"
              onClick={() => setRightTab('effects')}
              className={`inline-flex items-center justify-center gap-1.5 rounded-md py-1.5 font-semibold cursor-pointer ${
                rightTab === 'effects' ? 'bg-slate-800 text-amber-300' : 'text-slate-400 hover:text-slate-200'
              }`}
            >
              <Sparkles className="h-3.5 w-3.5" />
              特效强度
            </button>
          </div>

          <div className="flex-1 overflow-y-auto p-3.5">
            {rightTab === 'widget' ? (
              selectedWidget ? (
                <div className="space-y-4">
                  <div className="flex items-center justify-between border-b border-slate-800 pb-2.5">
                    <div>
                      <div className="text-sm font-bold text-slate-100">
                        {CUSTOM_WIDGET_MAP[selectedWidget.id].name}
                      </div>
                      <div className="text-[11px] text-slate-400">
                        {CUSTOM_WIDGET_MAP[selectedWidget.id].description}
                      </div>
                    </div>
                    <button
                      type="button"
                      onClick={() => handleRemoveWidget(selectedWidget.id)}
                      className="inline-flex shrink-0 items-center gap-1 rounded-lg border border-rose-500/40 bg-rose-500/15 px-2 py-1 text-[11px] font-semibold text-rose-300 hover:bg-rose-500/25 cursor-pointer"
                    >
                      <Trash2 className="h-3 w-3" />
                      删除
                    </button>
                  </div>

                  {/* 停靠模式 */}
                  <div>
                    <label className="mb-1.5 block text-xs font-semibold text-slate-300">放置区域 / 停靠模式</label>
                    <div className="grid grid-cols-2 gap-1.5 text-xs">
                      <button
                        type="button"
                        onClick={() => handleChangeDock('free')}
                        className={`rounded-lg border px-2.5 py-1.5 font-medium cursor-pointer ${
                          selectedWidget.dock === 'free'
                            ? 'border-sky-500 bg-sky-500/20 text-sky-200'
                            : 'border-slate-700 bg-slate-950 text-slate-400 hover:text-slate-200'
                        }`}
                      >
                        自由定位
                      </button>
                      {CUSTOM_WIDGET_MAP[selectedWidget.id].supportsBottomBar && (
                        <button
                          type="button"
                          onClick={() => handleChangeDock('bottom-bar')}
                          className={`rounded-lg border px-2.5 py-1.5 font-medium cursor-pointer ${
                            selectedWidget.dock === 'bottom-bar'
                              ? 'border-emerald-500 bg-emerald-500/20 text-emerald-200'
                              : 'border-slate-700 bg-slate-950 text-slate-400 hover:text-slate-200'
                          }`}
                        >
                          下边栏横排
                        </button>
                      )}
                      {CUSTOM_WIDGET_MAP[selectedWidget.id].supportsGameSidebar && (
                        <button
                          type="button"
                          onClick={() => handleChangeDock('game-sidebar')}
                          className={`col-span-2 rounded-lg border px-2.5 py-1.5 font-medium cursor-pointer ${
                            selectedWidget.dock === 'game-sidebar'
                              ? 'border-amber-500 bg-amber-500/20 text-amber-200'
                              : 'border-slate-700 bg-slate-950 text-slate-400 hover:text-slate-200'
                          }`}
                        >
                          自动贴合游戏右侧原生建造栏
                        </button>
                      )}
                    </div>
                  </div>

                  {/* 分辨率锚点 */}
                  {selectedWidget.dock !== 'game-sidebar' && (
                    <div>
                      <label className="mb-1.5 block text-xs font-semibold text-slate-300">
                        多分辨率对齐锚点
                      </label>
                      <select
                        value={selectedWidget.anchor}
                        onChange={e => handleChangeAnchor(e.target.value as WidgetAnchor)}
                        className="w-full rounded-lg border border-slate-700 bg-slate-950 px-2.5 py-1.5 text-xs text-slate-200 cursor-pointer"
                      >
                        {(['top-left', 'top-center', 'top-right', 'bottom-left', 'bottom-center', 'bottom-right'] as WidgetAnchor[]).map(
                          a => (
                            <option key={a} value={a}>
                              {ANCHOR_LABELS[a]}
                            </option>
                          )
                        )}
                      </select>
                    </div>
                  )}

                  {/* 排列方向 */}
                  {selectedWidget.id !== 'top-scoreboard' &&
                    selectedWidget.id !== 'match-score-center' &&
                    selectedWidget.dock !== 'game-sidebar' && (
                    <div>
                      <label className="mb-1.5 block text-xs font-semibold text-slate-300">排列方向</label>
                      <div className="grid grid-cols-3 gap-1.5 text-xs">
                        {(
                          [
                            ['auto', '自动'],
                            ['vertical', '竖排'],
                            ['horizontal', '横排']
                          ] as Array<[WidgetOrientation, string]>
                        ).map(([val, label]) => (
                          <button
                            key={val}
                            type="button"
                            onClick={() => {
                              const meta = CUSTOM_WIDGET_MAP[selectedWidget.id];
                              const sizePatch =
                                val === 'horizontal'
                                  ? meta.defaultHorizontalSize
                                  : val === 'vertical'
                                    ? meta.defaultVerticalSize
                                    : undefined;
                              const gridPatch = isIconGridWidget(selectedWidget.id)
                                ? val === 'horizontal'
                                  ? { grid_cols: 0, grid_rows: 2 }
                                  : val === 'vertical'
                                    ? { grid_cols: 0, grid_rows: 0 }
                                    : {}
                                : {};
                              updateSelectedWidget({ orientation: val, ...(sizePatch ?? {}), ...gridPatch });
                            }}
                            className={`rounded-lg border py-1.5 font-medium cursor-pointer ${
                              selectedWidget.orientation === val
                                ? 'border-sky-500 bg-sky-500/20 text-sky-200'
                                : 'border-slate-700 bg-slate-950 text-slate-400 hover:text-slate-200'
                            }`}
                          >
                            {label}
                          </button>
                        ))}
                      </div>
                    </div>
                  )}

                  {/* 单位/支援技能显示数量与网格控制 */}
                  {isIconGridWidget(selectedWidget.id) &&
                    (() => {
                      const effOrientation = resolveEffectiveOrientation(selectedWidget);
                      const teamPlayers = Math.max(
                        1,
                        previewMode === '3v3'
                          ? 3
                          : previewMode === '2v2'
                            ? 2
                            : previewMode === 'live'
                              ? Math.max(1, Math.ceil((previewSnapshot.players.filter(p => !p.is_observer_house).length || 2) / 2))
                              : 1
                      );
                      const isUnit = selectedWidget.id.startsWith('unit-rail');
                      const itemWord = isUnit ? '单位' : '技能';
                      const metrics = computeIconGridMetrics({
                        orientation: effOrientation,
                        widthPx: selectedWidget.w,
                        heightPx: selectedWidget.h,
                        playerCount: teamPlayers,
                        gridCols: selectedWidget.grid_cols,
                        gridRows: selectedWidget.grid_rows,
                        maxItems: selectedWidget.max_items,
                        defaultMaxCap: isUnit ? 24 : 36
                      });
                      const curMax = selectedWidget.max_items ?? 0;
                      const curCols = selectedWidget.grid_cols ?? 0;
                      const curRows = selectedWidget.grid_rows ?? 0;
                      const showOverflow = selectedWidget.show_overflow !== false;

                      const fitBoxFor = (nextCols: number, nextRows: number, nextMax: number) => {
                        const targetCount = nextMax > 0 ? nextMax : Math.max(1, (nextCols || metrics.cols) * (nextRows || metrics.rows));
                        let cols = nextCols;
                        let rows = nextRows;
                        if (effOrientation === 'horizontal') {
                          rows = rows > 0 ? rows : 2;
                          cols = cols > 0 ? cols : Math.max(1, Math.min(12, Math.ceil(targetCount / rows)));
                        } else {
                          cols = cols > 0 ? cols : Math.max(1, metrics.cols || 2);
                          rows = rows > 0 ? rows : Math.max(1, Math.min(12, Math.ceil(targetCount / cols)));
                        }
                        return computeIdealGridBoxSize({
                          orientation: effOrientation,
                          cols,
                          rows,
                          playerCount: teamPlayers
                        });
                      };

                      return (
                        <div className="space-y-3 rounded-lg border border-slate-800 bg-slate-950/75 p-2.5">
                          <div className="flex items-center justify-between">
                            <span className="text-xs font-semibold text-sky-300">{itemWord}显示数量与网格</span>
                            <span className="font-mono text-[10.5px] text-slate-400">
                              {metrics.cols}列×{metrics.rows}行 · 最多 {metrics.effectiveMax} 个
                            </span>
                          </div>

                          {/* 最多显示数量 */}
                          <div>
                            <div className="mb-1 flex items-center justify-between text-[11px]">
                              <span className="text-slate-300">每位选手最多显示{itemWord}</span>
                              <span className="font-mono font-semibold text-sky-300">
                                {curMax <= 0 ? `自动（当前 ${metrics.effectiveMax} 个）` : `${curMax} 个`}
                              </span>
                            </div>
                            <input
                              type="range"
                              min={0}
                              max={36}
                              step={1}
                              value={curMax}
                              onChange={e => updateSelectedWidget({ max_items: Number(e.target.value) })}
                              className="w-full accent-sky-500"
                            />
                            <div className="mt-1.5 grid grid-cols-6 gap-1 text-[10px]">
                              {[0, 4, 6, 8, 12, 16].map(val => (
                                <button
                                  key={val}
                                  type="button"
                                  onClick={() => updateSelectedWidget({ max_items: val })}
                                  className={`rounded border py-0.5 font-mono cursor-pointer ${
                                    curMax === val
                                      ? 'border-sky-500 bg-sky-500/20 text-sky-200'
                                      : 'border-slate-700 bg-slate-900 text-slate-400 hover:text-slate-200'
                                  }`}
                                >
                                  {val === 0 ? '自动' : val}
                                </button>
                              ))}
                            </div>
                            {curMax > metrics.capacity && (
                              <div className="mt-1.5 text-[10.5px] leading-snug text-amber-300/90">
                                当前框体容量为 {metrics.capacity} 格，不足以排下 {curMax} 个{itemWord}，可点下方自动适配尺寸。
                              </div>
                            )}
                          </div>

                          {/* 固定列数与行数 */}
                          <div className="grid grid-cols-2 gap-2 text-[11px]">
                            <div>
                              <label className="mb-1 block text-slate-400">每行列数</label>
                              <select
                                value={curCols}
                                onChange={e => {
                                  const nextCols = Number(e.target.value);
                                  const patch: Partial<CustomWidgetPlacement> = { grid_cols: nextCols };
                                  if (nextCols > 0) {
                                    const ideal = fitBoxFor(nextCols, curRows, curMax);
                                    patch.w = ideal.w;
                                  }
                                  updateSelectedWidget(patch);
                                }}
                                className="w-full rounded border border-slate-700 bg-slate-900 px-2 py-1 text-xs text-slate-200 cursor-pointer"
                              >
                                <option value={0}>自动 ({metrics.fitCols} 列)</option>
                                {[1, 2, 3, 4, 5, 6, 8, 10].map(c => (
                                  <option key={c} value={c}>
                                    固定 {c} 列
                                  </option>
                                ))}
                              </select>
                            </div>
                            <div>
                              <label className="mb-1 block text-slate-400">显示行数</label>
                              <select
                                value={curRows}
                                onChange={e => {
                                  const nextRows = Number(e.target.value);
                                  const patch: Partial<CustomWidgetPlacement> = { grid_rows: nextRows };
                                  if (nextRows > 0) {
                                    const ideal = fitBoxFor(curCols, nextRows, curMax);
                                    patch.h = ideal.h;
                                  }
                                  updateSelectedWidget(patch);
                                }}
                                className="w-full rounded border border-slate-700 bg-slate-900 px-2 py-1 text-xs text-slate-200 cursor-pointer"
                              >
                                <option value={0}>自动 ({metrics.fitRows} 行)</option>
                                {[1, 2, 3, 4, 6, 8, 10, 12].map(r => (
                                  <option key={r} value={r}>
                                    固定 {r} 行
                                  </option>
                                ))}
                              </select>
                            </div>
                          </div>

                          {/* 溢出角标开关 + 一键适配框体 */}
                          <div className="flex items-center justify-between text-[11px]">
                            <span className="text-slate-300">超出时末格显示 +N 角标</span>
                            <input
                              type="checkbox"
                              checked={showOverflow}
                              onChange={e => updateSelectedWidget({ show_overflow: e.target.checked })}
                              className="h-3.5 w-3.5 accent-sky-500 cursor-pointer"
                            />
                          </div>

                          <button
                            type="button"
                            onClick={() => {
                              const ideal = fitBoxFor(curCols, curRows, curMax);
                              updateSelectedWidget({ w: ideal.w, h: ideal.h });
                            }}
                            className="w-full rounded-md border border-sky-500/40 bg-sky-500/15 py-1 text-[11px] font-semibold text-sky-200 hover:bg-sky-500/25 cursor-pointer"
                          >
                            按数量与网格自动适配框体尺寸
                          </button>
                        </div>
                      );
                    })()}

                  {/* 视觉风格覆盖 */}
                  <div>
                    <label className="mb-1.5 block text-xs font-semibold text-slate-300">单组件视觉风格</label>
                    <select
                      value={selectedWidget.variant}
                      onChange={e => updateSelectedWidget({ variant: e.target.value as WidgetVariantChoice })}
                      className="w-full rounded-lg border border-slate-700 bg-slate-950 px-2.5 py-1.5 text-xs text-slate-200 cursor-pointer"
                    >
                      <option value="inherit">跟随画布基准风格</option>
                      <option value="wing">现代赛事翼形</option>
                      <option value="floating">轻透清晰悬浮</option>
                      <option value="classic">经典通栏</option>
                    </select>
                  </div>

                  {/* 缩放比例与尺寸 */}
                  {selectedWidget.dock !== 'game-sidebar' && (
                    <>
                      <div>
                        <div className="mb-1 flex items-center justify-between text-xs">
                          <span className="font-semibold text-slate-300">整体缩放比例</span>
                          <span className="font-mono text-sky-300">{Math.round(selectedWidget.scale * 100)}%</span>
                        </div>
                        <input
                          type="range"
                          min={0.6}
                          max={1.4}
                          step={0.05}
                          value={selectedWidget.scale}
                          onChange={e => updateSelectedWidget({ scale: Number(e.target.value) })}
                          className="w-full accent-sky-500"
                        />
                      </div>

                      <div className="grid grid-cols-2 gap-2.5">
                        <div>
                          <div className="mb-1 flex items-center justify-between text-[11px] text-slate-400">
                            <span>容器宽度</span>
                            <span className="font-mono text-slate-200">{Math.round(selectedWidget.w)}px</span>
                          </div>
                          <input
                            type="range"
                            min={selectedWidget.id === 'top-scoreboard' ? 680 : 84}
                            max={1752}
                            step={8}
                            value={selectedWidget.w}
                            onChange={e => updateSelectedWidget({ w: Number(e.target.value) })}
                            className="w-full accent-sky-500"
                          />
                        </div>
                        <div>
                          <div className="mb-1 flex items-center justify-between text-[11px] text-slate-400">
                            <span>容器高度</span>
                            <span className="font-mono text-slate-200">{Math.round(selectedWidget.h)}px</span>
                          </div>
                          <input
                            type="range"
                            min={68}
                            max={920}
                            step={8}
                            value={selectedWidget.h}
                            onChange={e => updateSelectedWidget({ h: Number(e.target.value) })}
                            className="w-full accent-sky-500"
                          />
                        </div>
                      </div>
                    </>
                  )}
                </div>
              ) : (
                <div className="py-12 text-center text-xs text-slate-400">
                  点击画布上的任意组件即可调整其停靠方式、方向、缩放与尺寸，或切换至「特效强度」标签调节动效参数。
                </div>
              )
            ) : (
              /* 特效强度与参数面板 */
              <div className="space-y-4">
                <div>
                  <div className="mb-1.5 flex items-center justify-between">
                    <span className="text-xs font-semibold text-slate-300">特效强度预设（全局生效）</span>
                    <span className="text-[10px] text-slate-400">内置与自定义共用</span>
                  </div>
                  <div className="grid grid-cols-4 gap-1 text-xs">
                    {(
                      [
                        ['off', '关闭'],
                        ['subtle', '克制'],
                        ['vivid', '鲜明']
                      ] as Array<[Exclude<EffectPresetId, 'custom'>, string]>
                    ).map(([id, label]) => (
                      <button
                        key={id}
                        type="button"
                        onClick={() => applyEffectPreset(id)}
                        className={`rounded-lg border py-1.5 font-semibold cursor-pointer ${
                          draftEffects.preset === id
                            ? 'border-amber-400 bg-amber-400/20 text-amber-200'
                            : 'border-slate-700 bg-slate-950 text-slate-400 hover:text-slate-200'
                        }`}
                      >
                        {label}
                      </button>
                    ))}
                    <div
                      className={`grid place-items-center rounded-lg border py-1.5 font-semibold ${
                        draftEffects.preset === 'custom'
                          ? 'border-sky-400 bg-sky-400/20 text-sky-200'
                          : 'border-slate-800 bg-slate-950/40 text-slate-500'
                      }`}
                    >
                      自定义
                    </div>
                  </div>
                </div>

                {/* 一键试播特效 */}
                <div className="rounded-lg border border-slate-800 bg-slate-950/70 p-2.5">
                  <div className="mb-2 flex items-center gap-1.5 text-[11px] font-semibold text-sky-300">
                    <Play className="h-3 w-3" />
                    画布内一键试播特效（实时看手感）
                  </div>
                  <div className="grid grid-cols-2 gap-1.5 text-[11px]">
                    <button
                      type="button"
                      onClick={() => triggerDemo('count')}
                      className="rounded border border-slate-700 bg-slate-900 px-2 py-1 font-medium text-slate-200 hover:border-sky-500/60 hover:text-sky-200 cursor-pointer"
                    >
                      试播数字增减
                    </button>
                    <button
                      type="button"
                      onClick={() => triggerDemo('swap')}
                      className="rounded border border-slate-700 bg-slate-900 px-2 py-1 font-medium text-slate-200 hover:border-sky-500/60 hover:text-sky-200 cursor-pointer"
                    >
                      试播 FLIP 换位
                    </button>
                    <button
                      type="button"
                      onClick={() => triggerDemo('hero-ko')}
                      className="rounded border border-slate-700 bg-slate-900 px-2 py-1 font-medium text-slate-200 hover:border-rose-500/60 hover:text-rose-200 cursor-pointer"
                    >
                      试播英雄阵亡
                    </button>
                    <button
                      type="button"
                      onClick={() => triggerDemo('queue-finish')}
                      className="rounded border border-slate-700 bg-slate-900 px-2 py-1 font-medium text-slate-200 hover:border-emerald-500/60 hover:text-emerald-200 cursor-pointer"
                    >
                      试播队列完工
                    </button>
                  </div>
                </div>

                {/* 英雄特效 */}
                <div className="space-y-2.5 border-t border-slate-800 pt-3">
                  <div className="text-[11px] font-bold uppercase tracking-wider text-amber-300/90">英雄与史诗单位</div>
                  <div>
                    <div className="mb-1 flex justify-between text-xs">
                      <span className="text-slate-300">英雄鎏金光效强度</span>
                      <span className="font-mono text-amber-300">{Math.round(draftEffects.hero_glow_intensity * 100)}%</span>
                    </div>
                    <input
                      type="range"
                      min={0}
                      max={2}
                      step={0.1}
                      value={draftEffects.hero_glow_intensity}
                      onChange={e => updateEffects({ hero_glow_intensity: Number(e.target.value) })}
                      className="w-full accent-amber-400"
                    />
                  </div>
                  <div>
                    <div className="mb-1 flex justify-between text-xs">
                      <span className="text-slate-300">英雄掠光周期</span>
                      <span className="font-mono text-amber-300">
                        {draftEffects.hero_sheen_period_sec <= 0 ? '关闭' : `${draftEffects.hero_sheen_period_sec.toFixed(1)}s`}
                      </span>
                    </div>
                    <input
                      type="range"
                      min={0}
                      max={12}
                      step={0.5}
                      value={draftEffects.hero_sheen_period_sec}
                      onChange={e => {
                        const v = Number(e.target.value);
                        updateEffects({ hero_sheen_period_sec: v > 0 && v < 2 ? 2 : v });
                      }}
                      className="w-full accent-amber-400"
                    />
                  </div>
                  <div>
                    <div className="mb-1 flex justify-between text-xs">
                      <span className="text-slate-300">英雄阵亡残影时长</span>
                      <span className="font-mono text-rose-300">
                        {draftEffects.hero_ko_ms <= 0 ? '关闭' : `${draftEffects.hero_ko_ms}ms`}
                      </span>
                    </div>
                    <input
                      type="range"
                      min={0}
                      max={1500}
                      step={50}
                      value={draftEffects.hero_ko_ms}
                      onChange={e => {
                        const v = Number(e.target.value);
                        updateEffects({ hero_ko_ms: v > 0 && v < 300 ? 300 : v });
                      }}
                      className="w-full accent-rose-400"
                    />
                  </div>
                  <div>
                    <div className="mb-1 flex justify-between text-xs">
                      <span className="text-slate-300">史诗单位紫光强度</span>
                      <span className="font-mono text-purple-300">{Math.round(draftEffects.epic_glow_intensity * 100)}%</span>
                    </div>
                    <input
                      type="range"
                      min={0}
                      max={2}
                      step={0.1}
                      value={draftEffects.epic_glow_intensity}
                      onChange={e => updateEffects({ epic_glow_intensity: Number(e.target.value) })}
                      className="w-full accent-purple-400"
                    />
                  </div>
                </div>

                {/* 数字与换位特效 */}
                <div className="space-y-2.5 border-t border-slate-800 pt-3">
                  <div className="text-[11px] font-bold uppercase tracking-wider text-sky-300/90">数字跳动与排位换位</div>
                  <div>
                    <div className="mb-1 flex justify-between text-xs">
                      <span className="text-slate-300">数字增减弹跳强度</span>
                      <span className="font-mono text-sky-300">
                        {draftEffects.count_delta_scale <= 0 ? '关闭' : `${Math.round(draftEffects.count_delta_scale * 100)}%`}
                      </span>
                    </div>
                    <input
                      type="range"
                      min={0}
                      max={2}
                      step={0.1}
                      value={draftEffects.count_delta_scale}
                      onChange={e => updateEffects({ count_delta_scale: Number(e.target.value) })}
                      className="w-full accent-sky-400"
                    />
                  </div>
                  <div>
                    <div className="mb-1 flex justify-between text-xs">
                      <span className="text-slate-300">数字动效持续时长</span>
                      <span className="font-mono text-sky-300">{draftEffects.count_delta_ms}ms</span>
                    </div>
                    <input
                      type="range"
                      min={200}
                      max={1000}
                      step={40}
                      value={draftEffects.count_delta_ms}
                      onChange={e => updateEffects({ count_delta_ms: Number(e.target.value) })}
                      className="w-full accent-sky-400"
                    />
                  </div>
                  <div className="flex items-center justify-between pt-0.5 text-xs">
                    <span className="text-slate-300">单位 FLIP 平滑换位</span>
                    <input
                      type="checkbox"
                      checked={draftEffects.flip_enabled}
                      onChange={e => updateEffects({ flip_enabled: e.target.checked })}
                      className="h-4 w-4 accent-sky-500 cursor-pointer"
                    />
                  </div>
                  {draftEffects.flip_enabled && (
                    <div>
                      <div className="mb-1 flex justify-between text-xs">
                        <span className="text-slate-300">换位滑动时长</span>
                        <span className="font-mono text-sky-300">{draftEffects.flip_duration_ms}ms</span>
                      </div>
                      <input
                        type="range"
                        min={100}
                        max={600}
                        step={20}
                        value={draftEffects.flip_duration_ms}
                        onChange={e => updateEffects({ flip_duration_ms: Number(e.target.value) })}
                        className="w-full accent-sky-400"
                      />
                    </div>
                  )}
                </div>

                {/* 建造队列完工扫光 */}
                <div className="space-y-2.5 border-t border-slate-800 pt-3">
                  <div className="flex items-center justify-between">
                    <span className="text-[11px] font-bold uppercase tracking-wider text-emerald-300/90">
                      建造队列完工扫光
                    </span>
                    <input
                      type="checkbox"
                      checked={draftEffects.queue_finish_enabled}
                      onChange={e => updateEffects({ queue_finish_enabled: e.target.checked })}
                      className="h-4 w-4 accent-emerald-500 cursor-pointer"
                    />
                  </div>
                  {draftEffects.queue_finish_enabled && (
                    <>
                      <div>
                        <div className="mb-1 flex justify-between text-xs">
                          <span className="text-slate-300">扫光亮度强度</span>
                          <span className="font-mono text-emerald-300">
                            {Math.round(draftEffects.queue_finish_intensity * 100)}%
                          </span>
                        </div>
                        <input
                          type="range"
                          min={0}
                          max={2}
                          step={0.1}
                          value={draftEffects.queue_finish_intensity}
                          onChange={e => updateEffects({ queue_finish_intensity: Number(e.target.value) })}
                          className="w-full accent-emerald-400"
                        />
                      </div>
                      <div>
                        <div className="mb-1 flex justify-between text-xs">
                          <span className="text-slate-300">扫光时长</span>
                          <span className="font-mono text-emerald-300">{draftEffects.queue_finish_ms}ms</span>
                        </div>
                        <input
                          type="range"
                          min={300}
                          max={1200}
                          step={40}
                          value={draftEffects.queue_finish_ms}
                          onChange={e => updateEffects({ queue_finish_ms: Number(e.target.value) })}
                          className="w-full accent-emerald-400"
                        />
                      </div>
                    </>
                  )}
                </div>
              </div>
            )}
          </div>
        </aside>
      </div>
    </div>
  );
};
