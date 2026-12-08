import { afterEach, describe, expect, it } from 'vitest';
import { act, render, screen } from '@testing-library/react';
import { AppToaster, notify } from '../components/ui/Toast';

afterEach(() => { act(() => { notify.dismiss(); }); });

describe('notificações', () => {
  it('a mesma mensagem repetida não empilha', async () => {
    render(<AppToaster />);
    act(() => {
      notify.error('Não foi possível salvar.');
      notify.error('Não foi possível salvar.');
      notify.error('Não foi possível salvar.');
    });
    expect(await screen.findAllByText('Não foi possível salvar.')).toHaveLength(1);
  });

  it('mensagens diferentes aparecem cada uma', async () => {
    render(<AppToaster />);
    act(() => {
      notify.error('Falha A.');
      notify.success('Salvo.');
    });
    expect(await screen.findByText('Falha A.')).toBeInTheDocument();
    expect(screen.getByText('Salvo.')).toBeInTheDocument();
  });
});
