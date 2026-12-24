import type React from 'react';
import { normalizeEffectSettings, type ControlState, type HudEffectSettings } from '@mo-hud/shared';

export interface ResolvedEffectRuntime {
  settings: HudEffectSettings;
  cssVars: React.CSSProperties;
  dynamicEnabled: boolean;
  flipEnabled: boolean;
  flipDurationMs: number;
  countDeltaEnabled: boolean;
  countDeltaMs: number;
  heroKoMs: number;
  queueFinishEnabled: boolean;
  queueFinishMs: number;
}

/**
 * 将 ControlState 中的特效参数转换为纯 CSS 变量与运行时开关：
 * 既兼容内置布局与自定义布局，又保持零额外 React 重渲染开销。
 */
export function resolveEffectRuntime(control: ControlState): ResolvedEffectRuntime {
  const s = normalizeEffectSettings(control.effect_settings, control.enable_unit_effects);
  const dynamicEnabled = control.enable_unit_effects && s.preset !== 'off';

  const heroGlow = dynamicEnabled ? s.hero_glow_intensity : 0;
  const heroBorderAlpha = Math.min(1, 0.52 + 0.22 * heroGlow);
  const heroInsetAlpha = Math.min(0.65, 0.22 * heroGlow);
  const heroOuterAlpha = Math.min(0.7, 0.16 * heroGlow);
  const heroOuterBlur = Math.round(5 + 5 * heroGlow);
  const heroSheenAlpha = dynamicEnabled && s.hero_sheen_period_sec > 0 ? Math.min(0.65, 0.18 * heroGlow) : 0;
  const heroSheenAnim =
    dynamicEnabled && s.hero_sheen_period_sec > 0 && heroGlow > 0
      ? `fx-sheen ${s.hero_sheen_period_sec.toFixed(2)}s ease-in-out infinite`
      : 'none';

  const epicGlow = dynamicEnabled ? s.epic_glow_intensity : 0;
  const epicBorderAlpha = Math.min(1, 0.45 + 0.27 * epicGlow);
  const epicOuterAlpha = Math.min(0.7, 0.22 * epicGlow);
  const epicOuterBlur = Math.round(6 + 6 * epicGlow);

  const countScale = dynamicEnabled ? s.count_delta_scale : 0;
  const cntIncScale = (1 + 0.16 * countScale).toFixed(3);
  const cntDecScale = Math.max(0.72, 1 - 0.1 * countScale).toFixed(3);
  const cntDecBounce = (1 + 0.05 * countScale).toFixed(3);

  const qFinishAlpha = dynamicEnabled && s.queue_finish_enabled ? Math.min(1, 0.78 * s.queue_finish_intensity) : 0;

  const cssVars = {
    '--fx-hero-border-alpha': heroBorderAlpha.toFixed(3),
    '--fx-hero-inset-alpha': heroInsetAlpha.toFixed(3),
    '--fx-hero-outer-alpha': heroOuterAlpha.toFixed(3),
    '--fx-hero-outer-blur': `${heroOuterBlur}px`,
    '--fx-hero-sheen-alpha': heroSheenAlpha.toFixed(3),
    '--fx-hero-sheen-anim': heroSheenAnim,
    '--fx-hero-ko-ms': `${Math.max(250, s.hero_ko_ms || 750)}ms`,
    '--fx-cnt-inc-scale': cntIncScale,
    '--fx-cnt-dec-scale': cntDecScale,
    '--fx-cnt-dec-bounce': cntDecBounce,
    '--fx-cnt-ms': `${s.count_delta_ms}ms`,
    '--fx-epic-border-alpha': epicBorderAlpha.toFixed(3),
    '--fx-epic-outer-alpha': epicOuterAlpha.toFixed(3),
    '--fx-epic-outer-blur': `${epicOuterBlur}px`,
    '--fx-q-finish-alpha': qFinishAlpha.toFixed(3),
    '--fx-q-finish-ms': `${s.queue_finish_ms}ms`
  } as React.CSSProperties;

  return {
    settings: s,
    cssVars,
    dynamicEnabled,
    flipEnabled: dynamicEnabled && s.flip_enabled,
    flipDurationMs: s.flip_duration_ms,
    countDeltaEnabled: dynamicEnabled && countScale > 0,
    countDeltaMs: s.count_delta_ms,
    heroKoMs: dynamicEnabled ? s.hero_ko_ms : 0,
    queueFinishEnabled: dynamicEnabled && s.queue_finish_enabled && s.queue_finish_intensity > 0,
    queueFinishMs: s.queue_finish_ms
  };
}
