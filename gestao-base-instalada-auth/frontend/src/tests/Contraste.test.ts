/**
 * Contraste WCAG 2.1 dos tokens de cor (index.css), nos temas claro e escuro e
 * nas 4 cores de menu. Texto: 4,5:1. Bordas de campo e anel de foco: 3:1.
 * Se este teste reprovar, ajuste o token — não o teste.
 */
import { describe, expect, it } from 'vitest';
import css from '../index.css?raw';

type RGB = [number, number, number];

function block(selector: string): string {
  const start = css.indexOf(`${selector} {`);
  if (start < 0) throw new Error(`bloco ${selector} não encontrado`);
  return css.slice(start, css.indexOf('}', start));
}

function parseColor(value: string): RGB {
  const v = value.trim();
  if (v.startsWith('#')) {
    const hex = v.slice(1);
    return [0, 2, 4].map(i => parseInt(hex.slice(i, i + 2), 16)) as RGB;
  }
  const parts = v.split(/\s+/).map(Number);
  if (parts.length !== 3 || parts.some(Number.isNaN)) throw new Error(`cor inválida: ${value}`);
  return parts as RGB;
}

function tokens(selector: string): Record<string, RGB> {
  const out: Record<string, RGB> = {};
  for (const m of block(selector).matchAll(/--([a-z0-9-]+):\s*([^;]+);/g)) {
    try { out[m[1]] = parseColor(m[2].replace(/\/\*.*\*\//, '')); } catch { /* não é cor */ }
  }
  return out;
}

function luminance([r, g, b]: RGB): number {
  const lin = (c: number) => {
    const s = c / 255;
    return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4;
  };
  return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b);
}

function ratio(a: RGB, b: RGB): number {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (hi + 0.05) / (lo + 0.05);
}

/** Cor com transparência sobre um fundo (ex.: text-white/70 sobre o menu). */
function blend(fg: RGB, bg: RGB, alpha: number): RGB {
  return fg.map((c, i) => Math.round(c * alpha + bg[i] * (1 - alpha))) as RGB;
}

const light = tokens(':root');
const dark = { ...light, ...tokens(':root[data-theme="dark"]') };
const chromeRing = parseColor(block('[data-surface="dark"]').match(/--ring:\s*([^;]+);/)![1]);
const ring = parseColor(block(':root').match(/--ring:\s*([^;]+);/)![1]);
const menus: Record<string, RGB> = {
  verde: light.sidebar,
  grafite: tokens(':root[data-menu-color="grafite"]').sidebar,
  azul: tokens(':root[data-menu-color="azul"]').sidebar,
  petroleo: tokens(':root[data-menu-color="petroleo"]').sidebar,
};
const WHITE: RGB = [255, 255, 255];

const TEXT_ON_SURFACE = ['slate-900', 'slate-800', 'slate-700', 'slate-600', 'slate-500', 'primary-text', 'success-text', 'warning-text', 'danger-text', 'info-text', 'neutral-text'];
const SEMANTIC = ['success', 'warning', 'danger', 'info', 'neutral'];

describe.each([
  ['claro', light],
  ['escuro', dark],
] as const)('tema %s', (_, t) => {
  it.each(TEXT_ON_SURFACE)('texto %s sobre a superfície e sobre o fundo da página ≥ 4,5:1', name => {
    expect(ratio(t[name], t.surface)).toBeGreaterThanOrEqual(4.5);
    expect(ratio(t[name], t['slate-50'])).toBeGreaterThanOrEqual(4.5);
  });

  it.each(SEMANTIC)('selo %s: texto sobre o próprio fundo ≥ 4,5:1', name => {
    expect(ratio(t[`${name}-fg`], t[`${name}-bg`])).toBeGreaterThanOrEqual(4.5);
  });

  it('borda de campo e anel de foco ≥ 3:1', () => {
    expect(ratio(t.input, t.surface)).toBeGreaterThanOrEqual(3);
    expect(ratio(ring, t.surface)).toBeGreaterThanOrEqual(3);
    expect(ratio(ring, t['slate-50'])).toBeGreaterThanOrEqual(3);
  });
});

describe.each(Object.entries(menus))('menu %s', (_, sidebar) => {
  it('texto branco e itens em branco 70% ≥ 4,5:1', () => {
    expect(ratio(WHITE, sidebar)).toBeGreaterThanOrEqual(4.5);
    expect(ratio(blend(WHITE, sidebar, 0.7), sidebar)).toBeGreaterThanOrEqual(4.5);
  });

  it('anel de foco da barra escura ≥ 3:1', () => {
    expect(ratio(chromeRing, sidebar)).toBeGreaterThanOrEqual(3);
  });
});
