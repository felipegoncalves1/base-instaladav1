/**
 * Troca de senha: regras, janela "Alterar senha", item no menu da conta (só conta
 * local) e etapa "Defina sua nova senha" do primeiro acesso, na tela de login.
 */
import React from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import { setupUser } from './userEvent';
import { notify } from '../components/ui/Toast';
import { ChangePasswordDialog } from '../components/profile/ChangePasswordDialog';
import {
  DEFAULT_PASSWORD_POLICY,
  newPasswordIssue,
  passwordRules,
  policyFromApiDetails,
} from '../components/profile/passwordPolicy';

const mockNavigate = vi.fn();
vi.mock('react-router-dom', () => ({
  useNavigate: () => mockNavigate,
  Link: ({ children, to, ...rest }: { children: React.ReactNode; to: string; [key: string]: unknown }) => (
    <a href={to} {...rest}>{children}</a>
  ),
}));

vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));
import { useAuth } from '../context/AuthContext';
import { UserMenu } from '../components/profile/UserMenu';
import { Login } from '../pages/Login';

const BASIC = { strong: false, minLength: 8, maxLength: 64 };
const CURRENT = 'Provisoria@1';
const NEXT = 'Nova#Senha2026';

const apiFieldError = (field: string, message: string, code = 'VALIDATION_ERROR', status = 400) => ({
  response: { status, data: { success: false, error: { code, message, details: [{ field, message }] } } },
});

let successSpy: ReturnType<typeof vi.spyOn>;
beforeEach(() => {
  vi.clearAllMocks();
  successSpy = vi.spyOn(notify, 'success').mockImplementation(() => 'id');
});
afterEach(() => successSpy.mockRestore());

describe('Política de senha (front)', () => {
  it('forte: lista as regras do padrão e explica o que falta', () => {
    expect(passwordRules(DEFAULT_PASSWORD_POLICY).map((r) => r.label)).toEqual([
      'Pelo menos 8 caracteres',
      'Uma letra maiúscula',
      'Uma letra minúscula',
      'Um número',
      'Um caractere especial (ex.: ! @ # $ %)',
    ]);
    expect(newPasswordIssue('abc', DEFAULT_PASSWORD_POLICY)).toBe(
      'A nova senha precisa ter pelo menos 8 caracteres, uma letra maiúscula, um número e um caractere especial (ex.: ! @ # $ %).',
    );
    expect(newPasswordIssue(NEXT, DEFAULT_PASSWORD_POLICY)).toBeNull();
    expect(newPasswordIssue(CURRENT, DEFAULT_PASSWORD_POLICY, CURRENT)).toBe('A nova senha deve ser diferente da atual.');
  });

  it('básica: letra e número; com a senha atual conhecida, inclui "Diferente da senha atual"', () => {
    expect(passwordRules(BASIC, CURRENT).map((r) => r.label)).toEqual([
      'Pelo menos 8 caracteres', 'Uma letra', 'Um número', 'Diferente da senha atual',
    ]);
    expect(newPasswordIssue('abcdefg1', BASIC)).toBeNull();
  });

  it('lê a política dos detalhes do login recusado; sem ela, a forte', () => {
    expect(policyFromApiDetails([{ code: 'PASSWORD_CHANGE_REQUIRED', passwordPolicy: BASIC }])).toEqual(BASIC);
    expect(policyFromApiDetails([])).toEqual(DEFAULT_PASSWORD_POLICY);
  });
});

