import React, { useState } from 'react';
import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter, Routes, Route, useLocation } from 'react-router-dom';
import { CommandPalette, useCommandPaletteShortcut, type CommandPaletteItem } from '../components/CommandPalette';
import { NAVIGATION, filterNavigation, findActiveItem, getRouteMeta } from '../layouts/navigation';

const ITEMS: CommandPaletteItem[] = [
  { id: 'ativos', label: 'Ativos', to: '/ativos', group: 'Principal' },
  { id: 'filiais', label: 'Filiais', to: '/cadastros/filiais', group: 'Cadastros' },
  { id: 'aprov', label: 'Aprovação de Usuários', to: '/aprovacoes/usuarios', group: 'Principal' },
];

const Location: React.FC = () => <p data-testid="local">{useLocation().pathname}</p>;

const Harness: React.FC = () => {
  const [open, setOpen] = useState(false);
  useCommandPaletteShortcut(() => setOpen(o => !o));
  return (
    <>
      <button onClick={() => setOpen(true)}>Buscar telas</button>
      <CommandPalette items={ITEMS} open={open} onOpenChange={setOpen} />
      <Routes><Route path="*" element={<Location />} /></Routes>
    </>
  );
};

const renderHarness = () => render(<MemoryRouter initialEntries={['/']}><Harness /></MemoryRouter>);

describe('CommandPalette', () => {
  it('abre com Ctrl+K e lista as telas permitidas', async () => {
    renderHarness();
    fireEvent.keyDown(window, { key: 'k', ctrlKey: true });
    expect(await screen.findByRole('dialog', { name: 'Ir para uma tela' })).toBeInTheDocument();
    expect(screen.getByRole('option', { name: 'Ativos' })).toBeInTheDocument();
    expect(screen.getByRole('option', { name: 'Filiais' })).toBeInTheDocument();
  });

  it('busca sem acento e navega ao escolher', async () => {
    renderHarness();
    fireEvent.click(screen.getByRole('button', { name: 'Buscar telas' }));
    const input = await screen.findByRole('combobox', { name: 'Buscar telas' });
    fireEvent.change(input, { target: { value: 'aprovacao' } });
    await waitFor(() => expect(screen.queryByRole('option', { name: 'Ativos' })).not.toBeInTheDocument());
    fireEvent.click(screen.getByRole('option', { name: 'Aprovação de Usuários' }));
    await waitFor(() => expect(screen.getByTestId('local')).toHaveTextContent('/aprovacoes/usuarios'));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('mostra mensagem quando nada é encontrado', async () => {
    renderHarness();
    fireEvent.keyDown(window, { key: 'K', metaKey: true });
    const input = await screen.findByRole('combobox', { name: 'Buscar telas' });
    fireEvent.change(input, { target: { value: 'xyz-inexistente' } });
    expect(await screen.findByText('Nenhuma tela encontrada.')).toBeInTheDocument();
  });
});

describe('navigation — mapa de rotas', () => {
  const canRead = (mods: string[]) => (m: string) => mods.includes(m);

  it('filtra itens sem permissão e remove grupos vazios', () => {
    const entries = filterNavigation(NAVIGATION, canRead(['ativos']));
    const keys = entries.map(e => e.key);
    // Ativos fica no grupo Base Instalada: o grupo aparece só com ele.
    expect(keys).toEqual(['inicio', 'base-instalada']);
    const grupo = entries[1];
    expect(grupo.kind === 'group' && grupo.items.map(i => i.key)).toEqual(['ativos']);
  });

  it('dossiê do ativo ativa "Ativos" e tem trilha própria', () => {
    expect(findActiveItem(NAVIGATION, '/ativos/9/dossie')?.item.key).toBe('ativos');
    expect(getRouteMeta('/ativos/9/dossie')).toMatchObject({ title: 'Dossiê do ativo', trail: ['Base Instalada', 'Ativos', 'Dossiê do ativo'] });
  });

  it('rotas de configurações têm trilha com o grupo e largura correta', () => {
    expect(getRouteMeta('/settings/users')).toMatchObject({ trail: ['Configurações', 'Usuários'], width: 'fluid' });
    expect(getRouteMeta('/settings/smtp').width).toBe('narrow');
  });

  it('rota desconhecida vira "Página não encontrada"', () => {
    expect(getRouteMeta('/rota-que-nao-existe').title).toBe('Página não encontrada');
  });

  it('o atalho antigo /settings/approvals ativa Aprovação de Usuários', () => {
    expect(findActiveItem(NAVIGATION, '/settings/approvals')?.item.key).toBe('aprovacoes');
  });

  it('ignora mudança de permissão sem efeito colateral', () => {
    const spy = vi.fn();
    filterNavigation(NAVIGATION, m => { spy(m); return false; });
    expect(spy).toHaveBeenCalledWith('webhook_events');
  });
});
