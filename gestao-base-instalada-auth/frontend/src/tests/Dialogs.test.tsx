import React, { useState } from 'react';
import { describe, it, expect, vi, afterEach } from 'vitest';
import { render, screen, fireEvent, waitFor, act } from '@testing-library/react';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { AppDrawer } from '../components/AppDrawer';
import { AppModal } from '../components/AppModal';
import { DialogCancelButton } from '../components/ui/DialogParts';
import { Field, Input } from '../components/ui/Field';
import { useUnsavedChangesGuard, hasUnsavedChanges } from '../hooks/useUnsavedChangesGuard';
import { AppToaster, Toast, notify } from '../components/ui/Toast';
import { SessionTimeoutDialog } from '../layouts/SessionTimeoutDialog';
import { useSessionTimeout } from '../hooks/useSessionTimeout';
import { renderHook } from '@testing-library/react';

// ─── ConfirmDialog (UX-009, UX-018, D-13) ───────────────────────────────────

describe('ConfirmDialog', () => {
  it('variante destrutiva: título e botão específicos, saída "Voltar" e foco nela', async () => {
    render(
      <ConfirmDialog
        open
        variant="destructive"
        title="Cancelar ciclo"
        message="O ciclo 123 será cancelado."
        consequence="final"
        confirmLabel="Cancelar ciclo"
        onConfirm={vi.fn()}
        onCancel={vi.fn()}
      />,
    );
    const dialog = screen.getByRole('alertdialog', { name: 'Cancelar ciclo' });
    expect(dialog).toHaveTextContent('Esta ação é definitiva e não pode ser desfeita.');
    expect(screen.getByRole('button', { name: 'Cancelar ciclo' })).toBeInTheDocument();
    const voltar = screen.getByRole('button', { name: 'Voltar' });
    await waitFor(() => expect(voltar).toHaveFocus());
    // nenhum botão "Cancelar" isolado (UX-018, cenário 2)
    expect(screen.queryByRole('button', { name: 'Cancelar' })).not.toBeInTheDocument();
  });

  it('consequência reversível (inativar) não diz "não pode ser desfeita"', () => {
    render(<ConfirmDialog open variant="destructive" title="Inativar ativo" message="O ativo deixará de aparecer nas listas ativas." consequence="reversible" confirmLabel="Inativar ativo" onConfirm={vi.fn()} onCancel={vi.fn()} />);
    expect(screen.getByRole('alertdialog')).toHaveTextContent('Você poderá reativar o registro depois');
    expect(screen.getByRole('alertdialog')).not.toHaveTextContent('não pode ser desfeita');
  });

  it('clique duplo envia uma única confirmação enquanto a promessa está pendente', async () => {
    let resolve!: () => void;
    const onConfirm = vi.fn(() => new Promise<void>(r => { resolve = r; }));
    render(<ConfirmDialog open variant="destructive" title="Excluir perfil" message="m" confirmLabel="Excluir perfil" onConfirm={onConfirm} onCancel={vi.fn()} />);
    const btn = screen.getByRole('button', { name: 'Excluir perfil' });
    fireEvent.click(btn);
    fireEvent.click(btn);
    expect(onConfirm).toHaveBeenCalledTimes(1);
    expect(await screen.findByRole('button', { name: 'Aguarde...' })).toBeDisabled();
    await act(async () => { resolve(); });
    expect(screen.getByRole('button', { name: 'Excluir perfil' })).not.toBeDisabled();
  });

  it('Esc chama onCancel', () => {
    const onCancel = vi.fn();
    render(<ConfirmDialog open message="msg" onConfirm={vi.fn()} onCancel={onCancel} />);
    fireEvent.keyDown(document, { key: 'Escape' });
    expect(onCancel).toHaveBeenCalledTimes(1);
  });
});

// ─── AppDrawer com isDirty (UX-014) ─────────────────────────────────────────

const DirtyDrawer: React.FC<{ onClose: () => void }> = ({ onClose }) => {
  const [value, setValue] = useState('');
  return (
    <AppDrawer
      open
      onClose={onClose}
      title="Novo Ciclo"
      isDirty={value !== ''}
      footer={<DialogCancelButton />}
    >
      <Field label="ID Pricing"><Input value={value} onChange={e => setValue(e.target.value)} /></Field>
    </AppDrawer>
  );
};

