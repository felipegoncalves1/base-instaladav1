/** Aviso de nova versão: compara o build em execução com /version.json. */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { NewVersionNotice, currentBuild, fetchPublishedBuild } from '../version/NewVersionNotice';

const respond = (build: string | null, ok = true) =>
  vi.fn().mockResolvedValue({ ok, json: async () => (build ? { build } : {}) }) as unknown as typeof fetch;

afterEach(() => { sessionStorage.clear(); });

describe('fetchPublishedBuild', () => {
  it('lê o build sem cache', async () => {
    const fetcher = respond('2.0.0+abc');
    expect(await fetchPublishedBuild(fetcher)).toBe('2.0.0+abc');
    expect(vi.mocked(fetcher).mock.calls[0][1]).toEqual({ cache: 'no-store' });
  });

  it('falha de rede ou arquivo ausente: não sabe (null), sem aviso', async () => {
    expect(await fetchPublishedBuild(vi.fn().mockRejectedValue(new Error('offline')) as unknown as typeof fetch)).toBeNull();
    expect(await fetchPublishedBuild(respond(null, false))).toBeNull();
  });
});

describe('NewVersionNotice', () => {
  it('mesmo build: nada aparece', async () => {
    const fetcher = respond(currentBuild());
    render(<NewVersionNotice enabled fetcher={fetcher} />);
    await waitFor(() => expect(fetcher).toHaveBeenCalled());
    expect(screen.queryByText('Nova versão disponível')).not.toBeInTheDocument();
  });

  it('build novo: oferece Atualizar e Depois', async () => {
    const onReload = vi.fn();
    render(<NewVersionNotice enabled fetcher={respond('9.9.9+novo')} onReload={onReload} />);
    expect(await screen.findByText('Nova versão disponível')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Atualizar' }));
    expect(onReload).toHaveBeenCalled();
  });

  it('"Depois" esconde e não volta a aparecer para o mesmo build ao voltar para a janela', async () => {
    const fetcher = respond('9.9.9+novo');
    render(<NewVersionNotice enabled fetcher={fetcher} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Depois' }));
    expect(screen.queryByText('Nova versão disponível')).not.toBeInTheDocument();
    await act(async () => { window.dispatchEvent(new Event('focus')); });
    await waitFor(() => expect(vi.mocked(fetcher).mock.calls.length).toBeGreaterThan(1));
    expect(screen.queryByText('Nova versão disponível')).not.toBeInTheDocument();
  });

  it('falha ao carregar código novo depois de deploy (vite:preloadError) avisa mesmo adiado', async () => {
    const fetcher = respond('9.9.9+novo');
    render(<NewVersionNotice enabled fetcher={fetcher} />);
    fireEvent.click(await screen.findByRole('button', { name: 'Depois' }));
    await act(async () => { window.dispatchEvent(new Event('vite:preloadError')); });
    expect(await screen.findByText('Nova versão disponível')).toBeInTheDocument();
  });
});
