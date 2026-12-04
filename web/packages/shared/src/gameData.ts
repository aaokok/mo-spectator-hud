import type { SuperCatalog, UnitCatalog } from './types';

export interface FactionInfo {
  id: string;
  nameCn: string;
  side: 'al' | 'sv' | 'ep' | 'fo';
  flagFile: string;
  accent: string;
}

/**
 * 唯一真相源：Mental Omega 3.3.6 全部 12 个子阵营定义（浮层与控制台共享）。
 */
export const MO_FACTIONS: Record<string, FactionInfo> = {
  UnitedStates: { id: 'UnitedStates', nameCn: '美国', side: 'al', flagFile: 'unst.png', accent: '#3b82f6' },
  Europeans: { id: 'Europeans', nameCn: '欧盟', side: 'al', flagFile: 'euro.png', accent: '#38bdf8' },
  Pacific: { id: 'Pacific', nameCn: '太平洋阵线', side: 'al', flagFile: 'paci.png', accent: '#06b6d4' },
  USSR: { id: 'USSR', nameCn: '苏俄', side: 'sv', flagFile: 'ussr.png', accent: '#ef4444' },
  Latin: { id: 'Latin', nameCn: '拉丁同盟', side: 'sv', flagFile: 'cuba.png', accent: '#f97316' },
  Chinese: { id: 'Chinese', nameCn: '中国', side: 'sv', flagFile: 'chin.png', accent: '#dc2626' },
  PsiCorps: { id: 'PsiCorps', nameCn: '心灵军团', side: 'ep', flagFile: 'psic.png', accent: '#a855f7' },
  ScorpionCell: { id: 'ScorpionCell', nameCn: '天蝎组织', side: 'ep', flagFile: 'scrp.png', accent: '#c084fc' },
  Headquaters: { id: 'Headquaters', nameCn: '厄普西隆总部', side: 'ep', flagFile: 'hdqt.png', accent: '#9333ea' },
  Guild1: { id: 'Guild1', nameCn: '海蝎翼', side: 'fo', flagFile: 'haih.png', accent: '#eab308' },
  Guild2: { id: 'Guild2', nameCn: '科洛尼亚侧翼', side: 'fo', flagFile: 'coro.png', accent: '#f59e0b' },
  Guild3: { id: 'Guild3', nameCn: '最后堡垒', side: 'fo', flagFile: 'bast.png', accent: '#fbbf24' }
};

export const GAME_MODE_CN: Record<number, string> = {
  3: 'LAN 联机',
  4: 'Internet 联机',
  5: '遭遇战'
};

export const PHASE_CN: Record<string, string> = {
  no_client: '客户端未启动',
  lobby: '大厅准备中',
  loading: '对局加载中',
  match: '对局进行中',
  post_match: '本局已结束'
};

/**
 * MO 3.3.6 Ares 32 位 StolenTech 四阵营两跳索引对（左=科技中心，右=建造场）。
 */
export const STOLEN_TECH_SIDES = [
  { key: 'al', label: '盟军', short: '盟', full: '盟军', bits: [1, 11] as const, color: '#5aa9e6' },
  { key: 'sv', label: '苏军', short: '苏', full: '苏军', bits: [2, 12] as const, color: '#e0574f' },
  { key: 'ep', label: '尤', short: '尤', full: '厄普西隆', bits: [3, 13] as const, color: '#a878e8' },
  { key: 'fo', label: '焚风', short: '焚', full: '焚风', bits: [4, 14] as const, color: '#48c9a0' }
] as const;

/**
 * 复制/分身单位映射（非形态转换，独立计数且带“复制”角标，不算英雄）。
 */
export const CLONE_UNITS: Record<string, string> = {
  LIBRC: 'LIBRA'
};

export function getStolenTechLevel(mask: number, bits: readonly [number, number]): 0 | 1 | 2 {
  const a = (mask >>> bits[0]) & 1;
  const b = (mask >>> bits[1]) & 1;
  return (a + b) as 0 | 1 | 2;
}

export function getStolenTechPairState(mask: number, bits: readonly [number, number]): {
  center: boolean;
  yard: boolean;
  done: boolean;
  any: boolean;
} {
  const center = ((mask >>> bits[0]) & 1) !== 0;
  const yard = ((mask >>> bits[1]) & 1) !== 0;
  return { center, yard, done: center && yard, any: center || yard };
}

export function getFactionInfo(country?: string, faction?: string): FactionInfo | null {
  if (country && MO_FACTIONS[country]) return MO_FACTIONS[country];
  if (faction && MO_FACTIONS[faction]) return MO_FACTIONS[faction];
  return null;
}

export function getFactionCn(country?: string, faction?: string): string {
  return getFactionInfo(country, faction)?.nameCn || faction || country || '未知阵营';
}

export function getFlagUrl(country?: string, faction?: string): string {
  const info = getFactionInfo(country, faction);
  return info ? `/flags/${info.flagFile}` : '';
}

export function parseUnitCat(cat?: string): { cls: string; side: string; tags: string[] } {
  if (!cat) return { cls: '', side: 'gen', tags: [] };
  const parts = cat.split(':');
  return {
    cls: parts[0] || '',
    side: parts[1] || 'gen',
    tags: parts.slice(2)
  };
}

export function resolveUnitIconUrl(
  unitId: string,
  catalog: UnitCatalog | null,
  options?: { useAlt?: boolean; overrides?: Record<string, string> }
): string {
  const ovr = options?.overrides?.[unitId];
  if (ovr) {
    const clean = ovr.replace(/^custom\//i, '');
    return /\.png$/i.test(clean)
      ? `/custom_icons/${clean}`
      : `/icons/byid/${clean.toUpperCase()}.png`;
  }
  if (!catalog) return `/icons/byid/${unitId}.png`;
  if (options?.useAlt && catalog.alt[unitId]) {
    return `/icons/${catalog.alt[unitId]}`;
  }
  if (catalog.base[unitId]) {
    return `/icons/${catalog.base[unitId]}`;
  }
  return '';
}

export function resolveSuperIconUrl(superId: string): string {
  return `/icons/sw/${superId}.png`;
}

export function getSuperCondition(superId: string, catalog: SuperCatalog | null): { cost: number; needsPower: boolean } {
  const entry = catalog?.cond[superId];
  if (!entry) return { cost: 0, needsPower: false };
  return { cost: entry[0], needsPower: entry[1] !== 0 };
}

export function rgbToHex(rgb?: readonly number[]): string {
  if (!rgb || rgb.length < 3) return '#94a3b8';
  const toHex = (n: number) => Math.max(0, Math.min(255, Math.round(n))).toString(16).padStart(2, '0');
  return `#${toHex(rgb[0])}${toHex(rgb[1])}${toHex(rgb[2])}`;
}

export function formatDuration(seconds: number): string {
  const s = Math.max(0, Math.floor(seconds));
  const mm = Math.floor(s / 60).toString().padStart(2, '0');
  const ss = (s % 60).toString().padStart(2, '0');
  return `${mm}:${ss}`;
}
