/**
 * ApprovalUserDrawer.test.tsx
 * Drawer de análise de cadastro: aprovar exige BU, rejeitar usa ConfirmDialog
 * com motivo obrigatório e ambos avisam o contador do menu.
 */
import type { ComponentProps } from 'react';
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { ApprovalUserDrawer } from '../components/ApprovalUserDrawer';
import { APPROVALS_CHANGED_EVENT } from '../hooks/usePendingApprovalsCount';

vi.mock('../services/api', () => ({ default: { get: vi.fn(), post: vi.fn() } }));
import api from '../services/api';

const DETAIL = {
  id: 7, name: 'Ana Souza', email: 'ana@t.com', login: 'ana.souza', auth_type: 'ad',
  status: 'PENDENTE', created_at: '2026-06-15T10:30:00Z', request_id: 70, request_status: 'PENDENTE',
};
const ACCESS = {
  businessUnits: [],
  availableRoles: [{ id: 2, name: 'Operador' }],
  availableBusinessUnits: [{ id: 10, name: 'TECNOSET', code: 'TEC' }],
};

function renderDrawer(overrides: Partial<ComponentProps<typeof ApprovalUserDrawer>> = {}) {
  const props = {
    userId: 7,
    canUpdate: true,
    onClose: vi.fn(),
    onApproved: vi.fn(),
    onRejected: vi.fn(),
    ...overrides,
  };
  render(<ApprovalUserDrawer {...props} />);
  return props;
}

let changedEvents = 0;
const onChanged = () => { changedEvents += 1; };

beforeEach(() => {
  vi.clearAllMocks();
  changedEvents = 0;
  window.addEventListener(APPROVALS_CHANGED_EVENT, onChanged);
  vi.mocked(api.get).mockImplementation(async (url: string) => {
    if (url.includes('/approval/pending/')) return { data: { data: DETAIL } };
    if (url.includes('/access')) return { data: { data: ACCESS } };
    return { data: { data: [] } };
  });
  vi.mocked(api.post).mockResolvedValue({ data: { success: true } });
});

afterEach(() => {
  window.removeEventListener(APPROVALS_CHANGED_EVENT, onChanged);
});

describe('ApprovalUserDrawer', () => {
  it('mostra dados do solicitante com glossário e data formatada', async () => {
    renderDrawer();
    expect(await screen.findByText('Analisar cadastro: Ana Souza')).toBeInTheDocument();
    expect(screen.getByText('Rede (AD)')).toBeInTheDocument();
    expect(screen.getByText(/^15\/06\/2026 \d{2}:\d{2}$/)).toBeInTheDocument();
  });

  it('"Aprovar acesso" fica desabilitado até haver empresa com abrangência e aprova avisando o contador', async () => {
    const props = renderDrawer();
    await screen.findByText('Nenhuma empresa configurada');
    expect(screen.getByRole('button', { name: 'Aprovar acesso' })).toBeDisabled();

    fireEvent.click(screen.getByRole('button', { name: 'Adicionar empresa' }));
    fireEvent.click(screen.getByRole('button', { name: /^Empresa/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'TECNOSET' }));
    fireEvent.click(screen.getByRole('button', { name: /^Perfil/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'Operador' }));
    // AJ-USR-02: a abrangência é escolha explícita — sem ela, o vínculo não entra.
    fireEvent.click(screen.getByRole('button', { name: 'Vincular empresa' }));
    expect(await screen.findByText('Escolha a abrangência: Todos os Projetos da empresa ou Projetos selecionados.')).toBeInTheDocument();
    fireEvent.click(screen.getByLabelText('Todos os Projetos da empresa'));
    fireEvent.click(screen.getByRole('button', { name: 'Vincular empresa' }));

    const approve = await screen.findByRole('button', { name: 'Aprovar acesso' });
    await waitFor(() => expect(approve).toBeEnabled());
    fireEvent.click(approve);

    await waitFor(() => {
      expect(api.post).toHaveBeenCalledWith('/v1/admin/approval/7/approve-full', {
        businessUnits: [{ businessUnitId: 10, roleId: 2, accessMode: 'GLOBAL_BU', projectIds: [] }],
      });
      expect(props.onApproved).toHaveBeenCalled();
    });
    expect(changedEvents).toBe(1);
  });

  it('rejeitar usa ConfirmDialog com motivo obrigatório e avisa o contador', async () => {
    const props = renderDrawer();
    await screen.findByText('Analisar cadastro: Ana Souza');

    fireEvent.click(screen.getByRole('button', { name: 'Rejeitar cadastro' }));
    const dialog = await screen.findByRole('alertdialog');
    expect(within(dialog).getByRole('button', { name: 'Voltar' })).toBeInTheDocument();

    fireEvent.click(within(dialog).getByRole('button', { name: 'Rejeitar cadastro' }));
    expect(await within(dialog).findByText('Informe o motivo da rejeição.')).toBeInTheDocument();
    expect(api.post).not.toHaveBeenCalled();

    fireEvent.change(within(dialog).getByLabelText('Motivo da rejeição'), { target: { value: 'Cadastro duplicado' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Rejeitar cadastro' }));
    await waitFor(() => {
      expect(api.post).toHaveBeenCalledWith('/v1/admin/approval/7/reject', { reason: 'Cadastro duplicado' });
      expect(props.onRejected).toHaveBeenCalled();
    });
    expect(changedEvents).toBe(1);
  });

  it('somente leitura: sem aprovar/rejeitar e com aviso', async () => {
    renderDrawer({ canUpdate: false });
    await screen.findByText('Analisar cadastro: Ana Souza');
    expect(screen.queryByRole('button', { name: 'Aprovar acesso' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Rejeitar cadastro' })).not.toBeInTheDocument();
    expect(screen.getByText(/apenas permissão de visualização/)).toBeInTheDocument();
  });
});
