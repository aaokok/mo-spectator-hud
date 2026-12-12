import { createElement } from 'react';
import { renderToStaticMarkup } from 'react-dom/server';
import { describe, expect, it } from 'vitest';
import { UnitsPage } from '../src/features/UnitsPage';

const catalog = {
  base: { ARCH: 'byid/ARCH.png', ARCHW: 'byid/ARCHW.png', ARCH2: 'byid/ARCH2.png', CHRP: 'byid/CHRP.png' },
  cats: { ARCH: 'veh:gen', CHRP: 'veh:gen' }, alt: {}, sync: {}, heroes: []
};

function render(hidden_tags: string[] = []) {
  return renderToStaticMarkup(createElement(UnitsPage, {
    catalog, onPatchControl: () => {},
    control: {
      pinned_units: ['ARCH'], hidden_units: ['CHRP'], hidden_tags, hidden_count_mode: 'keep',
      unit_priority: ['cnt'], unit_icon_overrides: { ARCH: 'ARCHW' }
    }
  }));
}

describe('unit console', () => {
  it('renders one row per identity, its linked forms, priority and chosen resource', () => {
    const html = render();
    expect(html.match(/>换图<\/button>/g)).toHaveLength(2);
    expect(html).toContain('优先显示队列 (1)');
    expect(html).toContain('取消优先');
    expect(html).toContain('>ARCH2<');
    expect(html).toContain('>ARCHW<');
    expect(html).toContain('/icons/byid/ARCHW.png');
    expect(html).toContain('已隐藏 (1)');
  });

  it('counts category and individual hides once and distinguishes their actions', () => {
    const html = render(['veh']);
    expect(html).toContain('已隐藏 (2)');
    expect(html).toContain('取消单独隐藏');
    expect(html).toContain('分类隐藏中');
  });
});
