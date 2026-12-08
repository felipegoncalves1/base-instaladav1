import { useEffect } from 'react';
import { useMediaQuery } from '../hooks/useMediaQuery';

// ─── Aparência da conta: posição do menu, tema e cor do menu ─────────────────
// A fonte da verdade é a conta (GET /auth/me → preferences; PUT
// /auth/me/preferences). Este navegador guarda só uma DICA do tema e da cor
// (localStorage), lida pelo script do index.html antes da primeira pintura,
// para a tela não piscar em branco enquanto a sessão carrega.

export type MenuLayout = 'side' | 'top';
export type ThemePreference = 'light' | 'dark' | 'system';
/** Tema efetivamente aplicado ("seguir o sistema" já resolvido). */
export type ThemeMode = 'light' | 'dark';
export type MenuColor = 'verde' | 'grafite' | 'azul' | 'petroleo';

export interface InterfacePreferences {
  menuLayout: MenuLayout;
  theme: ThemePreference;
  menuColor: MenuColor;
}

export const MENU_LAYOUTS: readonly MenuLayout[] = ['side', 'top'];
export const THEMES: readonly ThemePreference[] = ['light', 'dark', 'system'];
export const MENU_COLORS: readonly MenuColor[] = ['verde', 'grafite', 'azul', 'petroleo'];

/** Padrão de quem nunca escolheu: o layout de sempre (ninguém vê a tela mudar sem querer). */
export const DEFAULT_PREFERENCES: Readonly<InterfacePreferences> = Object.freeze({
  menuLayout: 'side',
  theme: 'light',
  menuColor: 'verde',
});

/** Cor de cada opção do menu (a mesma das variáveis --sidebar do index.css). */
export const MENU_COLOR_HEX: Record<MenuColor, string> = {
  verde: '#1a3829',
  grafite: '#1e293b',
  azul: '#172a4a',
  petroleo: '#103a42',
};

/** Chave da dica no navegador. O mesmo nome está no script do index.html (o teste confere). */
export const APPEARANCE_HINT_KEY = 'bi.aparencia';
export const DARK_SCHEME_QUERY = '(prefers-color-scheme: dark)';

const isOneOf = <T extends string>(list: readonly T[], value: unknown): value is T =>
  typeof value === 'string' && (list as readonly string[]).includes(value);

/** Preferências da sessão; valor ausente ou desconhecido (API antiga, cor removida) = padrão. */
export function normalizePreferences(raw: unknown): InterfacePreferences {
  const source = (raw && typeof raw === 'object' ? raw : {}) as Record<string, unknown>;
  return {
    menuLayout: isOneOf(MENU_LAYOUTS, source.menuLayout) ? source.menuLayout : DEFAULT_PREFERENCES.menuLayout,
    theme: isOneOf(THEMES, source.theme) ? source.theme : DEFAULT_PREFERENCES.theme,
    menuColor: isOneOf(MENU_COLORS, source.menuColor) ? source.menuColor : DEFAULT_PREFERENCES.menuColor,
  };
}

export const resolveTheme = (preference: ThemePreference, systemDark: boolean): ThemeMode =>
  preference === 'system' ? (systemDark ? 'dark' : 'light') : preference;

export type AppearanceHint = Pick<InterfacePreferences, 'theme' | 'menuColor'>;

/** Dica guardada neste navegador; sem armazenamento ou valor inválido, nenhuma. */
export function readAppearanceHint(): AppearanceHint | null {
  try {
    const raw = window.localStorage.getItem(APPEARANCE_HINT_KEY);
    if (!raw) return null;
    const { theme, menuColor } = normalizePreferences(JSON.parse(raw));
    return { theme, menuColor };
  } catch {
    return null;
  }
}

/** Guarda a dica (o padrão apaga a chave); a falha do armazenamento é ignorada. */
export function writeAppearanceHint(hint: AppearanceHint): void {
  try {
    if (hint.theme === DEFAULT_PREFERENCES.theme && hint.menuColor === DEFAULT_PREFERENCES.menuColor) {
      window.localStorage.removeItem(APPEARANCE_HINT_KEY);
    } else {
      window.localStorage.setItem(APPEARANCE_HINT_KEY, JSON.stringify(hint));
    }
  } catch {
    // Navegador sem armazenamento (modo privado): a conta continua valendo depois do login.
  }
}

/**
 * Marca o documento: data-theme e data-menu-color no <html> (variáveis do
 * index.css), color-scheme (barras de rolagem e controles nativos no mesmo
 * tema) e a cor da barra do navegador no celular (meta theme-color).
 */
export function applyAppearance(mode: ThemeMode, menuColor: MenuColor): void {
  const root = document.documentElement;
  if (root.dataset.theme !== mode) root.dataset.theme = mode;
  root.style.colorScheme = mode;
  if (menuColor === DEFAULT_PREFERENCES.menuColor) delete root.dataset.menuColor;
  else if (root.dataset.menuColor !== menuColor) root.dataset.menuColor = menuColor;
  document.querySelector('meta[name="theme-color"]')?.setAttribute('content', MENU_COLOR_HEX[menuColor]);
}

/**
 * Aplica a aparência ao documento e devolve o tema efetivo. Com a sessão
 * carregada, vale a conta (e a dica do navegador é atualizada); sem sessão
 * (login), vale a dica. No "seguir o sistema", acompanha a troca do sistema
 * operacional com a tela aberta.
 */
export function useAppearance(preferences: InterfacePreferences | null): ThemeMode {
  const source: AppearanceHint = preferences ?? readAppearanceHint() ?? DEFAULT_PREFERENCES;
  const { theme, menuColor } = source;
  const systemDark = useMediaQuery(DARK_SCHEME_QUERY, false);

  const mode = resolveTheme(theme, systemDark);
  useEffect(() => { applyAppearance(mode, menuColor); }, [mode, menuColor]);
  useEffect(() => {
    if (preferences) writeAppearanceHint({ theme, menuColor });
  }, [preferences, theme, menuColor]);

  return mode;
}