describe('ChangePasswordDialog', () => {
  const renderDialog = (onSubmit = vi.fn().mockResolvedValue(undefined), policy = DEFAULT_PASSWORD_POLICY) => {
    const onClose = vi.fn();
    render(<ChangePasswordDialog open onClose={onClose} onSubmit={onSubmit} policy={policy} login="ana.souza" />);
    return { onSubmit, onClose, dialog: screen.getByRole('dialog', { name: 'Alterar senha' }) };
  };

  it('três campos com rótulo, foco na senha atual e regras ligadas à nova senha', async () => {
    const { dialog } = renderDialog();
    const atual = within(dialog).getByLabelText('Senha atual');
    const nova = within(dialog).getByLabelText('Nova senha');
    expect(within(dialog).getByLabelText('Confirmar nova senha')).toHaveAttribute('type', 'password');
    await waitFor(() => expect(atual).toHaveFocus());
    expect(atual).toHaveAttribute('autocomplete', 'current-password');
    expect(nova).toHaveAttribute('autocomplete', 'new-password');
    expect(nova).toHaveAccessibleDescription(/A nova senha precisa ter:.*Pelo menos 8 caracteres/);
  });

  it('regras conferidas enquanto digita e botão de mostrar a senha', async () => {
    const user = setupUser();
    const { dialog } = renderDialog();
    const nova = within(dialog).getByLabelText('Nova senha');
    await user.type(nova, 'abcdefgh');
    expect(within(dialog).getByText('Pelo menos 8 caracteres').closest('li')).toHaveTextContent('Atendido:');
    expect(within(dialog).getByText('Uma letra maiúscula').closest('li')).toHaveTextContent('Pendente:');

    const mostrar = within(dialog).getByRole('button', { name: 'Mostrar nova senha' });
    expect(mostrar).toHaveAttribute('aria-pressed', 'false');
    await user.click(mostrar);
    expect(mostrar).toHaveAttribute('aria-pressed', 'true');
    expect(nova).toHaveAttribute('type', 'text');
  });

  it('valida antes de enviar: erros junto de cada campo', async () => {
    const user = setupUser();
    const { onSubmit, dialog } = renderDialog();
    await user.type(within(dialog).getByLabelText('Nova senha'), 'curta');
    await user.type(within(dialog).getByLabelText('Confirmar nova senha'), 'outra');
    await user.click(within(dialog).getByRole('button', { name: 'Alterar senha' }));

    expect(await within(dialog).findByText('3 campos precisam de atenção')).toBeInTheDocument();
    expect(within(dialog).getByLabelText('Senha atual')).toHaveAccessibleDescription('Informe a senha atual.');
    expect(within(dialog).getByLabelText('Nova senha')).toHaveAttribute('aria-invalid', 'true');
    expect(within(dialog).getByLabelText('Confirmar nova senha')).toHaveAccessibleDescription(/As senhas não coincidem\./);
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it('senha atual errada (resposta da API) vai para o campo e a janela continua aberta', async () => {
    const user = setupUser();
    const onSubmit = vi.fn().mockRejectedValue(apiFieldError('currentPassword', 'A senha atual está incorreta.', 'CURRENT_PASSWORD_INVALID'));
    const { onClose, dialog } = renderDialog(onSubmit);
    await user.type(within(dialog).getByLabelText('Senha atual'), 'Errada@123');
    await user.type(within(dialog).getByLabelText('Nova senha'), NEXT);
    await user.type(within(dialog).getByLabelText('Confirmar nova senha'), NEXT);
    await user.click(within(dialog).getByRole('button', { name: 'Alterar senha' }));

    const atual = within(dialog).getByLabelText('Senha atual');
    await waitFor(() => expect(atual).toHaveAccessibleDescription('A senha atual está incorreta.'));
    expect(atual).toHaveAttribute('aria-invalid', 'true');
    await waitFor(() => expect(atual).toHaveFocus());
    expect(onClose).not.toHaveBeenCalled();
    expect(successSpy).not.toHaveBeenCalled();
  });

  it('sucesso: envia senha atual e nova, avisa e fecha', async () => {
    const user = setupUser();
    const { onSubmit, onClose, dialog } = renderDialog();
    await user.type(within(dialog).getByLabelText('Senha atual'), CURRENT);
    await user.type(within(dialog).getByLabelText('Nova senha'), NEXT);
    await user.type(within(dialog).getByLabelText('Confirmar nova senha'), NEXT);
    await user.click(within(dialog).getByRole('button', { name: 'Alterar senha' }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledWith(CURRENT, NEXT));
    await waitFor(() => expect(onClose).toHaveBeenCalled());
    expect(successSpy).toHaveBeenCalledWith('Senha alterada. As outras sessões abertas com a sua conta foram encerradas.');
  });

  it('política básica: mostra só as regras dela', () => {
    const { dialog } = renderDialog(undefined, BASIC);
    expect(within(dialog).getByText('Uma letra')).toBeInTheDocument();
    expect(within(dialog).queryByText('Uma letra maiúscula')).not.toBeInTheDocument();
  });
});

describe('Menu da conta — Alterar senha', () => {
  const mockAuth = (overrides: Record<string, unknown> = {}) => {
    const changePassword = vi.fn().mockResolvedValue(undefined);
    vi.mocked(useAuth).mockReturnValue({
      user: { id: 7, name: 'Ana Souza', login: 'ana.souza', auth_type: 'local', isLocalAccount: true, passwordPolicy: BASIC, ...overrides },
      changePassword,
    } as any);
    return { changePassword };
  };

  const renderMenu = () =>
    render(
      <UserMenu variant="topbar" name="Ana Souza" login="ana.souza" onOpenPhoto={vi.fn()} onOpenPreferences={vi.fn()} onLogout={vi.fn()} />,
    );

  it('conta local: "Alterar senha" abre a janela e grava pela sessão', async () => {
    const user = setupUser();
    const { changePassword } = mockAuth();
    renderMenu();
    await user.click(screen.getByRole('button', { name: 'Menu da conta: Ana Souza' }));
    await user.click(await screen.findByRole('menuitem', { name: 'Alterar senha' }));

    const dialog = await screen.findByRole('dialog', { name: 'Alterar senha' });
    expect(within(dialog).getByText('Uma letra')).toBeInTheDocument(); // política da conta (/auth/me)
    await user.type(within(dialog).getByLabelText('Senha atual'), CURRENT);
    await user.type(within(dialog).getByLabelText('Nova senha'), 'novasenha1');
    await user.type(within(dialog).getByLabelText('Confirmar nova senha'), 'novasenha1');
    await user.click(within(dialog).getByRole('button', { name: 'Alterar senha' }));
    await waitFor(() => expect(changePassword).toHaveBeenCalledWith(CURRENT, 'novasenha1'));
  });

  it('conta de rede (AD): sem "Alterar senha"', async () => {
    const user = setupUser();
    mockAuth({ auth_type: 'ad', isLocalAccount: false });
    renderMenu();
    await user.click(screen.getByRole('button', { name: 'Menu da conta: Ana Souza' }));
    const menu = await screen.findByRole('menu');
    expect(within(menu).getByRole('menuitem', { name: 'Preferências' })).toBeInTheDocument();
    expect(within(menu).queryByRole('menuitem', { name: 'Alterar senha' })).not.toBeInTheDocument();
  });
});

describe('Login — troca obrigatória no primeiro acesso', () => {
  const required409 = {
    response: {
      status: 409,
      data: {
        success: false,
        error: {
          code: 'PASSWORD_CHANGE_REQUIRED',
          message: 'Antes de entrar, defina uma nova senha. A senha atual é provisória.',
          details: [{ code: 'PASSWORD_CHANGE_REQUIRED', passwordPolicy: DEFAULT_PASSWORD_POLICY }],
        },
      },
    },
  };

  const setup = () => {
    const login = vi.fn().mockRejectedValue(required409);
    const completeRequiredPasswordChange = vi.fn().mockResolvedValue({ accessToken: 'novo' });
    vi.mocked(useAuth).mockReturnValue({ login, completeRequiredPasswordChange } as any);
    render(<Login />);
    return { login, completeRequiredPasswordChange };
  };

  const enterWithProvisional = async (user: ReturnType<typeof setupUser>) => {
    await user.type(screen.getByLabelText('Login'), 'ana.souza');
    await user.type(screen.getByLabelText('Senha'), CURRENT);
    await user.click(screen.getByRole('button', { name: 'Entrar' }));
    return screen.findByRole('heading', { name: 'Defina sua nova senha' });
  };

  it('pede a nova senha antes de entrar (sem ir para as telas) e depois segue o login', async () => {
    const user = setupUser();
    const { completeRequiredPasswordChange } = setup();
    const heading = await enterWithProvisional(user);

    await waitFor(() => expect(heading).toHaveFocus());
    expect(mockNavigate).not.toHaveBeenCalled();
    expect(screen.queryByLabelText('Senha')).not.toBeInTheDocument();
    expect(screen.getByText('Diferente da senha atual')).toBeInTheDocument();

    await user.type(screen.getByLabelText('Nova senha'), NEXT);
    await user.type(screen.getByLabelText('Confirmar nova senha'), NEXT);
    await user.click(screen.getByRole('button', { name: 'Salvar e entrar' }));

    await waitFor(() => expect(completeRequiredPasswordChange).toHaveBeenCalledWith('ana.souza', CURRENT, NEXT));
    await waitFor(() => expect(mockNavigate).toHaveBeenCalledWith('/'));
    expect(successSpy).toHaveBeenCalledWith('Nova senha definida.');
  });

  it('recusa repetir a senha provisória e mostra o erro da API no campo', async () => {
    const user = setupUser();
    const { completeRequiredPasswordChange } = setup();
    await enterWithProvisional(user);

    await user.type(screen.getByLabelText('Nova senha'), CURRENT);
    await user.type(screen.getByLabelText('Confirmar nova senha'), CURRENT);
    await user.click(screen.getByRole('button', { name: 'Salvar e entrar' }));
    expect(await screen.findByLabelText('Nova senha')).toHaveAccessibleDescription(/A nova senha deve ser diferente da atual\./);
    expect(completeRequiredPasswordChange).not.toHaveBeenCalled();

    completeRequiredPasswordChange.mockRejectedValueOnce(apiFieldError('newPassword', 'A nova senha precisa ter um número.', 'PASSWORD_POLICY'));
    await user.clear(screen.getByLabelText('Nova senha'));
    await user.type(screen.getByLabelText('Nova senha'), NEXT);
    await user.clear(screen.getByLabelText('Confirmar nova senha'));
    await user.type(screen.getByLabelText('Confirmar nova senha'), NEXT);
    await user.click(screen.getByRole('button', { name: 'Salvar e entrar' }));
    await waitFor(() =>
      expect(screen.getByLabelText('Nova senha')).toHaveAccessibleDescription(/A nova senha precisa ter um número\./),
    );
    expect(mockNavigate).not.toHaveBeenCalled();
  });

  it('"Voltar para o login" descarta a senha provisória', async () => {
    const user = setupUser();
    setup();
    await enterWithProvisional(user);
    await user.click(screen.getByRole('button', { name: 'Voltar para o login' }));

    expect(screen.getByLabelText('Login')).toHaveValue('ana.souza');
    expect(screen.getByLabelText('Senha')).toHaveValue('');
  });
});
