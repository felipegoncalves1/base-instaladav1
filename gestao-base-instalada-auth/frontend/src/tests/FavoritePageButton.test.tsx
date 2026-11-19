/**
 * FavoritePageButton.test.tsx
 * Tests for the FavoritePageButton component (star in page headers)
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { FavoritePageButton } from '../components/FavoritePageButton';

vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));
vi.mock('../hooks/useFavorites', () => ({ useFavorites: vi.fn() }));

import { useAuth } from '../context/AuthContext';
import { useFavorites } from '../hooks/useFavorites';

const MOCK_PERMS_READ = [
  { module_name: 'base_instalada', can_read: true, can_create: true, can_update: true, can_delete: false, description: null },
];

const MOCK_PERMS_NO_READ: any[] = [];

const MOCK_FAVORITES_HOOK = (favorited = false, toggling: string | null = null) => ({
  favorites: favorited ? [{ id: 1, type: 'MENU', key: 'base_instalada', label: 'Base', route: '/base-instalada', icon: null, module_name: 'base_instalada' }] : [],
  loading: false,
  toggling,
  isFavorited: (key: string) => favorited && key === 'base_instalada',
  toggle: vi.fn().mockResolvedValue(!favorited),
  reload: vi.fn(),
});

function renderBtn(props = {}) {
  return render(
    <FavoritePageButton
      moduleName="base_instalada"
      favoriteKey="base_instalada"
      label="Base Instalada"
      route="/base-instalada"
      icon="database"
      {...props}
    />
  );
}

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(useAuth).mockReturnValue({ permissions: MOCK_PERMS_READ } as any);
  vi.mocked(useFavorites).mockReturnValue(MOCK_FAVORITES_HOOK() as any);
});

// ─── Renderização ─────────────────────────────────────────────────────────────

describe('FavoritePageButton — renderização', () => {
  it('renderiza quando usuário tem permissão de leitura', () => {
    renderBtn();
    expect(screen.getByRole('button')).toBeInTheDocument();
  });

  it('não renderiza quando usuário não tem permissão de leitura', () => {
    vi.mocked(useAuth).mockReturnValue({ permissions: MOCK_PERMS_NO_READ } as any);
    const { container } = renderBtn();
    expect(container.querySelector('button')).toBeNull();
  });

  it('mostra texto "Favoritar" quando não está favoritado', () => {
    renderBtn();
    expect(screen.getByText('Favoritar')).toBeInTheDocument();
  });

  it('mostra texto "Favoritado" quando já está favoritado', () => {
    vi.mocked(useFavorites).mockReturnValue(MOCK_FAVORITES_HOOK(true) as any);
    renderBtn();
    expect(screen.getByText('Favoritado')).toBeInTheDocument();
  });

  it('tem title "Adicionar aos favoritos" quando não está favoritado', () => {
    renderBtn();
    expect(screen.getByTitle('Adicionar aos favoritos')).toBeInTheDocument();
  });

  it('tem title "Remover dos favoritos" quando está favoritado', () => {
    vi.mocked(useFavorites).mockReturnValue(MOCK_FAVORITES_HOOK(true) as any);
    renderBtn();
    expect(screen.getByTitle('Remover dos favoritos')).toBeInTheDocument();
  });
});

// ─── Interação ────────────────────────────────────────────────────────────────

describe('FavoritePageButton — interação', () => {
  it('chama toggle ao clicar', async () => {
    const mockToggle = vi.fn().mockResolvedValue(true);
    vi.mocked(useFavorites).mockReturnValue({ ...MOCK_FAVORITES_HOOK(), toggle: mockToggle } as any);
    renderBtn();
    fireEvent.click(screen.getByRole('button'));
    await waitFor(() => {
      expect(mockToggle).toHaveBeenCalledWith({
        type: 'MENU',
        key: 'base_instalada',
        label: 'Base Instalada',
        route: '/base-instalada',
        moduleName: 'base_instalada',
        icon: 'database',
      });
    });
  });

  it('mostra spinner quando toggling', () => {
    vi.mocked(useFavorites).mockReturnValue(MOCK_FAVORITES_HOOK(false, 'base_instalada') as any);
    renderBtn();
    expect(screen.getByRole('button').querySelector('.animate-spin')).toBeInTheDocument();
  });

  it('botão fica desabilitado quando toggling', () => {
    vi.mocked(useFavorites).mockReturnValue(MOCK_FAVORITES_HOOK(false, 'base_instalada') as any);
    renderBtn();
    expect(screen.getByRole('button')).toBeDisabled();
  });

  it('mostra toast de sucesso após adicionar', async () => {
    const mockToggle = vi.fn().mockResolvedValue(true);
    vi.mocked(useFavorites).mockReturnValue({ ...MOCK_FAVORITES_HOOK(), toggle: mockToggle } as any);
    renderBtn();
    fireEvent.click(screen.getByRole('button'));
    await waitFor(() => {
      expect(screen.getByText('Adicionado aos favoritos.')).toBeInTheDocument();
    });
  });

  it('mostra toast de remoção após desfavoritar', async () => {
    const mockToggle = vi.fn().mockResolvedValue(false);
    vi.mocked(useFavorites).mockReturnValue({ ...MOCK_FAVORITES_HOOK(true), toggle: mockToggle } as any);
    renderBtn();
    fireEvent.click(screen.getByRole('button'));
    await waitFor(() => {
      expect(screen.getByText('Removido dos favoritos.')).toBeInTheDocument();
    });
  });
});

// ─── Acessibilidade ───────────────────────────────────────────────────────────

describe('FavoritePageButton — acessibilidade', () => {
  it('tem aria-label descritivo quando não favoritado', () => {
    renderBtn();
    expect(screen.getByRole('button').getAttribute('aria-label')).toContain('Adicionar Base Instalada');
  });

  it('tem aria-label descritivo quando favoritado', () => {
    vi.mocked(useFavorites).mockReturnValue(MOCK_FAVORITES_HOOK(true) as any);
    renderBtn();
    expect(screen.getByRole('button').getAttribute('aria-label')).toContain('Remover Base Instalada');
  });
});
