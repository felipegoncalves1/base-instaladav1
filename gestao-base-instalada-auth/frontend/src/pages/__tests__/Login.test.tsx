import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { Login } from '../Login';
import React from 'react';

const mockNavigate = vi.fn();
vi.mock('react-router-dom', () => ({
  useNavigate: () => mockNavigate,
  Link: ({ children, to }: { children: React.ReactNode; to: string }) => <a href={to}>{children}</a>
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
    expect(screen.getByPlaceholderText('Ex: teste.user')).toBeInTheDocument();
    expect(screen.getByPlaceholderText('••••••••')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Entrar' })).toBeInTheDocument();
  });

  it('displays validation error if fields are empty on submit', async () => {
    const { container } = render(<Login />);
    const form = container.querySelector('form');
    if (form) {
      fireEvent.submit(form);
    }

    await waitFor(() => {
      expect(screen.getByText('Por favor, preencha todos os campos obrigatórios.')).toBeInTheDocument();
    });
  });

  it('accepts UPN/email format and submits login without changes', async () => {
    mockLogin.mockResolvedValue({ accessToken: 'token' });
    render(<Login />);

    const loginInput = screen.getByPlaceholderText('Ex: teste.user');
    const passwordInput = screen.getByPlaceholderText('••••••••');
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

    const loginInput = screen.getByPlaceholderText('Ex: teste.user');
    const passwordInput = screen.getByPlaceholderText('••••••••');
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
