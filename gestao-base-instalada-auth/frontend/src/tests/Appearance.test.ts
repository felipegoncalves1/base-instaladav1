import { afterEach, describe, expect, it } from 'vitest';
import indexHtml from '../../index.html?raw';
import {
  APPEARANCE_HINT_KEY,
  applyAppearance,
  DEFAULT_PREFERENCES,
  MENU_COLOR_HEX,
  normalizePreferences,
  readAppearanceHint,
  resolveTheme,
  writeAppearanceHint,
} from '../theme/appearance';

afterEach(() => {
  localStorage.clear();
  const root = document.documentElement;
  delete root.dataset.theme;
  delete root.dataset.menuColor;
  root.style.colorScheme = '';
});

describe('normalizePreferences', () => {
  it('sem preferências (API antiga ou sem sessão): o layout de sempre', () => {
    expect(normalizePreferences(undefined)).toEqual({ menuLayout: 'side', theme: 'light', menuColor: 'verde' });
    expect(DEFAULT_PREFERENCES.menuLayout).toBe('side');
  });

  it('mantém os valores válidos e troca só o desconhecido pelo padrão', () => {
    expect(normalizePreferences({ menuLayout: 'top', theme: 'sepia', menuColor: 'azul' })).toEqual({
      menuLayout: 'top', theme: 'light', menuColor: 'azul',
    });
  });
});

describe('resolveTheme', () => {
  it('"seguir o sistema" usa o tema do sistema operacional', () => {
    expect(resolveTheme('system', true)).toBe('dark');
    expect(resolveTheme('system', false)).toBe('light');
    expect(resolveTheme('dark', false)).toBe('dark');
    expect(resolveTheme('light', true)).toBe('light');
  });
});

describe('dica do navegador', () => {
  it('guarda o tema e a cor; o padrão apaga a chave', () => {
    writeAppearanceHint({ theme: 'dark', menuColor: 'grafite' });
    expect(readAppearanceHint()).toEqual({ theme: 'dark', menuColor: 'grafite' });
    writeAppearanceHint({ theme: 'light', menuColor: 'verde' });
    expect(localStorage.getItem(APPEARANCE_HINT_KEY)).toBeNull();
  });

  it('valor corrompido: nenhuma dica (tema claro)', () => {
    localStorage.setItem(APPEARANCE_HINT_KEY, '{quebrado');
    expect(readAppearanceHint()).toBeNull();
  });

  it('o script do index.html lê a mesma chave antes da primeira pintura', () => {
    expect(indexHtml).toContain(`localStorage.getItem('${APPEARANCE_HINT_KEY}')`);
    expect(indexHtml).toContain("setAttribute('data-theme'");
  });
});

describe('applyAppearance', () => {
  it('marca tema, color-scheme e cor do menu no <html> e na barra do navegador', () => {
    const meta = document.createElement('meta');
    meta.name = 'theme-color';
    document.head.appendChild(meta);

    applyAppearance('dark', 'petroleo');
    const root = document.documentElement;
    expect(root.dataset.theme).toBe('dark');
    expect(root.style.colorScheme).toBe('dark');
    expect(root.dataset.menuColor).toBe('petroleo');
    expect(meta.getAttribute('content')).toBe(MENU_COLOR_HEX.petroleo);

    // Verde é o padrão do CSS: o atributo sai
    applyAppearance('light', 'verde');
    expect(root.dataset.menuColor).toBeUndefined();
    expect(root.dataset.theme).toBe('light');
    meta.remove();
  });
});
