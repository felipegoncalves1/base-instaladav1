/**
 * Telas públicas de acesso: recuperação/redefinição de senha e cadastro
 * (UX-007, UX-015, UX-019, D-16, D-19).
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { ResetPassword } from '../pages/ResetPassword';
import { Register } from '../pages/Register';

vi.mock('../services/api', () => ({
  default: { get: vi.fn(), post: vi.fn() },
}));

import api from '../services/api';

beforeEach(() => {
  vi.clearAllMocks();
});

describe('ResetPassword — recuperar senha', () => {
  const renderForgot = () => render(<MemoryRouter initialEntries={['/forgot-password']}><ResetPassword /></MemoryRouter>);

  it('orienta o usuário de rede (AD) a seguir o procedimento da TI (D-19)', () => {
    renderForgot();
    expect(screen.getByRole('heading', { level: 1, name: 'Recuperar minha senha' })).toBeInTheDocument();
    expect(screen.getByText(/Usuários de rede \(AD\) alteram a senha pelo procedimento da TI\./)).toBeInTheDocument();
  });

  it('valida o e-mail junto do campo e não chama a API', async () => {
    renderForgot();
    fireEvent.click(screen.getByRole('button', { name: 'Enviar link de redefinição' }));
    await waitFor(() => {
      expect(screen.getByLabelText('E-mail corporativo')).toHaveAttribute('aria-invalid', 'true');
    });
    expect(screen.getByLabelText('E-mail corporativo')).toHaveAccessibleDescription(/Informe o e-mail corporativo\./);
    expect(api.post).not.toHaveBeenCalled();
  });

  it('envia o e-mail informado', async () => {
    vi.mocked(api.post).mockResolvedValue({ data: { success: true } });
    renderForgot();
    fireEvent.change(screen.getByLabelText('E-mail corporativo'), { target: { value: 'nome@empresa.com.br' } });
    fireEvent.click(screen.getByRole('button', { name: 'Enviar link de redefinição' }));
    await waitFor(() => expect(api.post).toHaveBeenCalledWith('/auth/forgot-password', { email: 'nome@empresa.com.br' }));
    expect(await screen.findByText(/Instruções encaminhadas com sucesso/)).toBeInTheDocument();
  });
});

describe('ResetPassword — definir nova senha', () => {
  const renderReset = () => render(<MemoryRouter initialEntries={['/reset-password?token=abc']}><ResetPassword /></MemoryRouter>);

  it('mostra todos os erros de uma vez, junto de cada campo', async () => {
    renderReset();
    fireEvent.change(screen.getByLabelText('Nova senha'), { target: { value: 'Senha@123' } });
    fireEvent.change(screen.getByLabelText('Confirmar senha'), { target: { value: 'Outra@123' } });
    fireEvent.click(screen.getByRole('button', { name: 'Atualizar minha senha' }));
    await waitFor(() => {
      expect(screen.getByLabelText('Confirmar senha')).toHaveAccessibleDescription(/As senhas digitadas não coincidem\./);
    });
    expect(api.post).not.toHaveBeenCalled();
  });

  it('envia o token e a nova senha quando válidos', async () => {
    vi.mocked(api.post).mockResolvedValue({ data: { success: true } });
    renderReset();
    fireEvent.change(screen.getByLabelText('Nova senha'), { target: { value: 'Senha@123' } });
    fireEvent.change(screen.getByLabelText('Confirmar senha'), { target: { value: 'Senha@123' } });
    fireEvent.click(screen.getByRole('button', { name: 'Atualizar minha senha' }));
    await waitFor(() => expect(api.post).toHaveBeenCalledWith('/auth/reset-password', { token: 'abc', new_password: 'Senha@123' }));
  });
});

describe('Register — solicitar acesso', () => {
  const renderRegister = () => render(<MemoryRouter initialEntries={['/register']}><Register /></MemoryRouter>);

  it('exige o login de rede antes de consultar o AD', async () => {
    renderRegister();
    fireEvent.click(screen.getByRole('button', { name: 'Consultar dados no AD' }));
    await waitFor(() => {
      expect(screen.getByLabelText('Login de rede')).toHaveAccessibleDescription(/Informe o login de rede\./);
    });
    expect(api.post).not.toHaveBeenCalled();
  });

  it('usuário fora do AD pode pedir cadastro com login local; tipo de login usa o glossário', async () => {
    vi.mocked(api.post).mockResolvedValueOnce({ data: { success: true, data: { existsInAd: false } } });
    renderRegister();
    fireEvent.change(screen.getByLabelText('Login de rede'), { target: { value: 'fulano' } });
    fireEvent.click(screen.getByRole('button', { name: 'Consultar dados no AD' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Usuário não localizado na rede (AD).');
    fireEvent.click(screen.getByRole('button', { name: 'Solicitar cadastro com login local' }));

    expect(screen.getByLabelText('Login')).toHaveValue('fulano');
    expect(screen.getByLabelText('Tipo de login')).toHaveDisplayValue('Local');
    expect(screen.getByLabelText('Nova senha')).toBeInTheDocument();
  });

  it('dados vindos do AD preenchem o formulário e dispensam senha', async () => {
    vi.mocked(api.post).mockResolvedValueOnce({
      data: { success: true, data: { existsInAd: true, fullName: 'Fulano de Tal', username: 'fulano', email: 'fulano@empresa.com.br', department: 'TI', position: 'Analista' } },
    });
    renderRegister();
    fireEvent.change(screen.getByLabelText('Login de rede'), { target: { value: 'fulano' } });
    fireEvent.click(screen.getByRole('button', { name: 'Consultar dados no AD' }));

    expect(await screen.findByLabelText('Nome completo')).toHaveValue('Fulano de Tal');
    expect(screen.getByLabelText('Tipo de login')).toHaveDisplayValue('Rede (AD)');
    expect(screen.queryByLabelText('Nova senha')).not.toBeInTheDocument();

    vi.mocked(api.post).mockResolvedValueOnce({ data: { success: true, data: { message: 'Solicitação enviada.' } } });
    fireEvent.click(screen.getByRole('button', { name: 'Solicitar acesso' }));
    await waitFor(() => expect(api.post).toHaveBeenLastCalledWith('/auth/register', {
      name: 'Fulano de Tal',
      email: 'fulano@empresa.com.br',
      login: 'fulano',
      auth_type: 'ad',
      password: null,
      position: 'Analista',
      department: 'TI',
    }));
  });
});
