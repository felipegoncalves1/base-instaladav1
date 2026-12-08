import { describe, it, expect, vi, afterEach } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { AppModal } from '../components/AppModal';
import { AppDrawer } from '../components/AppDrawer';
import { ConfirmDialog } from '../components/ConfirmDialog';

// ─── Portal & scroll-lock helpers ────────────────────────────────────────────

describe('Portal behavior', () => {
  afterEach(() => {
    document.body.style.overflow = '';
    document.documentElement.style.overflow = '';
  });

  it('AppModal renderiza no document.body via portal', () => {
    render(<AppModal open onClose={vi.fn()} title="Portal Test"><p>conteudo</p></AppModal>);
    // O dialog deve estar em document.body, não dentro do container de teste
    const dialog = document.body.querySelector('[role="dialog"]');
    expect(dialog).not.toBeNull();
  });

  it('AppDrawer renderiza no document.body via portal', () => {
    render(<AppDrawer open onClose={vi.fn()} title="Drawer Portal"><p>d</p></AppDrawer>);
    const dialog = document.body.querySelector('[role="dialog"]');
    expect(dialog).not.toBeNull();
  });

  it('ConfirmDialog renderiza no document.body via portal', () => {
    render(<ConfirmDialog open message="msg" onConfirm={vi.fn()} onCancel={vi.fn()} />);
    const dialog = document.body.querySelector('[role="alertdialog"]');
    expect(dialog).not.toBeNull();
  });

  it('AppModal bloqueia scroll do body quando abre', () => {
    render(<AppModal open onClose={vi.fn()} title="T"><p>b</p></AppModal>);
    expect(document.body.style.overflow).toBe('hidden');
  });

  it('AppModal restaura scroll do body quando fecha', () => {
    const { rerender } = render(<AppModal open onClose={vi.fn()} title="T"><p>b</p></AppModal>);
    expect(document.body.style.overflow).toBe('hidden');
    rerender(<AppModal open={false} onClose={vi.fn()} title="T"><p>b</p></AppModal>);
    expect(document.body.style.overflow).not.toBe('hidden');
  });

  it('AppDrawer bloqueia scroll do body quando abre', () => {
    render(<AppDrawer open onClose={vi.fn()} title="T"><p>d</p></AppDrawer>);
    expect(document.body.style.overflow).toBe('hidden');
  });

  it('ConfirmDialog bloqueia scroll do body quando abre', () => {
    render(<ConfirmDialog open message="msg" onConfirm={vi.fn()} onCancel={vi.fn()} />);
    expect(document.body.style.overflow).toBe('hidden');
  });

  it('overlay usa z-index >= 1000', () => {
    render(<AppModal open onClose={vi.fn()} title="T"><p>b</p></AppModal>);
    const overlay = document.body.querySelector('.fixed.inset-0') as HTMLElement;
    expect(overlay).not.toBeNull();
    // z-[1000] class should be present
    expect(overlay?.className).toContain('z-[1000]');
  });
});

// ─── AppModal ─────────────────────────────────────────────────────────────────

describe('AppModal', () => {
  it('não renderiza quando open=false', () => {
    render(<AppModal open={false} onClose={vi.fn()} title="Teste"><p>Conteúdo</p></AppModal>);
    expect(screen.queryByText('Conteúdo')).not.toBeInTheDocument();
  });

  it('renderiza título quando open=true', () => {
    render(<AppModal open onClose={vi.fn()} title="Meu Modal"><p>body</p></AppModal>);
    expect(screen.getByText('Meu Modal')).toBeInTheDocument();
  });

  it('renderiza descrição opcional', () => {
    render(<AppModal open onClose={vi.fn()} title="T" description="Desc do modal"><p>b</p></AppModal>);
    expect(screen.getByText('Desc do modal')).toBeInTheDocument();
  });

  it('renderiza o body (children)', () => {
    render(<AppModal open onClose={vi.fn()} title="T"><p>Corpo do modal</p></AppModal>);
    expect(screen.getByText('Corpo do modal')).toBeInTheDocument();
  });

  it('renderiza footer quando fornecido', () => {
    render(
      <AppModal open onClose={vi.fn()} title="T" footer={<button>Salvar</button>}>
        <p>b</p>
      </AppModal>
    );
    expect(screen.getByRole('button', { name: 'Salvar' })).toBeInTheDocument();
  });

  it('não renderiza footer quando não fornecido', () => {
    render(<AppModal open onClose={vi.fn()} title="T"><p>b</p></AppModal>);
    expect(screen.queryByRole('button', { name: 'Salvar' })).not.toBeInTheDocument();
  });

  it('botão fechar chama onClose', () => {
    const onClose = vi.fn();
    render(<AppModal open onClose={onClose} title="T"><p>b</p></AppModal>);
    fireEvent.click(screen.getByLabelText('Fechar janela'));
    expect(onClose).toHaveBeenCalledTimes(1);
  });

  it('tecla ESC chama onClose quando closeOnEsc=true', () => {
    const onClose = vi.fn();
    render(<AppModal open onClose={onClose} title="T"><p>b</p></AppModal>);
    fireEvent.keyDown(document, { key: 'Escape' });
    expect(onClose).toHaveBeenCalledTimes(1);
  });

  it('tecla ESC não chama onClose quando closeOnEsc=false', () => {
    const onClose = vi.fn();
    render(<AppModal open onClose={onClose} title="T" closeOnEsc={false}><p>b</p></AppModal>);
    fireEvent.keyDown(document, { key: 'Escape' });
    expect(onClose).not.toHaveBeenCalled();
  });

  it('tem role=dialog e aria-modal', () => {
    render(<AppModal open onClose={vi.fn()} title="T"><p>b</p></AppModal>);
    const dialog = screen.getByRole('dialog');
    expect(dialog).toHaveAttribute('aria-modal', 'true');
  });
});

