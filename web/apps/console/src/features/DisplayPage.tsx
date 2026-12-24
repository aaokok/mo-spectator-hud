import React, { useId } from 'react';
import {
  HUD_LAYOUT_OPTIONS,
  normalizeCustomLayout,
  normalizeEffectSettings,
  type AppStatus,
  type ControlState,
  type HotkeyConfig
} from '@mo-hud/shared';
import { LayoutGrid } from 'lucide-react';
import { SectionCard, SwitchRow } from '../components/ui';

interface DisplayPageProps {
  control: ControlState;
  status: AppStatus | null;
  onPatchControl: (patch: Partial<ControlState>) => void;
  onOverlayChange: (visible?: boolean, topmost?: boolean) => void;
  onUpdateHotkeys: (hk: Partial<HotkeyConfig>) => void;
  onOpenLayoutEditor: () => void;
}

export const DisplayPage: React.FC<DisplayPageProps> = ({
  control,
  status,
  onPatchControl,
  onOverlayChange,
  onUpdateHotkeys,
  onOpenLayoutEditor
}) => {
  const customLayout = normalizeCustomLayout(control.custom_layout);
  const effectSettings = normalizeEffectSettings(control.effect_settings, control.enable_unit_effects);
  const effectPresetLabel =
    effectSettings.preset === 'off'
      ? '关闭'
      : effectSettings.preset === 'vivid'
        ? '鲜明'
        : effectSettings.preset === 'custom'
          ? '自定义'
          : '克制';
  const matchNameId = useId();
  const modeLabelId = useId();
  const toggleVisibleId = useId();
  const toggleTopmostId = useId();

  return (
    <div className="grid gap-4 lg:grid-cols-2">
      <div className="space-y-4">
        <SectionCard title="赛事标题与局分" subtitle="修改后立即经 SSE 同步至桌面浮层与 OBS">
          <div className="space-y-3">
            <div>
              <label htmlFor={matchNameId} className="mb-1 block text-xs text-slate-500 dark:text-slate-400">
                赛事 / 场次标题
              </label>
              <input
                id={matchNameId}
                type="text"
                value={control.match_name}
                onChange={e => onPatchControl({ match_name: e.target.value })}
                placeholder="例如：MO 3.3.6 冬季杯 · BO5"
                className="w-full rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-sky-500 focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-sky-500 dark:border-slate-700 dark:bg-slate-950 dark:text-slate-100"
              />
            </div>

            <div className="grid grid-cols-2 gap-3">
              <div className="rounded-lg border border-slate-200 bg-slate-50 p-3 dark:border-slate-800 dark:bg-slate-950/60">
                <div className="text-xs font-medium text-sky-600 dark:text-sky-400">左队（分队 A）比分</div>
                <div className="mt-2 flex items-center gap-2">
                  <button
                    type="button"
                    aria-label="减少左队比分"
                    onClick={() => onPatchControl({ score_l: Math.max(0, control.score_l - 1) })}
                    className="h-8 w-8 rounded border border-slate-300 bg-white font-bold text-slate-700 hover:bg-slate-100 cursor-pointer dark:border-transparent dark:bg-slate-800 dark:text-slate-100 dark:hover:bg-slate-700"
                  >
                    -
                  </button>
                  <span className="flex-1 text-center font-mono text-2xl font-black text-slate-900 dark:text-slate-100">
                    {control.score_l}
                  </span>
                  <button
                    type="button"
                    aria-label="增加左队比分"
                    onClick={() => onPatchControl({ score_l: Math.min(99, control.score_l + 1) })}
                    className="h-8 w-8 rounded bg-sky-600 font-bold text-white hover:bg-sky-500 cursor-pointer dark:bg-sky-500 dark:text-slate-950 dark:hover:bg-sky-400"
                  >
                    +
                  </button>
                </div>
              </div>

              <div className="rounded-lg border border-slate-200 bg-slate-50 p-3 dark:border-slate-800 dark:bg-slate-950/60">
                <div className="text-xs font-medium text-rose-600 dark:text-rose-400">右队（分队 B）比分</div>
                <div className="mt-2 flex items-center gap-2">
                  <button
                    type="button"
                    aria-label="减少右队比分"
                    onClick={() => onPatchControl({ score_r: Math.max(0, control.score_r - 1) })}
                    className="h-8 w-8 rounded border border-slate-300 bg-white font-bold text-slate-700 hover:bg-slate-100 cursor-pointer dark:border-transparent dark:bg-slate-800 dark:text-slate-100 dark:hover:bg-slate-700"
                  >
                    -
                  </button>
                  <span className="flex-1 text-center font-mono text-2xl font-black text-slate-900 dark:text-slate-100">
                    {control.score_r}
                  </span>
                  <button
                    type="button"
                    aria-label="增加右队比分"
                    onClick={() => onPatchControl({ score_r: Math.min(99, control.score_r + 1) })}
                    className="h-8 w-8 rounded bg-rose-600 font-bold text-white hover:bg-rose-500 cursor-pointer dark:bg-rose-500 dark:text-slate-950 dark:hover:bg-rose-400"
                  >
                    +
                  </button>
                </div>
              </div>
            </div>

            <div>
              <label htmlFor={modeLabelId} className="mb-1 block text-xs text-slate-500 dark:text-slate-400">
                自定义模式标签（留空则自动识别 LAN/遭遇战）
              </label>
              <input
                id={modeLabelId}
                type="text"
                value={control.mode_label}
                onChange={e => onPatchControl({ mode_label: e.target.value })}
                placeholder="留空自动"
                className="w-full rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm text-slate-900 focus:border-sky-500 focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-sky-500 dark:border-slate-700 dark:bg-slate-950 dark:text-slate-100"
              />
            </div>
          </div>
        </SectionCard>

        <SectionCard title="画面与排版行为" subtitle="所有配置均实时生效于桌面与 OBS">
          {/* HUD 布局方案下拉选择（支持 A / C / 经典 热切换，并预留自定义入口） */}
          <div className="mb-3 rounded-lg border border-slate-200 bg-slate-50/90 p-3 dark:border-slate-800 dark:bg-slate-950/60">
            <div className="flex items-center justify-between gap-2">
              <label htmlFor="hud-layout-select" className="text-xs font-semibold text-slate-800 dark:text-slate-200">
                HUD 布局方案
              </label>
              <span className="rounded bg-sky-100 px-1.5 py-0.5 text-[10px] font-medium text-sky-700 dark:bg-sky-500/15 dark:text-sky-300">
                实时热切换
              </span>
            </div>
            <select
              id="hud-layout-select"
              value={
                HUD_LAYOUT_OPTIONS.some(o => o.id === control.layout_id && !o.reserved)
                  ? control.layout_id
                  : 'esports-wing'
              }
              onChange={e => {
                const next = e.target.value;
                if (next === 'custom-reserved') return;
                onPatchControl({ layout_id: next });
              }}
              className="mt-2 w-full rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm font-medium text-slate-900 focus:border-sky-500 focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-sky-500 cursor-pointer dark:border-slate-700 dark:bg-slate-900 dark:text-slate-100"
            >
              {HUD_LAYOUT_OPTIONS.map(opt => (
                <option key={opt.id} value={opt.id} disabled={Boolean(opt.reserved)}>
                  {opt.name}
                </option>
              ))}
            </select>
            <p className="mt-1.5 text-[11px] leading-relaxed text-slate-500 dark:text-slate-400">
              {(HUD_LAYOUT_OPTIONS.find(o => o.id === control.layout_id) ?? HUD_LAYOUT_OPTIONS[0]).description}
            </p>
            <div className="mt-2.5 flex flex-wrap items-center justify-between gap-2 border-t border-slate-200/80 pt-2.5 dark:border-slate-800">
              <div className="text-[11px] text-slate-500 dark:text-slate-400">
                已配置 <strong className="text-slate-800 dark:text-slate-200">{customLayout.widgets.length}</strong> 个画布组件 · 特效档位：
                <strong className="text-sky-600 dark:text-sky-400">{effectPresetLabel}</strong>
              </div>
              <button
                type="button"
                onClick={onOpenLayoutEditor}
                className="inline-flex items-center gap-1.5 rounded-lg bg-sky-600 px-3 py-1.5 text-xs font-semibold text-white hover:bg-sky-500 cursor-pointer dark:bg-sky-500 dark:text-slate-950 dark:hover:bg-sky-400"
              >
                <LayoutGrid className="h-3.5 w-3.5" />
                打开画布与特效编辑器
              </button>
            </div>
          </div>

          <SwitchRow
            label="单位图标特效系统"
            description="开启收敛版英雄雅金细框与微光掠影（纯 GPU 合成层；纳米同步与复制体语义标识常驻，数字微动效不晃图标）"
            badge="插件化"
            checked={control.enable_unit_effects}
            onChange={v => onPatchControl({ enable_unit_effects: v })}
          />
          <SwitchRow
            label="Esc 菜单时自动隐藏队列"
            description="多人局按 Esc 打开游戏菜单时收起右侧建造队列，防止遮挡选项按钮"
            checked={control.hide_queue_on_menu}
            onChange={v => onPatchControl({ hide_queue_on_menu: v })}
          />
          <SwitchRow
            label="顶栏左上让位"
            description="为左上角游戏事件 / 超武播报文字留出视觉通道（默认关）"
            checked={control.yield_top_left}
            onChange={v => onPatchControl({ yield_top_left: v })}
          />
          <SwitchRow
            label="等待对局占位提示"
            description="仅作用于本机桌面浮层；OBS 浏览器源在无对局时始终保持全透明"
            checked={control.show_wait_hint}
            onChange={v => onPatchControl({ show_wait_hint: v })}
          />
          <SwitchRow
            label="观察者门槛限制"
            description="开启后仅在观战视角渲染 HUD（默认关闭，便于单机/遭遇战测试）"
            checked={control.observer_gate}
            onChange={v => onPatchControl({ observer_gate: v })}
          />
        </SectionCard>
      </div>

      <div className="space-y-4">
        <SectionCard title="桌面透明浮层控制" subtitle="由 WPF 原生透明穿透窗口驱动，不影响 OBS 输出">
          <SwitchRow
            label="浮层置顶显示"
            description="始终悬浮在游戏窗口最上层（窗口化/无边框窗口化下生效）"
            checked={status?.overlay_topmost ?? true}
            onChange={v => onOverlayChange(undefined, v)}
          />
          <SwitchRow
            label="游戏失焦时自动隐藏"
            description="切出游戏或最小化时自动隐藏浮层，回到游戏瞬间恢复"
            checked={control.auto_hide_on_blur}
            onChange={v => onPatchControl({ auto_hide_on_blur: v })}
          />
          <SwitchRow
            label="鼠标指针指示器"
            description="鼠标移到不透明面板上方时在浮层补画白色定位圆点"
            checked={control.cursor_indicator}
            onChange={v => onPatchControl({ cursor_indicator: v })}
          />
          <SwitchRow
            label="仅在面板遮挡时显示指针"
            description="避免游戏战斗区域出现多余指针圆点"
            checked={control.cursor_only_when_covered}
            onChange={v => onPatchControl({ cursor_only_when_covered: v })}
          />
        </SectionCard>

        <SectionCard title="全局快捷键" subtitle="通过 Win32 RegisterHotKey 绑定，冲突时自动降级不崩溃">
          <SwitchRow
            label="启用全局热键"
            description="关闭时不会占用任何系统热键组合"
            checked={status?.hotkeys?.enabled ?? false}
            onChange={v => onUpdateHotkeys({ enabled: v })}
          />
          <div className="mt-3 grid grid-cols-2 gap-3 text-xs">
            <div>
              <label htmlFor={toggleVisibleId} className="mb-1 block text-slate-500 dark:text-slate-400">
                显示/隐藏浮层
              </label>
              <input
                id={toggleVisibleId}
                type="text"
                defaultValue={status?.hotkeys?.toggle_visible ?? 'Ctrl+Alt+H'}
                onBlur={e => onUpdateHotkeys({ toggle_visible: e.target.value })}
                spellCheck={false}
                autoCorrect="off"
                autoCapitalize="none"
                className="w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 font-mono text-slate-800 focus:border-sky-500 focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-sky-500 dark:border-slate-700 dark:bg-slate-950 dark:text-slate-200"
              />
            </div>
            <div>
              <label htmlFor={toggleTopmostId} className="mb-1 block text-slate-500 dark:text-slate-400">
                切换置顶状态
              </label>
              <input
                id={toggleTopmostId}
                type="text"
                defaultValue={status?.hotkeys?.toggle_topmost ?? 'Ctrl+Alt+T'}
                onBlur={e => onUpdateHotkeys({ toggle_topmost: e.target.value })}
                spellCheck={false}
                autoCorrect="off"
                autoCapitalize="none"
                className="w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 font-mono text-slate-800 focus:border-sky-500 focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-sky-500 dark:border-slate-700 dark:bg-slate-950 dark:text-slate-200"
              />
            </div>
          </div>
          {status?.hotkeys?.error && (
            <p className="mt-2 text-xs text-amber-600 dark:text-amber-300">热键状态提示：{status.hotkeys.error}</p>
          )}
        </SectionCard>
      </div>
    </div>
  );
};
