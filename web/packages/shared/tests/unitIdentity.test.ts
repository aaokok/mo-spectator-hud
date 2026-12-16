import { describe, expect, it } from 'vitest';
import table from '../../../../assets/data/unit_aliases.json';
import catalog from '../../../../assets/data/unit_catalog.json';
import { canonicalUnitId, matchesUnitSearch, unitChoices, unitFormsFor } from '../src/unitIdentity';
import { isUnitTagHidden, resolveUnitIconUrl } from '../src/gameData';

const { unitIds, iconIds } = unitChoices(catalog);

describe('MO 3.3.6 unit identity', () => {
  it('exposes one configuration row per identity but keeps all icon choices', () => {
    expect(table.version).toBe(1);
    expect(table.aliases).toHaveLength(24);
    expect(iconIds).toHaveLength(450);
    expect(unitIds).toHaveLength(429);
    expect(iconIds).toContain('ARCHW');
    expect(iconIds).toContain('ARCH2');
    expect(unitIds.filter(id => id.startsWith('ARCH'))).toEqual(['ARCH']);
    expect(unitFormsFor('ARCH')).toEqual([{ id: 'ARCH2', label: '部署形态' }, { id: 'ARCHW', label: '水上形态' }]);
    expect(unitChoices(null)).toEqual({ unitIds: [], iconIds: [] });
  });

  it.each(table.aliases)('resolves and finds $id through $canonical, including forms without artwork', ({ id, canonical }) => {
    expect(canonicalUnitId(id.toLowerCase())).toBe(canonical);
    expect(canonicalUnitId(canonical)).toBe(canonical);
    expect(iconIds).toContain(canonical);
    expect(unitIds).not.toContain(id);
    expect(unitIds.filter(key => matchesUnitSearch(key, ` ${id.toLowerCase()} `))).toContain(canonical);
    expect(unitFormsFor(canonical).find(entry => entry.id === id)?.label).toBeTruthy();
    expect(resolveUnitIconUrl(id, catalog, { overrides: { [canonical]: 'ARCHW' } })).toBe('/icons/byid/ARCHW.png');
  });

  it('does not guess by suffix, merge clones or rewrite chosen assets', () => {
    for (const id of ['LIBRC', 'LIBRA', 'CustomW', 'New2', 'TestL']) expect(canonicalUnitId(id)).toBe(id);
    expect(resolveUnitIconUrl('ARCH2', catalog)).toBe('/icons/byid/ARCH2.png');
    expect(resolveUnitIconUrl('BOREKW', catalog)).toBe('/icons/byid/BOREK.png');
    expect(resolveUnitIconUrl('ROBOW', catalog, { overrides: { ROBO: 'custom/Mixed.png' } })).toBe('/custom_icons/Mixed.png');
    const alt = { ...catalog, alt: { ROBOW: 'alt/Water.png' } };
    expect(resolveUnitIconUrl('ROBOW', alt, { useAlt: true })).toBe('/icons/alt/Water.png');
  });

  it('uses the primary category for forms with different raw classes or sides', () => {
    expect(isUnitTagHidden('ROBOW', catalog, ['veh'])).toBe(true);
    expect(isUnitTagHidden('ROBOW', catalog, ['shi'])).toBe(false);
    expect(isUnitTagHidden('REAPL', catalog, ['shi'])).toBe(true);
    expect(isUnitTagHidden('SIREN2', catalog, ['al'])).toBe(true);
  });
});
