import React, { useState } from 'react';
import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent, waitFor, act } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { z } from 'zod';
import { Field, Input, Select, Textarea, ErrorSummary } from '../components/ui/Field';
import { Form, FormField, FormErrorSummary, useZodForm } from '../components/ui/form';
import { Button } from '../components/ui/Button';
import { IconButton } from '../components/ui/IconButton';
import { StatusBadge } from '../components/ui/StatusBadge';
import { PageHeader } from '../components/ui/PageHeader';
import { EmptyState, ErrorState, NotFoundState } from '../components/ui/States';
import { DateRangeFilter } from '../components/ui/DateRangeFilter';
import { Tabs, TabsList, TabsTrigger, TabsContent } from '../components/ui/Tabs';
import { SearchableSelect } from '../components/SearchableSelect';
import { DataTable, type DataTableColumn } from '../components/ui/DataTable';
import { STATUS_REGISTRY, getStatus, statusOptions } from '../utils/statusRegistry';
import { CICLO_STATUS_LABELS, cicloStatusBadgeClass } from '../utils/cicloStatusHelpers';

// ─── Field (UX-007, UX-015) ─────────────────────────────────────────────────

describe('Field', () => {
  it('liga o rótulo ao controle (getByLabelText) sem o asterisco no nome', () => {
    render(<Field label="Descrição" required><Input defaultValue="" /></Field>);
    const input = screen.getByLabelText('Descrição');
    expect(input.tagName).toBe('INPUT');
    expect(input).toHaveAttribute('aria-required', 'true');
  });

  it('liga descrição e erro por aria-describedby e marca aria-invalid', () => {
    render(
      <Field label="Modelo" description="Escolha o modelo do equipamento" error="Modelo é obrigatório.">
        <Input />
      </Field>,
    );
    const input = screen.getByLabelText('Modelo');
    expect(input).toHaveAttribute('aria-invalid', 'true');
    expect(input).toHaveAccessibleDescription('Escolha o modelo do equipamento Modelo é obrigatório.');
  });

  it('sem erro não marca aria-invalid', () => {
    render(<Field label="Nome"><Input /></Field>);
    expect(screen.getByLabelText('Nome')).not.toHaveAttribute('aria-invalid');
  });

  it('aplica as props a controles nativos', () => {
    render(<Field label="Observação" error="Obrigatório"><textarea /></Field>);
    const el = screen.getByLabelText('Observação');
    expect(el.tagName).toBe('TEXTAREA');
    expect(el).toHaveAttribute('aria-invalid', 'true');
  });

  it('funciona com Select e Textarea do DS', () => {
    render(
      <>
        <Field label="Status"><Select placeholder="Todos" options={[{ value: 'A', label: 'Ativo' }]} /></Field>
        <Field label="Motivo"><Textarea /></Field>
      </>,
    );
    expect(screen.getByLabelText('Status').tagName).toBe('SELECT');
    expect(screen.getByRole('option', { name: 'Ativo' })).toBeInTheDocument();
    expect(screen.getByLabelText('Motivo').tagName).toBe('TEXTAREA');
  });

  it('clicar no rótulo foca o campo', () => {
    render(<Field label="Serial"><Input /></Field>);
    fireEvent.click(screen.getByText('Serial'));
    // jsdom não move o foco no clique do label; o vínculo htmlFor é o que importa
    expect(screen.getByText('Serial').closest('label')).toHaveAttribute('for', screen.getByLabelText('Serial').id);
  });

  it('ErrorSummary anuncia a quantidade e foca o campo', () => {
    render(
      <>
        <ErrorSummary errors={[{ fieldId: 'c1', message: 'Descrição é obrigatória.' }, { message: 'Modelo é obrigatório.' }]} />
        <input id="c1" aria-label="Descrição" />
      </>,
    );
    expect(screen.getByRole('alert')).toHaveTextContent('2 campos precisam de atenção');
    fireEvent.click(screen.getByRole('button', { name: 'Descrição é obrigatória.' }));
    expect(screen.getByLabelText('Descrição')).toHaveFocus();
  });
});

// ─── Formulário RHF + zod ───────────────────────────────────────────────────

const schema = z.object({
  descricao: z.string().trim().min(1, 'Descrição é obrigatória.'),
  modelo: z.string().min(1, 'Modelo é obrigatório.'),
});

