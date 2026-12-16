import { canonicalUnitId, CLONE_UNITS, parseUnitCat, type UnitCatalog, type UnitCountItem } from '@mo-hud/shared';

export interface UnitEffectBadge {
  text?: string;
  iconUrl?: string;
  className: string;
}

export interface UnitEffectMatch {
  wrapperClasses: string[];
  badges: UnitEffectBadge[];
}

export interface UnitEffectRule {
  id: string;
  /** 按语义标签匹配（hero / one / sync / clone / morph） */
  tag?: string;
  /** 按具体单位 ID 白名单匹配 */
  unitIds?: readonly string[];
  /** 单位数量增加瞬间触发 */
  onSpawnPulse?: boolean;
  /** 群体血量比例低于阈值触发（保留扩展能力，默认规则不启用） */
  lowHpBelow?: number;
  wrapperClass: string;
  badge?: UnitEffectBadge;
}

/**
 * 插件化单位图标特效规则表：
 * 新增任何单位专属特效只需在此追加一条规则与 effects.css 动画，绝不侵入核心 UnitRail 组件。
 */
export const UNIT_EFFECT_RULES: readonly UnitEffectRule[] = [
  {
    id: 'hero-aura',
    tag: 'hero',
    wrapperClass: 'fx-hero-aura'
  },
  {
    id: 'nano-sync',
    tag: 'sync',
    wrapperClass: 'fx-sync-ring',
    badge: { iconUrl: '/icons/fsncicon.png', className: 'fx-badge-sync' }
  },
  {
    id: 'clone-unit',
    tag: 'clone',
    wrapperClass: 'fx-clone-unit',
    badge: { text: '复制', className: 'fx-badge-clone' }
  },
  {
    id: 'epic-unit',
    unitIds: ['APOC', 'CYCOM', 'BANE_N', 'KINGS', 'ZEP', 'VCARR'],
    wrapperClass: 'fx-epic-sheen'
  }
];

export function resolveUnitEffects(
  unit: UnitCountItem,
  catalog: UnitCatalog | null,
  options: { enabled: boolean; isSpawnPulsing?: boolean; extraRules?: readonly UnitEffectRule[] }
): UnitEffectMatch {
  const id = canonicalUnitId(unit.id);
  const cat = parseUnitCat(catalog?.cats[id]);
  const isHero = cat.tags.includes('hero') || Boolean(catalog?.heroes.includes(id));
  const isSync = Boolean(catalog?.sync && catalog.sync[id]) || cat.tags.includes('sync');
  const isClone = Boolean(CLONE_UNITS[id]) || cat.tags.includes('clone');

  // 即使关闭华丽特效，纳米同步与复制体的语义标识仍保留（避免观战误判兵种）
  if (!options.enabled) {
    const wrapperClasses: string[] = [];
    const badges: UnitEffectBadge[] = [];
    if (isHero) wrapperClasses.push('fx-hero-border');
    if (isSync) badges.push({ iconUrl: '/icons/fsncicon.png', className: 'fx-badge-sync' });
    if (isClone) {
      wrapperClasses.push('fx-clone-unit');
      badges.push({ text: '复制', className: 'fx-badge-clone' });
    }
    return { wrapperClasses, badges };
  }

  const tags = new Set(cat.tags);
  if (isHero) tags.add('hero');
  if (isSync) tags.add('sync');
  if (isClone) tags.add('clone');

  const hpRatio = unit.maxhp > 0 ? unit.hp / unit.maxhp : 1;
  const rules = options.extraRules ? [...UNIT_EFFECT_RULES, ...options.extraRules] : UNIT_EFFECT_RULES;

  const wrapperClasses: string[] = [];
  const badges: UnitEffectBadge[] = [];

  for (const rule of rules) {
    if (rule.tag && !tags.has(rule.tag)) continue;
    if (rule.unitIds && !rule.unitIds.some(ruleId => canonicalUnitId(ruleId) === id)) continue;
    if (rule.onSpawnPulse && !options.isSpawnPulsing) continue;
    if (rule.lowHpBelow !== undefined && hpRatio >= rule.lowHpBelow) continue;

    wrapperClasses.push(rule.wrapperClass);
    if (rule.badge) badges.push(rule.badge);
  }

  return { wrapperClasses, badges };
}
