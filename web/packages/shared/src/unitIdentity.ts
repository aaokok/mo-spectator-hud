import table from '../../../../assets/data/unit_aliases.json';
import type { UnitCatalog } from './types';

interface UnitForm { id: string; label: string }

// 与 MoHud.Contracts 嵌入同一份文件，不依赖网络加载顺序，也不猜测 ID 后缀。
const canonicalIds = new Map<string, string>();
const forms = new Map<string, UnitForm[]>();
const noForms: readonly UnitForm[] = [];
const labels: Record<string, string> = { deploy: '部署形态', water: '水上形态', land: '陆地形态' };
for (const { id, canonical, form } of table.aliases) {
  canonicalIds.set(id, canonical);
  canonicalIds.set(canonical, canonical);
  const list = forms.get(canonical) ?? [];
  list.push({ id, label: labels[form] });
  forms.set(canonical, list);
}

export function canonicalUnitId(id: string): string {
  return canonicalIds.get(id.toUpperCase()) ?? id;
}

export function unitFormsFor(canonical: string): readonly UnitForm[] {
  return forms.get(canonical) ?? noForms;
}

export function unitChoices(catalog: UnitCatalog | null) {
  const iconIds = Object.keys(catalog?.base ?? {}).sort();
  const unitIds = [...new Set(iconIds.map(canonicalUnitId))].sort();
  return { unitIds, iconIds };
}

export function matchesUnitSearch(canonical: string, query: string): boolean {
  const q = query.trim().toUpperCase();
  return !q || canonical.includes(q) || unitFormsFor(canonical).some(form => form.id.includes(q));
}
