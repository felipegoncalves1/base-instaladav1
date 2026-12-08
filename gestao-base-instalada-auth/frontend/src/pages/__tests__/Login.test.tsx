import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { Login } from '../Login';
import React from 'react';

const mockNavigate = vi.fn();
vi.mock('react-router-dom', () => ({
  useNavigate: () => mockNavigate,
  Link: ({ children, to, ...rest }: { children: React.ReactNode; to: string; [key: string]: unknown }) => (
    <a href={to} {...rest}>{children}</a>
  ),
}));

const mockLogin = vi.fn();
vi.mock('../../context/AuthContext', () => ({
  useAuth: () => ({
    login: mockLogin
  })
}));

describe('Login Component', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('renders login form with fields and buttons', () => {
    render(<Login />);

    expect(screen.getByText('Gestão de Base Instalada')).toBeInTheDocument();
    expect(screen.getByLabelText('Login')).toBeInTheDocument();
    expect(screen.getByLabelText('Senha')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Entrar' })).toBeInTheDocument();
  });

  it('displays validation errors next to each field if fields are empty on submit', async () => {
    const { container } = render(<Login />);
    const form = container.querySelector('form');
    if (form) {
      fireEvent.submit(form);
    }

    // Erro junto do campo (ligado por aria-describedby) e repetido no resumo
    await waitFor(() => {
      expect(screen.getByLabelText('Login')).toHaveAccessibleDescription(/Informe o login\./);
      expect(screen.getByLabelText('Senha')).toHaveAccessibleDescription(/Informe a senha\./);
    });
    expect(screen.getAllByText('Informe o login.')).toHaveLength(2);
    expect(screen.getByLabelText('Login')).toHaveAttribute('aria-invalid', 'true');
    expect(screen.getByLabelText('Senha')).toHaveAttribute('aria-invalid', 'true');
    expect(screen.getByRole('alert')).toHaveTextContent('2 campos precisam de atenção');
    expect(mockLogin).not.toHaveBeenCalled();
  });

  it('accepts UPN/email format and submits login without changes', async () => {
    mockLogin.mockResolvedValue({ accessToken: 'token' });
    render(<Login />);

    const loginInput = screen.getByLabelText('Login');
    const passwordInput = screen.getByLabelText('Senha');
    const submitBtn = screen.getByRole('button', { name: 'Entrar' });

    fireEvent.change(loginInput, { target: { value: 'felipe.goncalves@techub.local' } });
    fireEvent.change(passwordInput, { target: { value: 'password123' } });
    fireEvent.click(submitBtn);

    await waitFor(() => {
      expect(mockLogin).toHaveBeenCalledWith('felipe.goncalves@techub.local', 'password123');
      expect(mockNavigate).toHaveBeenCalledWith('/');
    });
  });

  it('keeps network login unchanged when user types only network login', async () => {
    mockLogin.mockResolvedValue({ accessToken: 'token' });
    render(<Login />);

    const loginInput = screen.getByLabelText('Login');
    const passwordInput = screen.getByLabelText('Senha');
    const submitBtn = screen.getByRole('button', { name: 'Entrar' });

    fireEvent.change(loginInput, { target: { value: 'felipe.goncalves' } });
    fireEvent.change(passwordInput, { target: { value: 'password123' } });
    fireEvent.click(submitBtn);

    await waitFor(() => {
      expect(mockLogin).toHaveBeenCalledWith('felipe.goncalves', 'password123');
      expect(mockNavigate).toHaveBeenCalledWith('/');
    });
  });
});

describe('Login — acessibilidade e preenchimento automático (UX-019)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('campos com autocomplete para o gerenciador de senhas', () => {
    render(<Login />);
    expect(screen.getByLabelText('Login')).toHaveAttribute('autocomplete', 'username');
    const senha = screen.getByLabelText('Senha');
    expect(senha).toHaveAttribute('autocomplete', 'current-password');
    expect(senha).toHaveAttribute('type', 'password');
  });

  it('tem um h1 e a imagem de fundo é decorativa', () => {
    const { container } = render(<Login />);
    expect(screen.getByRole('heading', { level: 1, name: 'Gestão de Base Instalada' })).toBeInTheDocument();
    const img = container.querySelector('img');
    expect(img).toHaveAttribute('alt', '');
    expect(screen.queryByAltText('Plano de Fundo')).not.toBeInTheDocument();
  });

  it('erro de autenticação é anunciado (role="alert")', async () => {
    mockLogin.mockRejectedValue({ response: { data: { message: 'Usuário ou senha inválidos.' } } });
    render(<Login />);
    fireEvent.change(screen.getByLabelText('Login'), { target: { value: 'fulano' } });
    fireEvent.change(screen.getByLabelText('Senha'), { target: { value: 'errada' } });
    fireEvent.click(screen.getByRole('button', { name: 'Entrar' }));

    const alerta = await screen.findByRole('alert');
    expect(alerta).toHaveTextContent('Usuário ou senha inválidos.');
  });

  it('nunca exibe SQL ao usuário', async () => {
    mockLogin.mockRejectedValue({ response: { data: { message: 'select * from users where login = ?' } } });
    render(<Login />);
    fireEvent.change(screen.getByLabelText('Login'), { target: { value: 'fulano' } });
    fireEvent.change(screen.getByLabelText('Senha'), { target: { value: 'x' } });
    fireEvent.click(screen.getByRole('button', { name: 'Entrar' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Serviço temporariamente indisponível.');
  });

  it('"Esqueceu a senha?" traz a orientação para usuário de rede (D-19)', () => {
    render(<Login />);
    const link = screen.getByRole('link', { name: 'Esqueceu a senha?' });
    expect(link).toHaveAttribute('href', '/forgot-password');
    expect(link).toHaveAccessibleDescription('Usuários de rede (AD) alteram a senha pelo procedimento da TI.');
  });

  it('existe um único link de cadastro', () => {
    const { container } = render(<Login />);
    expect(container.querySelectorAll('a[href="/register"]')).toHaveLength(1);
    expect(screen.getByRole('link', { name: 'Solicitar cadastro' })).toBeInTheDocument();
  });

  it('ordem de Tab: Login → Senha → Mostrar senha → Entrar → Esqueceu a senha? → Solicitar cadastro', () => {
    const { container } = render(<Login />);
    const focaveis = Array.from(container.querySelectorAll<HTMLElement>('input, button, a[href]'))
      .filter(el => !el.hasAttribute('disabled') && el.tabIndex >= 0);
    const nomes = focaveis.map(el =>
      el.tagName === 'INPUT'
        ? (el.getAttribute('autocomplete') === 'username' ? 'Login' : 'Senha')
        : (el.getAttribute('aria-label') ?? el.textContent?.trim()),
    );
    expect(nomes).toEqual(['Login', 'Senha', 'Mostrar senha', 'Entrar', 'Esqueceu a senha?', 'Solicitar cadastro']);
  });

  it('"Mostrar senha" alterna a visibilidade e expõe aria-pressed', () => {
    render(<Login />);
    const botao = screen.getByRole('button', { name: 'Mostrar senha' });
    expect(botao).toHaveAttribute('aria-pressed', 'false');
    fireEvent.click(botao);
    expect(botao).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByLabelText('Senha')).toHaveAttribute('type', 'text');
  });

  it('define o título da aba', () => {
    render(<Login />);
    expect(document.title).toBe('Entrar · Gestão Base Instalada');
  });
});