// ─── AppDrawer ────────────────────────────────────────────────────────────────

describe('AppDrawer', () => {
  it('não renderiza quando open=false', () => {
    render(<AppDrawer open={false} onClose={vi.fn()} title="Drawer"><p>d</p></AppDrawer>);
    expect(screen.queryByText('Drawer')).not.toBeInTheDocument();
  });

  it('renderiza título quando open=true', () => {
    render(<AppDrawer open onClose={vi.fn()} title="Meu Drawer"><p>d</p></AppDrawer>);
    expect(screen.getByText('Meu Drawer')).toBeInTheDocument();
  });

  it('renderiza descrição opcional', () => {
    render(<AppDrawer open onClose={vi.fn()} title="T" description="Desc do drawer"><p>d</p></AppDrawer>);
    expect(screen.getByText('Desc do drawer')).toBeInTheDocument();
  });

  it('renderiza children', () => {
    render(<AppDrawer open onClose={vi.fn()} title="T"><p>Conteúdo drawer</p></AppDrawer>);
    expect(screen.getByText('Conteúdo drawer')).toBeInTheDocument();
  });

  it('renderiza footer quando fornecido', () => {
    render(
      <AppDrawer open onClose={vi.fn()} title="T" footer={<button>OK</button>}>
        <p>d</p>
      </AppDrawer>
    );
    expect(screen.getByRole('button', { name: 'OK' })).toBeInTheDocument();
  });

  it('botão fechar chama onClose', () => {
    const onClose = vi.fn();
    render(<AppDrawer open onClose={onClose} title="T"><p>d</p></AppDrawer>);
    fireEvent.click(screen.getByLabelText('Fechar painel'));
    expect(onClose).toHaveBeenCalledTimes(1);
  });

  it('tecla ESC chama onClose quando closeOnEsc=true', () => {
    const onClose = vi.fn();
    render(<AppDrawer open onClose={onClose} title="T"><p>d</p></AppDrawer>);
    fireEvent.keyDown(document, { key: 'Escape' });
    expect(onClose).toHaveBeenCalledTimes(1);
  });

  it('tem role=dialog e aria-modal', () => {
    render(<AppDrawer open onClose={vi.fn()} title="T"><p>d</p></AppDrawer>);
    const dialog = screen.getByRole('dialog');
    expect(dialog).toHaveAttribute('aria-modal', 'true');
  });
});

// ─── ConfirmDialog ────────────────────────────────────────────────────────────

describe('ConfirmDialog', () => {
  it('não renderiza quando open=false', () => {
    render(<ConfirmDialog open={false} message="msg" onConfirm={vi.fn()} onCancel={vi.fn()} />);
    expect(screen.queryByText('msg')).not.toBeInTheDocument();
  });

  it('renderiza mensagem quando open=true', () => {
    render(<ConfirmDialog open message="Deseja continuar?" onConfirm={vi.fn()} onCancel={vi.fn()} />);
    expect(screen.getByText('Deseja continuar?')).toBeInTheDocument();
  });

  it('renderiza título quando fornecido', () => {
    render(<ConfirmDialog open title="Atenção" message="msg" onConfirm={vi.fn()} onCancel={vi.fn()} />);
    expect(screen.getByText('Atenção')).toBeInTheDocument();
  });

  it('chama onConfirm ao clicar confirmar', () => {
    const onConfirm = vi.fn();
    render(<ConfirmDialog open message="msg" onConfirm={onConfirm} onCancel={vi.fn()} />);
    fireEvent.click(screen.getByText('Confirmar'));
    expect(onConfirm).toHaveBeenCalledTimes(1);
  });

  it('chama onCancel ao clicar cancelar', () => {
    const onCancel = vi.fn();
    render(<ConfirmDialog open message="msg" onConfirm={vi.fn()} onCancel={onCancel} />);
    fireEvent.click(screen.getByText('Cancelar'));
    expect(onCancel).toHaveBeenCalledTimes(1);
  });

  it('usa labels customizados', () => {
    render(<ConfirmDialog open message="msg" confirmLabel="Excluir" cancelLabel="Voltar" onConfirm={vi.fn()} onCancel={vi.fn()} />);
    expect(screen.getByText('Excluir')).toBeInTheDocument();
    expect(screen.getByText('Voltar')).toBeInTheDocument();
  });

  it('ESC chama onCancel', () => {
    const onCancel = vi.fn();
    render(<ConfirmDialog open message="msg" onConfirm={vi.fn()} onCancel={onCancel} />);
    fireEvent.keyDown(document, { key: 'Escape' });
    expect(onCancel).toHaveBeenCalledTimes(1);
  });

  it('tem role=alertdialog', () => {
    render(<ConfirmDialog open message="msg" onConfirm={vi.fn()} onCancel={vi.fn()} />);
    expect(screen.getByRole('alertdialog')).toBeInTheDocument();
  });
});
