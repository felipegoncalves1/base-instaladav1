import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { Settings } from '../Settings';
import api from '../../services/api';
import React from 'react';

// Mock react-router-dom
const mockNavigate = vi.fn();
let mockParams = { tab: 'users' };
vi.mock('react-router-dom', () => ({
  useNavigate: () => mockNavigate,
  useParams: () => mockParams,
  Link: ({ children, to }: { children: React.ReactNode; to: string }) => <a href={to}>{children}</a>,
}));

// Mock api service
vi.mock('../../services/api', () => {
  return {
    default: {
      get: vi.fn(),
      patch: vi.fn(),
      post: vi.fn(),
      put: vi.fn(),
      delete: vi.fn(),
    },
  };
});

// Mock UserAccessDrawer — its behavior is tested in UserAccessDrawer.test.tsx
vi.mock('../../components/UserAccessDrawer', () => ({
  UserAccessDrawer: ({ userId, onClose, showToast }: { userId: number | null; onClose: () => void; onSaved: () => void; showToast: (t: string, m: string) => void }) => {
    if (!userId) return null;
    return React.createElement('div', { 'data-testid': 'user-access-drawer' },
      React.createElement('span', null, `Gerenciar Conta: Drawer userId=${userId}`),
      React.createElement('button', { onClick: onClose }, 'Fechar'),
      React.createElement('button', { onClick: () => showToast('success', 'ok') }, 'Salvar Status'),
    );
  },
}));

describe('Settings Users Management', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mockParams = { tab: 'users' };
  });

  it('loads and renders users list', async () => {
    // Mock user list response
    (api.get as any).mockImplementation((url: string) => {
      if (url === '/users') {
        return Promise.resolve({
          data: {
            success: true,
            data: {
              total: 1,
              data: [
                {
                  id: 1,
                  name: 'Felipe Gonçalves',
                  email: 'felipe@test.com',
                  login: 'felipe.goncalves',
                  auth_type: 'local',
                  status: 'ATIVO',
                  businessUnits: [],
                },
              ],
            },
          },
        });
      }
      return Promise.resolve({ data: { success: true, data: [] } });
    });

    render(<Settings />);

    // Verify skeleton shows while loading (SkeletonTable renders data-skeleton elements)
    expect(document.querySelector('[data-skeleton]')).toBeInTheDocument();

    // Verify user details show up
    await waitFor(() => {
      expect(screen.getByText('Felipe Gonçalves')).toBeInTheDocument();
      expect(screen.getByText('felipe@test.com')).toBeInTheDocument();
      expect(screen.getByText('felipe.goncalves')).toBeInTheDocument();
      expect(screen.getByText('ATIVO')).toBeInTheDocument();
    });
  });

  it('can open manage account drawer when Gerenciar is clicked', async () => {
    (api.get as any).mockImplementation((url: string) => {
      if (url === '/users') {
        return Promise.resolve({
          data: {
            success: true,
            data: {
              total: 1,
              data: [{ id: 1, name: 'Felipe Gonçalves', email: 'felipe@test.com', login: 'felipe.goncalves', auth_type: 'local', status: 'ATIVO' }],
            },
          },
        });
      }
      return Promise.resolve({ data: { success: true, data: [] } });
    });

    render(<Settings />);

    // Wait for the list to load
    await waitFor(() => {
      expect(screen.getByText('Felipe Gonçalves')).toBeInTheDocument();
    });

    // Drawer should not be visible yet
    expect(screen.queryByTestId('user-access-drawer')).not.toBeInTheDocument();

    // Click on "Gerenciar" button
    const manageBtn = screen.getByRole('button', { name: /Gerenciar/ });
    fireEvent.click(manageBtn);

    // Drawer opens with the correct userId
    await waitFor(() => {
      expect(screen.getByTestId('user-access-drawer')).toBeInTheDocument();
      expect(screen.getByText('Gerenciar Conta: Drawer userId=1')).toBeInTheDocument();
    });

    // Drawer has Fechar and Salvar Status buttons (from mock)
    expect(screen.getByText('Fechar')).toBeInTheDocument();
    expect(screen.getByText('Salvar Status')).toBeInTheDocument();
  });
});