describe('AppDrawer — proteção de alterações (isDirty)', () => {
  it('foco inicial no primeiro campo (UX-009)', async () => {
    render(<DirtyDrawer onClose={vi.fn()} />);
    await waitFor(() => expect(screen.getByLabelText('ID Pricing')).toHaveFocus());
  });

  it('sem alterações, Esc fecha direto', () => {
    const onClose = vi.fn();
    render(<DirtyDrawer onClose={onClose} />);
    fireEvent.keyDown(document, { key: 'Escape' });
    expect(onClose).toHaveBeenCalledTimes(1);
    expect(screen.queryByText('Descartar alterações?')).not.toBeInTheDocument();
  });

  it('com alterações, Esc pede confirmação e "Continuar editando" preserva os dados', async () => {
    const onClose = vi.fn();
    render(<DirtyDrawer onClose={onClose} />);
    fireEvent.change(screen.getByLabelText('ID Pricing'), { target: { value: 'PR-77' } });
    fireEvent.keyDown(document, { key: 'Escape' });

    const confirm = await screen.findByRole('alertdialog', { name: 'Descartar alterações?' });
    expect(confirm).toHaveTextContent('As alterações feitas neste formulário serão perdidas.');
    const continuar = screen.getByRole('button', { name: 'Continuar editando' });
    await waitFor(() => expect(continuar).toHaveFocus());

    fireEvent.click(continuar);
    await waitFor(() => expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument());
    expect(onClose).not.toHaveBeenCalled();
    expect(screen.getByLabelText('ID Pricing')).toHaveValue('PR-77');
  });

  it('com alterações, "Cancelar" do rodapé e "Descartar" fecham', async () => {
    const onClose = vi.fn();
    render(<DirtyDrawer onClose={onClose} />);
    fireEvent.change(screen.getByLabelText('ID Pricing'), { target: { value: 'PR-77' } });
    fireEvent.click(screen.getByRole('button', { name: 'Cancelar' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Descartar' }));
    expect(onClose).toHaveBeenCalledTimes(1);
  });

  it('com alterações, o X também pede confirmação', async () => {
    const onClose = vi.fn();
    render(<DirtyDrawer onClose={onClose} />);
    fireEvent.change(screen.getByLabelText('ID Pricing'), { target: { value: 'x' } });
    fireEvent.click(screen.getByRole('button', { name: 'Fechar painel' }));
    expect(await screen.findByText('Descartar alterações?')).toBeInTheDocument();
    expect(onClose).not.toHaveBeenCalled();
  });

  it('expõe role=dialog nomeado pelo título', () => {
    render(<DirtyDrawer onClose={vi.fn()} />);
    expect(screen.getByRole('dialog', { name: 'Novo Ciclo' })).toHaveAttribute('aria-modal', 'true');
  });
});

describe('AppModal', () => {
  it('é nomeado pelo título e descrito pela descrição', () => {
    render(<AppModal open onClose={vi.fn()} title="Novo contrato" description="Preencha os dados"><p>corpo</p></AppModal>);
    const dialog = screen.getByRole('dialog', { name: 'Novo contrato' });
    expect(dialog).toHaveAccessibleDescription('Preencha os dados');
  });

  it('closeOnEsc=false mantém aberto', () => {
    const onClose = vi.fn();
    render(<AppModal open onClose={onClose} title="T" closeOnEsc={false}><p>b</p></AppModal>);
    fireEvent.keyDown(document, { key: 'Escape' });
    expect(onClose).not.toHaveBeenCalled();
  });
});

// ─── useUnsavedChangesGuard ─────────────────────────────────────────────────

describe('useUnsavedChangesGuard', () => {
  const Harness: React.FC<{ dirty: boolean; action: () => void }> = ({ dirty, action }) => {
    const guard = useUnsavedChangesGuard(dirty);
    return (
      <>
        <button onClick={() => guard.confirmDiscard(action)}>Trocar perfil</button>
        {guard.dialog}
      </>
    );
  };

  it('executa direto sem alterações e pede confirmação com alterações', async () => {
    const action = vi.fn();
    const { rerender } = render(<Harness dirty={false} action={action} />);
    fireEvent.click(screen.getByText('Trocar perfil'));
    expect(action).toHaveBeenCalledTimes(1);

    rerender(<Harness dirty action={action} />);
    expect(hasUnsavedChanges()).toBe(true);
    fireEvent.click(screen.getByText('Trocar perfil'));
    expect(action).toHaveBeenCalledTimes(1);
    fireEvent.click(await screen.findByRole('button', { name: 'Descartar' }));
    expect(action).toHaveBeenCalledTimes(2);
  });

  it('avisa o navegador ao sair da página com alterações', () => {
    const add = vi.spyOn(window, 'addEventListener');
    render(<Harness dirty action={vi.fn()} />);
    expect(add.mock.calls.map(c => c[0])).toContain('beforeunload');
    add.mockRestore();
  });
});

// ─── Toaster (UX-023) ───────────────────────────────────────────────────────

describe('Toaster e notify', () => {
  afterEach(() => { act(() => { notify.dismiss(); }); });

  it('erro aparece com role="alert" e só fecha por ação da pessoa', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    render(<AppToaster />);
    act(() => { notify.error('Não foi possível salvar o ativo.'); });
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Não foi possível salvar o ativo.');
    act(() => { vi.advanceTimersByTime(10_000); });
    expect(screen.getByRole('alert')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Fechar notificação' }));
    await waitFor(() => expect(screen.queryByText('Não foi possível salvar o ativo.')).not.toBeInTheDocument());
    vi.useRealTimers();
  });

  it('sucesso usa role="status"', async () => {
    render(<AppToaster />);
    act(() => { notify.success('Ativo criado com sucesso.'); });
    expect(await screen.findByRole('status')).toHaveTextContent('Ativo criado com sucesso.');
  });

  it('API antiga <Toast> sem Toaster montado renderiza no lugar', () => {
    render(<Toast toast={{ id: '1', type: 'success', message: 'Salvo.' }} onClose={vi.fn()} />);
    expect(screen.getByRole('status')).toHaveTextContent('Salvo.');
  });

  it('API antiga <Toast> com Toaster montado encaminha para o contêiner global', async () => {
    render(
      <>
        <AppToaster />
        <div data-testid="local"><Toast toast={{ id: 'x1', type: 'error', message: 'Erro ao inativar ativo.' }} onClose={vi.fn()} /></div>
      </>,
    );
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Erro ao inativar ativo.');
    expect(screen.getByTestId('local')).toBeEmptyDOMElement();
  });
});

// ─── Sessão (UX-017) ────────────────────────────────────────────────────────

describe('Aviso de sessão', () => {
  afterEach(() => { vi.useRealTimers(); });

  it('o hook avisa antes do limite e "continuar" reinicia a contagem', () => {
    vi.useFakeTimers();
    const onExpire = vi.fn();
    const { result } = renderHook(() => useSessionTimeout(10, onExpire, true));
    // 10 min de limite, aviso 2 min antes: na verificação de 8 min o aviso aparece
    act(() => { vi.advanceTimersByTime(8 * 60_000); });
    expect(result.current.warning).toBe(true);
    expect(result.current.expiresAt).not.toBeNull();
    act(() => { result.current.extend(); });
    expect(result.current.warning).toBe(false);
    act(() => { vi.advanceTimersByTime(5 * 60_000); });
    expect(onExpire).not.toHaveBeenCalled();
  });

  it('sem reação, encerra no horário previsto', () => {
    vi.useFakeTimers();
    const onExpire = vi.fn();
    renderHook(() => useSessionTimeout(10, onExpire, true));
    act(() => { vi.advanceTimersByTime(10 * 60_000 + 1); });
    expect(onExpire).toHaveBeenCalledTimes(1);
  });

  it('o diálogo foca "Continuar conectado" e oferece "Sair"', async () => {
    const onContinue = vi.fn();
    const onLogout = vi.fn();
    render(<SessionTimeoutDialog open expiresAt={Date.now() + 119_000} onContinue={onContinue} onLogout={onLogout} />);
    expect(screen.getByRole('alertdialog', { name: 'Sua sessão vai expirar' })).toBeInTheDocument();
    const continuar = screen.getByRole('button', { name: 'Continuar conectado' });
    await waitFor(() => expect(continuar).toHaveFocus());
    expect(screen.getByText(/1:59|2:00/)).toBeInTheDocument();
    fireEvent.click(continuar);
    expect(onContinue).toHaveBeenCalled();
    fireEvent.click(screen.getByRole('button', { name: 'Sair' }));
    expect(onLogout).toHaveBeenCalled();
  });
});