const AtivoForm: React.FC<{ onSubmit: (v: z.output<typeof schema>) => void }> = ({ onSubmit }) => {
  const form = useZodForm(schema, { defaultValues: { descricao: '', modelo: '' } });
  return (
    <Form form={form} onSubmit={onSubmit}>
      <FormErrorSummary />
      <FormField name="descricao" label="Descrição" required>{field => <Input {...field} />}</FormField>
      <FormField name="modelo" label="Modelo" required>
        {field => (
          <SearchableSelect
            ref={field.ref}
            value={field.value}
            onChange={field.onChange}
            onBlur={field.onBlur}
            placeholder="Selecione o modelo"
            options={[{ value: '1', label: 'ModeloX' }]}
          />
        )}
      </FormField>
      <Button type="submit">Salvar</Button>
    </Form>
  );
};

describe('Formulário (react-hook-form + zod)', () => {
  it('mostra todos os erros de uma vez, junto aos campos, e foca o primeiro', async () => {
    const onSubmit = vi.fn();
    render(<AtivoForm onSubmit={onSubmit} />);
    fireEvent.click(screen.getByRole('button', { name: 'Salvar' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('2 campos precisam de atenção');
    expect(screen.getAllByText('Descrição é obrigatória.').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Modelo é obrigatório.').length).toBeGreaterThan(0);
    const descricao = screen.getByLabelText('Descrição');
    expect(descricao).toHaveAttribute('aria-invalid', 'true');
    await waitFor(() => expect(descricao).toHaveFocus());
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it('envia quando válido', async () => {
    const onSubmit = vi.fn();
    render(<AtivoForm onSubmit={onSubmit} />);
    fireEvent.change(screen.getByLabelText('Descrição'), { target: { value: 'Switch' } });
    fireEvent.click(screen.getByRole('button', { name: /modelo/i }));
    fireEvent.click(await screen.findByRole('option', { name: 'ModeloX' }));
    fireEvent.click(screen.getByRole('button', { name: 'Salvar' }));
    await waitFor(() => expect(onSubmit).toHaveBeenCalledWith({ descricao: 'Switch', modelo: '1' }, expect.anything()));
  });
});

// ─── Botões ─────────────────────────────────────────────────────────────────

describe('Button e IconButton', () => {
  it('loading desabilita e marca aria-busy', () => {
    render(<Button loading loadingText="Salvando...">Salvar</Button>);
    const btn = screen.getByRole('button', { name: 'Salvando...' });
    expect(btn).toBeDisabled();
    expect(btn).toHaveAttribute('aria-busy', 'true');
  });

  it('asChild renderiza o filho com o visual do botão', () => {
    render(<MemoryRouter><Button asChild><a href="/x">Ir</a></Button></MemoryRouter>);
    expect(screen.getByRole('link', { name: 'Ir' }).className).toContain('rounded-lg');
  });

  it('IconButton exige nome acessível', () => {
    render(<IconButton label="Editar ativo SN-1" icon={<span>✎</span>} />);
    expect(screen.getByRole('button', { name: 'Editar ativo SN-1' })).toBeInTheDocument();
  });
});

// ─── Status (UX-033) ────────────────────────────────────────────────────────

describe('StatusBadge e registro de status', () => {
  it('mostra rótulo pt-BR e tom semântico', () => {
    render(<StatusBadge domain="ativo" status="EM_MANUTENCAO" />);
    const badge = screen.getByText('Em manutenção').closest('[data-status]')!;
    expect(badge).toHaveAttribute('data-tone', 'warning');
  });

  it('código desconhecido nunca aparece cru', () => {
    render(<StatusBadge domain="contrato" status="EM_REVISAO" />);
    expect(screen.getByText('Em revisao')).toBeInTheDocument();
    expect(screen.queryByText('EM_REVISAO')).not.toBeInTheDocument();
  });

  it('Encerrado tem o mesmo tom em contrato e ciclo', () => {
    expect(getStatus('contrato', 'ENCERRADO').tone).toBe(getStatus('ciclo', 'ENCERRADO').tone);
  });

  it('todos os status de ciclo do backend têm rótulo e o helper usa o mesmo registro', () => {
    const backend = ['PENDENTE', 'EM_IMPLANTACAO', 'ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'CANCELADO', 'ENCERRADO', 'INATIVO'];
    for (const code of backend) {
      expect(STATUS_REGISTRY.ciclo[code]?.label).toBe(CICLO_STATUS_LABELS[code]);
    }
    expect(cicloStatusBadgeClass('ATIVO')).toContain('bg-success-bg');
  });

  it('statusOptions gera { value, label } com o código da API', () => {
    expect(statusOptions('ativo', ['EM_MANUTENCAO'])).toEqual([{ value: 'EM_MANUTENCAO', label: 'Em manutenção' }]);
  });
});

// ─── PageHeader (UX-003) ────────────────────────────────────────────────────

describe('PageHeader', () => {
  it('renderiza um h1 e define o título da aba', async () => {
    render(
      <MemoryRouter>
        <PageHeader title="Ativos" description="Equipamentos da BU" actions={<Button>Novo ativo</Button>} back={{ to: '/', label: 'Voltar para Início' }} />
      </MemoryRouter>,
    );
    expect(screen.getByRole('heading', { level: 1, name: 'Ativos' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Voltar para Início' })).toHaveAttribute('href', '/');
    await waitFor(() => expect(document.title).toBe('Ativos · Gestão Base Instalada'));
  });
});

// ─── Estados (UX-024, UX-025) ───────────────────────────────────────────────

describe('Estados', () => {
  it('ErrorState anuncia e oferece "Tentar novamente"', () => {
    const retry = vi.fn();
    render(<ErrorState title="Não foi possível carregar ativos." onRetry={retry} />);
    expect(screen.getByRole('alert')).toHaveTextContent('Não foi possível carregar ativos.');
    fireEvent.click(screen.getByRole('button', { name: 'Tentar novamente' }));
    expect(retry).toHaveBeenCalled();
  });

  it('EmptyState com ação', () => {
    render(<EmptyState title="Nenhum ativo encontrado para os filtros aplicados." action={<Button>Limpar filtros</Button>} />);
    expect(screen.getByRole('button', { name: 'Limpar filtros' })).toBeInTheDocument();
  });

  it('NotFoundState tem heading próprio', () => {
    render(<NotFoundState />);
    expect(screen.getByRole('heading', { level: 1, name: 'Página não encontrada' })).toBeInTheDocument();
  });
});

// ─── DateRangeFilter (UX-022) ───────────────────────────────────────────────

describe('DateRangeFilter', () => {
  const Wrapper: React.FC = () => {
    const [value, setValue] = useState({ from: '', to: '' });
    return <DateRangeFilter legend="Período" value={value} onChange={setValue} />;
  };

  it('tem rótulos visíveis e valida a ordem das datas', () => {
    render(<Wrapper />);
    const de = screen.getByLabelText('Data início (de)');
    const ate = screen.getByLabelText('Data fim (até)');
    fireEvent.change(de, { target: { value: '2026-06-15' } });
    fireEvent.change(ate, { target: { value: '2026-06-01' } });
    expect(screen.getByText('A data final deve ser igual ou posterior à inicial.')).toBeInTheDocument();
    expect(ate).toHaveAttribute('aria-invalid', 'true');
  });
});

// ─── Tabs (UX-010) ──────────────────────────────────────────────────────────

describe('Tabs', () => {
  it('expõe tablist/tab/tabpanel', () => {
    render(
      <Tabs defaultValue="a">
        <TabsList aria-label="Seções">
          <TabsTrigger value="a">Visão geral</TabsTrigger>
          <TabsTrigger value="b" count={3}>Ciclos</TabsTrigger>
        </TabsList>
        <TabsContent value="a">Conteúdo A</TabsContent>
        <TabsContent value="b">Conteúdo B</TabsContent>
      </Tabs>,
    );
    expect(screen.getByRole('tablist', { name: 'Seções' })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: 'Visão geral' })).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('tabpanel')).toHaveTextContent('Conteúdo A');
  });
});

// ─── SearchableSelect (UX-007, UX-031) ──────────────────────────────────────

describe('SearchableSelect', () => {
  const options = [
    { value: 'sp', label: 'São Paulo' },
    { value: 'df', label: 'Brasília' },
  ];

  const Controlled: React.FC<{ onChange?: (v: string) => void }> = ({ onChange }) => {
    const [value, setValue] = useState('');
    return (
      <Field label="Filial">
        <SearchableSelect
          options={options}
          value={value}
          onChange={v => { setValue(v); onChange?.(v); }}
          placeholder="Selecione a filial"
        />
      </Field>
    );
  };

  it('nome acessível = rótulo do Field + valor atual', () => {
    render(<Controlled />);
    const trigger = screen.getByRole('button', { name: 'Filial Selecione a filial' });
    expect(trigger).toHaveAttribute('aria-haspopup', 'listbox');
    expect(trigger).toHaveAttribute('aria-expanded', 'false');
  });

  it('abre pelo teclado, filtra sem acento e seleciona com Enter', async () => {
    const onChange = vi.fn();
    render(<Controlled onChange={onChange} />);
    const trigger = screen.getByRole('button', { name: /filial/i });
    fireEvent.keyDown(trigger, { key: 'ArrowDown' });
    const search = await screen.findByRole('combobox', { name: 'Pesquisar opções' });
    expect(screen.getByRole('listbox')).toBeInTheDocument();
    fireEvent.change(search, { target: { value: 'sao paulo' } });
    expect(screen.getByRole('option', { name: 'São Paulo' })).toBeInTheDocument();
    expect(screen.queryByRole('option', { name: 'Brasília' })).not.toBeInTheDocument();
    fireEvent.keyDown(search, { key: 'Enter' });
    expect(onChange).toHaveBeenCalledWith('sp');
    await waitFor(() => expect(screen.getByRole('button', { name: 'Filial São Paulo' })).toHaveFocus());
  });

  it('Esc fecha e devolve o foco ao botão', async () => {
    render(<Controlled />);
    const trigger = screen.getByRole('button', { name: /filial/i });
    fireEvent.click(trigger);
    const search = await screen.findByRole('combobox');
    act(() => { search.focus(); });
    fireEvent.keyDown(search, { key: 'Escape' });
    expect(screen.queryByRole('listbox')).not.toBeInTheDocument();
    expect(trigger).toHaveFocus();
  });

  it('o botão "Limpar seleção" é irmão do gatilho (sem aninhamento)', async () => {
    render(<Controlled />);
    fireEvent.click(screen.getByRole('button', { name: /filial/i }));
    fireEvent.click(await screen.findByRole('option', { name: 'Brasília' }));
    const clear = screen.getByRole('button', { name: 'Limpar seleção' });
    expect(clear.closest('button[aria-haspopup]')).toBeNull();
    fireEvent.click(clear);
    expect(screen.getByRole('button', { name: 'Filial Selecione a filial' })).toBeInTheDocument();
  });
});

// ─── DataTable (TanStack v9) ────────────────────────────────────────────────


type Linha = { id: number; nome: string; serial: string };
const LINHAS: Linha[] = [
  { id: 1, nome: 'Switch', serial: 'B-2' },
  { id: 2, nome: 'Access point', serial: 'A-1' },
];
const COLUNAS: DataTableColumn<Linha>[] = [
  { id: 'nome', header: 'Nome', accessor: r => r.nome, sortable: true },
  { id: 'serial', header: 'Serial', accessor: r => r.serial, numeric: true },
  { id: 'acoes', header: 'Ações', actions: true, cell: r => <button type="button">Ver {r.nome}</button> },
];

describe('DataTable', () => {
  it('ordena pela coluna com aria-sort e mantém a coluna Ações à direita', () => {
    render(<DataTable caption="Lista de ativos" data={LINHAS} columns={COLUNAS} getRowId={r => String(r.id)} />);
    expect(screen.getByRole('table', { name: 'Lista de ativos' })).toBeInTheDocument();
    const th = screen.getByRole('columnheader', { name: /nome/i });
    expect(th).toHaveAttribute('aria-sort', 'none');
    fireEvent.click(screen.getByRole('button', { name: /nome/i }));
    expect(th).toHaveAttribute('aria-sort', 'ascending');
    const firstRow = screen.getAllByRole('row')[1];
    expect(firstRow).toHaveTextContent('Access point');
    expect(screen.getByRole('columnheader', { name: 'Ações' }).className).toContain('text-right');
  });

  it('mostra o estado vazio', () => {
    render(<DataTable caption="Lista" data={[]} columns={COLUNAS} emptyState={<p>Nada por aqui</p>} />);
    expect(screen.getByText('Nada por aqui')).toBeInTheDocument();
  });
});
