import React, { useCallback, useEffect, useRef, useState } from 'react';
import { MapPin, Pencil, Plus, Trash2 } from 'lucide-react';
import { z } from 'zod';
import { useAuth } from '../context/AuthContext';
import { FavoritePageButton } from '../components/FavoritePageButton';
import { AppDrawer } from '../components/AppDrawer';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { SearchableSelect } from '../components/SearchableSelect';
import {
  Button,
  DataTable,
  DialogCancelButton,
  EmptyState,
  ErrorState,
  Field,
  FilterBar,
  Form,
  FormErrorSummary,
  FormField,
  FormRootError,
  IconButton,
  Input,
  PageHeader,
  Pagination,
  Select,
  StatusBadge,
  notify,
  useZodForm,
  type DataTableColumn,
  applyApiErrors,
} from '../components/ui';
import api from '../services/api';
import { maskCNPJ, maskCEP, maskPhone, rawCNPJ } from '../utils/masks';
import { pluralize } from '../utils/format';
import { enumLabel, enumOptions, statusOptions } from '../utils/enumLabels';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { HistorySection } from '../components/HistoryTimeline';
import { HISTORY_FIELD_LABELS, historyFormatter } from '../components/historyLabels';
import { offerReloadOnConflict, useRecordVersion } from '../hooks/useRecordVersion';

// ─── Permission hook ──────────────────────────────────────────────────────────

function useModulePermission(mod: string) {
  const { permissions } = useAuth();
  const p = (Array.isArray(permissions) ? permissions : []).find(x => x.module_name === mod);
  return { canRead: !!p?.can_read, canCreate: !!p?.can_create, canUpdate: !!p?.can_update, canDelete: !!p?.can_delete };
}

// ─── Types ────────────────────────────────────────────────────────────────────

interface Localidade {
  id: number; cliente_id: number; cliente_nome: string;
  codigo_localidade: string | null; nome: string; tipo_localidade: string;
  cnpj_unidade: string | null; endereco: string | null; numero: string | null;
  complemento: string | null; bairro: string | null; cidade: string | null;
  estado: string | null; cep: string | null;
  responsavel_nome: string | null; responsavel_email: string | null; responsavel_telefone: string | null;
  status: string; created_at: string;
}

interface Cliente { id: number; razao_social: string; }

const localidadeSchema = z.object({
  cliente_id: z.string().min(1, 'Cliente é obrigatório.'),
  nome: z.string().refine(v => v.trim().length > 0, 'Nome é obrigatório.'),
  codigo_localidade: z.string(),
  tipo_localidade: z.string(),
  cnpj_unidade: z.string(),
  endereco: z.string(),
  numero: z.string(),
  complemento: z.string(),
  bairro: z.string(),
  cep: z.string(),
  cidade: z.string(),
  estado: z.string(),
  responsavel_nome: z.string(),
  responsavel_telefone: z.string(),
  responsavel_email: z.string(),
  status: z.string(),
});

type FormValues = z.input<typeof localidadeSchema>;

const emptyForm: FormValues = {
  cliente_id: '', nome: '', codigo_localidade: '', tipo_localidade: 'UNIDADE',
  cnpj_unidade: '', endereco: '', numero: '', complemento: '', bairro: '',
  cep: '', cidade: '', estado: '', responsavel_nome: '',
  responsavel_telefone: '', responsavel_email: '', status: 'ATIVO',
};

// Rótulos de exibição do tipo (a API continua recebendo o código).
const TIPO_LOCALIDADE_LABELS: Record<string, string> = {
  MATRIZ: 'Matriz',
  FILIAL: 'Filial',
  CD: 'Centro de distribuição (CD)',
  LOJA: 'Loja',
  ESCRITORIO: 'Escritório',
  UNIDADE: 'Unidade',
  OUTRO: 'Outro',
};
const TIPO_OPTIONS = enumOptions(TIPO_LOCALIDADE_LABELS);
const STATUS_OPTIONS = statusOptions('cadastro', ['ATIVO', 'INATIVO']);
const ESTADOS_BR = ['AC','AL','AP','AM','BA','CE','DF','ES','GO','MA','MT','MS','MG','PA','PB','PR','PE','PI','RJ','RN','RS','RO','RR','SC','SP','SE','TO'];
const ESTADO_OPTIONS = ESTADOS_BR.map(s => ({ value: s, label: s }));
const PAGE_SIZE = 15;

// ─── Component ────────────────────────────────────────────────────────────────

export const Localidades: React.FC = () => {
  const { activeBU } = useAuth();
  const perm = useModulePermission('localidades');

  const [items, setItems]   = useState<Localidade[]>([]);
  const [total, setTotal]   = useState(0);
  const [page, setPage]     = useState(1);
  const [loading, setLoading] = useState(false);
  const [error, setError]   = useState<string | null>(null);
  // CLI-07 (bloco B08): depois da conversão das Localidades, a rota responde 404 ("Rota não encontrada.") e a tela avisa onde ficaram as lojas.
  const [retirada, setRetirada] = useState(false);

  // Filtros
  const [search, setSearch]               = useState('');
  const [filterCliente, setFilterCliente] = useState('');
  const [filterStatus, setFilterStatus]   = useState('');
  const [filterEstado, setFilterEstado]   = useState('');
  const debouncedSearch = useDebouncedValue(search.trim());

  const [clientes, setClientes] = useState<Cliente[]>([]);

  // Formulário
  const [drawerOpen, setDrawerOpen] = useState(false);
  const [editingId, setEditingId]   = useState<number | null>(null);
  const recordVersion = useRecordVersion();
  const form = useZodForm(localidadeSchema, { defaultValues: emptyForm });

  const [deleteTarget, setDeleteTarget] = useState<Localidade | null>(null);

  const buId = activeBU?.business_unit_id;
  const requestRef = useRef(0);

  // ── Carga ───────────────────────────────────────────────────────────────

  const loadClientes = useCallback(async () => {
    if (!buId) return;
    try {
      const res = await api.get('/v1/clientes', { params: { pageSize: 500, status: 'ATIVO' } });
      setClientes(res.data?.data?.data ?? []);
    } catch { /* combo opcional */ }
  }, [buId]);

  const loadItems = useCallback(async () => {
    if (!buId || !perm.canRead) return;
    const requestId = ++requestRef.current;
    setLoading(true); setError(null);
    try {
      const res = await api.get('/v1/localidades', {
        params: {
          page, pageSize: PAGE_SIZE, search: debouncedSearch || undefined,
          cliente_id: filterCliente || undefined,
          status: filterStatus || undefined,
          estado: filterEstado || undefined,
        },
      });
      if (requestId !== requestRef.current) return;
      setItems(res.data?.data?.data ?? []);
      setTotal(res.data?.data?.total ?? 0);
    } catch (err: any) {
      if (requestId !== requestRef.current) return;
      if (err?.response?.status === 404) { setRetirada(true); return; }
      const erro = err?.response?.data?.error;
      setError((typeof erro === 'string' ? erro : erro?.message) || 'Verifique sua conexão e tente novamente.');
    } finally {
      if (requestId === requestRef.current) setLoading(false);
    }
  }, [buId, perm.canRead, page, debouncedSearch, filterCliente, filterStatus, filterEstado]);

  useEffect(() => { loadClientes(); }, [loadClientes]);

  // Filtro alterado → volta à página 1 antes de consultar (evita consulta dupla).
  const filterKey = JSON.stringify([buId, debouncedSearch, filterCliente, filterStatus, filterEstado]);
  const lastFilterKey = useRef(filterKey);
  useEffect(() => {
    if (lastFilterKey.current !== filterKey) {
      lastFilterKey.current = filterKey;
      if (page !== 1) { setPage(1); return; }
    }
    loadItems();
  }, [filterKey, page, loadItems]);

  // "Mais filtros": Cliente e Estado (a busca e o Status ficam à vista).
  const moreCount = [filterCliente, filterEstado].filter(Boolean).length;
  const hasFilters = !!(search || filterStatus || moreCount > 0);
  const clearFilters = () => {
    setSearch(''); setFilterCliente(''); setFilterStatus(''); setFilterEstado('');
  };

  // ── CRUD ────────────────────────────────────────────────────────────────

  const openCreate = () => {
    setEditingId(null);
    form.reset(emptyForm);
    setDrawerOpen(true);
  };

  const openEdit = (item: Localidade) => {
    setEditingId(item.id);
    recordVersion.clear();
    Promise.resolve().then(() => api.get(`/v1/localidades/${item.id}`)).then(res => recordVersion.remember(res?.data?.data)).catch(() => undefined);
    form.reset({
      cliente_id: String(item.cliente_id),
      nome: item.nome,
      codigo_localidade: item.codigo_localidade ?? '',
      tipo_localidade: item.tipo_localidade,
      cnpj_unidade: item.cnpj_unidade ? maskCNPJ(item.cnpj_unidade) : '',
      endereco: item.endereco ?? '', numero: item.numero ?? '',
      complemento: item.complemento ?? '', bairro: item.bairro ?? '',
      cep: item.cep ? maskCEP(item.cep) : '',
      cidade: item.cidade ?? '', estado: item.estado ?? '',
      responsavel_nome: item.responsavel_nome ?? '',
      responsavel_telefone: item.responsavel_telefone ? maskPhone(item.responsavel_telefone) : '',
      responsavel_email: item.responsavel_email ?? '',
      status: item.status,
    });
    setDrawerOpen(true);
  };

  const handleSave = async (values: FormValues) => {
    const payload = {
      cliente_id: Number(values.cliente_id),
      codigo_localidade: values.codigo_localidade.trim() || null,
      nome: values.nome.trim(),
      tipo_localidade: values.tipo_localidade,
      cnpj_unidade: rawCNPJ(values.cnpj_unidade) || null,
      endereco: values.endereco.trim() || null,
      numero: values.numero.trim() || null,
      complemento: values.complemento.trim() || null,
      bairro: values.bairro.trim() || null,
      cidade: values.cidade.trim() || null,
      estado: values.estado.toUpperCase() || null,
      cep: values.cep.replace(/\D/g, '') || null,
      responsavel_nome: values.responsavel_nome.trim() || null,
      responsavel_email: values.responsavel_email.trim() || null,
      responsavel_telefone: values.responsavel_telefone.replace(/\D/g, '') || null,
      status: values.status,
    };
    try {
      if (editingId) {
        await api.put(`/v1/localidades/${editingId}`, { ...payload, ...recordVersion.payload() });
        notify.success('Localidade atualizada com sucesso.');
      } else {
        await api.post('/v1/localidades', payload);
        notify.success('Localidade criada com sucesso.');
      }
      setDrawerOpen(false);
      loadItems();
    } catch (err: any) {
      const apiError = applyApiErrors(form, err, 'Erro ao salvar localidade.');
      if (editingId) {
        const id = editingId;
        offerReloadOnConflict(apiError, () => void api.get(`/v1/localidades/${id}`).then(res => openEdit(res.data?.data as Localidade)));
      }
    }
  };

  const handleDelete = async () => {
    if (!deleteTarget) return;
    try {
      await api.delete(`/v1/localidades/${deleteTarget.id}`);
      notify.success('Localidade excluída.');
      setDeleteTarget(null);
      loadItems();
    } catch (err: any) {
      notify.error(err?.response?.data?.error || 'Erro ao excluir localidade.');
      setDeleteTarget(null);
    }
  };

  const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE));
  const clienteOptions = clientes.map(c => ({ value: String(c.id), label: c.razao_social }));
  const showActions = perm.canUpdate || perm.canDelete;

  const columns: DataTableColumn<Localidade>[] = [
    {
      id: 'nome',
      header: 'Nome / código',
      cell: item => (
        <div className="min-w-0">
          <p className="font-semibold text-slate-900">{item.nome}</p>
          {item.codigo_localidade && <p className="font-mono text-xs text-slate-600">{item.codigo_localidade}</p>}
        </div>
      ),
    },
    {
      id: 'cliente',
      header: 'Cliente',
      cell: item => <span className="block max-w-[14rem] truncate text-slate-700" title={item.cliente_nome}>{item.cliente_nome}</span>,
    },
    { id: 'tipo', header: 'Tipo', cell: item => <span className="text-slate-700">{enumLabel(TIPO_LOCALIDADE_LABELS, item.tipo_localidade)}</span> },
    {
      id: 'cidade',
      header: 'Cidade / estado',
      cell: item => (
        <span className="text-slate-700">
          {item.cidade && item.estado ? `${item.cidade} / ${item.estado}` : item.cidade || item.estado || '—'}
        </span>
      ),
    },
    { id: 'responsavel', header: 'Responsável', cell: item => <span className="text-slate-700">{item.responsavel_nome || '—'}</span> },
    { id: 'status', header: 'Status', cell: item => <StatusBadge domain="cadastro" status={item.status} /> },
  ];
  if (showActions) {
    columns.push({
      id: 'acoes',
      header: 'Ações',
      actions: true,
      cell: item => (
        <>
          {perm.canUpdate && (
            <IconButton label={`Editar localidade ${item.nome}`} icon={<Pencil />} onClick={() => openEdit(item)} />
          )}
          {perm.canDelete && (
            <IconButton
              label={`Excluir localidade ${item.nome}`}
              icon={<Trash2 />}
              className="ml-2"
              onClick={() => setDeleteTarget(item)}
            />
          )}
        </>
      ),
    });
  }

  const header = (
    <PageHeader
      title="Localidades"
      description="Unidades físicas dos clientes da unidade de negócio (BU) ativa."
      meta={<FavoritePageButton moduleName="localidades" favoriteKey="localidades" label="Localidades" route="/localidades" icon="map-pin" />}
      actions={perm.canCreate && buId ? (
        <Button leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={openCreate}>Nova localidade</Button>
      ) : undefined}
    />
  );

  if (!buId) {
    return (
      <div className="space-y-5">
        {header}
        <EmptyState
          title="Nenhuma unidade de negócio (BU) ativa"
          description="Selecione uma BU no menu superior para acessar as localidades."
        />
      </div>
    );
  }

  // ── RENDER ──────────────────────────────────────────────────────────────

  return (
    <div className="space-y-5">
      <ConfirmDialog
        open={deleteTarget !== null}
        variant="destructive"
        title="Excluir localidade"
        confirmLabel="Excluir localidade"
        message={`A localidade "${deleteTarget?.nome ?? ''}" será excluída.`}
        description="Para apenas suspender o uso, edite a localidade e altere o status para Inativo."
        consequence="supportOnly"
        onConfirm={handleDelete}
        onCancel={() => setDeleteTarget(null)}
      />

      {header}

      {/* Filtros: busca única + Status; o resto em "Mais filtros" (padrão global de filtros). */}
      <FilterBar
        search={{
          label: 'Buscar localidades',
          value: search,
          onChange: setSearch,
          placeholder: 'Nome, código, Código de Terceiros, cidade, bairro ou cliente...',
        }}
        primary={(
          <Field label="Status">
            <Select
              value={filterStatus}
              onChange={e => setFilterStatus(e.target.value)}
              placeholder="Todos os status"
              options={STATUS_OPTIONS}
            />
          </Field>
        )}
        moreCount={moreCount}
        hasFilters={hasFilters}
        onClear={clearFilters}
      >
        <Field label="Cliente">
          <SearchableSelect
            options={clienteOptions}
            value={filterCliente}
            onChange={setFilterCliente}
            placeholder="Todos os clientes"
            emptyLabel="Todos os clientes"
          />
        </Field>
        <Field label="Estado (UF)">
          <SearchableSelect
            value={filterEstado}
            onChange={setFilterEstado}
            options={ESTADO_OPTIONS}
            placeholder="Todos os estados"
            emptyLabel="Todos os estados"
          />
        </Field>
      </FilterBar>

      {/* Lista */}
      {retirada ? (
        <div className="rounded-xl border border-slate-200 bg-white">
          <EmptyState
            icon={<MapPin className="h-6 w-6" />}
            title="As Localidades foram convertidas em Clientes (lojas)."
            description="A conversão das Localidades já foi executada: as lojas estão em Clientes e as ligações com Projetos e Contratos, em Vínculos de Clientes."
          />
        </div>
      ) : error ? (
        <div className="rounded-xl border border-slate-200 bg-white">
          <ErrorState title="Não foi possível carregar localidades." description={error} onRetry={loadItems} retrying={loading} />
        </div>
      ) : (
        <DataTable
          caption="Lista de localidades"
          tableKey="localidades"
          data={items}
          columns={columns}
          getRowId={item => String(item.id)}
          onRowClick={perm.canUpdate ? openEdit : undefined}
          rowLabel={item => `Editar localidade ${item.nome}`}
          loading={loading && items.length === 0}
          busy={loading && items.length > 0}
          emptyState={
            <EmptyState
              icon={<MapPin className="h-6 w-6" />}
              title="Nenhuma localidade encontrada."
              description={hasFilters
                ? 'Tente ajustar ou limpar os filtros.'
                : perm.canCreate ? 'Use "Nova localidade" para cadastrar a primeira.' : undefined}
              action={hasFilters ? <Button variant="secondary" onClick={clearFilters}>Limpar filtros</Button> : undefined}
            />
          }
        />
      )}

      {/* Uma página só: o Pagination não aparece, então a contagem fica aqui. */}
      {!error && total > 0 && totalPages <= 1 && total <= PAGE_SIZE && (
        <p data-testid="pagination-info" role="status" className="text-xs text-slate-600">
          {pluralize(total, 'localidade', 'localidades')}
        </p>
      )}
      <Pagination
        page={page}
        totalPages={totalPages}
        total={total}
        pageSize={PAGE_SIZE}
        onPageChange={setPage}
        showGoTo
        itemLabel={{ singular: 'localidade', plural: 'localidades' }}
        className="mt-2"
      />

      {/* Drawer de criação/edição */}
      <AppDrawer
        open={drawerOpen}
        onClose={() => setDrawerOpen(false)}
        title={editingId ? 'Editar localidade' : 'Nova localidade'}
        description="Unidade física do cliente"
        size="xl"
        isDirty={form.formState.isDirty}
        footer={
          <>
            <DialogCancelButton />
            <Button type="submit" form="form-localidade" loading={form.formState.isSubmitting} loadingText="Salvando...">
              Salvar
            </Button>
          </>
        }
      >
        <Form form={form} onSubmit={handleSave} id="form-localidade" className="space-y-4">
          <FormErrorSummary />
          <FormRootError />

          <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
            <FormField name="cliente_id" label="Cliente" required className="md:col-span-2">
              {f => (
                <SearchableSelect
                  portal
                  ref={f.ref}
                  value={f.value}
                  onChange={f.onChange}
                  onBlur={f.onBlur}
                  options={clienteOptions}
                  placeholder="Selecione o cliente"
                  clearable={false}
                  noResultsText="Nenhum cliente encontrado"
                  disabled={!!editingId}
                />
              )}
            </FormField>

            <FormField name="nome" label="Nome" required>
              {f => <Input {...f} placeholder="Ex.: Filial São Paulo" />}
            </FormField>

            <FormField name="codigo_localidade" label="Código da localidade">
              {f => <Input {...f} placeholder="Ex.: SP-001" />}
            </FormField>

            <FormField name="tipo_localidade" label="Tipo">
              {f => <Select {...f} options={TIPO_OPTIONS} />}
            </FormField>

            <FormField name="cnpj_unidade" label="CNPJ da unidade">
              {f => (
                <Input
                  {...f}
                  onChange={e => f.onChange(maskCNPJ(e.target.value))}
                  placeholder="Ex.: 12.345.678/0001-95"
                  maxLength={18}
                  autoCapitalize="characters"
                  spellCheck={false}
                />
              )}
            </FormField>

            <FormField name="endereco" label="Endereço" className="md:col-span-2">
              {f => <Input {...f} placeholder="Rua / Av. / Praça" />}
            </FormField>

            <FormField name="numero" label="Número">
              {f => <Input {...f} placeholder="123" />}
            </FormField>

            <FormField name="complemento" label="Complemento">
              {f => <Input {...f} placeholder="Andar, sala..." />}
            </FormField>

            <FormField name="bairro" label="Bairro">
              {f => <Input {...f} />}
            </FormField>

            <FormField name="cep" label="CEP">
              {f => (
                <Input
                  {...f}
                  onChange={e => f.onChange(maskCEP(e.target.value))}
                  placeholder="00000-000"
                  maxLength={9}
                  inputMode="numeric"
                />
              )}
            </FormField>

            <FormField name="cidade" label="Cidade">
              {f => <Input {...f} />}
            </FormField>

            <FormField name="estado" label="Estado (UF)">
              {f => (
                <SearchableSelect
                  portal
                  ref={f.ref}
                  value={f.value}
                  onChange={f.onChange}
                  onBlur={f.onBlur}
                  options={ESTADO_OPTIONS}
                  placeholder="Selecione o estado"
                />
              )}
            </FormField>

            <div className="border-t border-slate-200 pt-3 md:col-span-2">
              <h3 className="text-sm font-semibold text-slate-800">Responsável</h3>
            </div>

            <FormField name="responsavel_nome" label="Nome do responsável">
              {f => <Input {...f} />}
            </FormField>

            <FormField name="responsavel_telefone" label="Telefone">
              {f => (
                <Input
                  {...f}
                  onChange={e => f.onChange(maskPhone(e.target.value))}
                  placeholder="(11) 99999-9999"
                  maxLength={16}
                  inputMode="tel"
                />
              )}
            </FormField>

            <FormField name="responsavel_email" label="E-mail">
              {f => <Input {...f} type="email" placeholder="responsavel@empresa.com" />}
            </FormField>

            <FormField name="status" label="Status">
              {f => <Select {...f} options={STATUS_OPTIONS} />}
            </FormField>
          </div>
        </Form>
        {editingId && (
          <HistorySection
            resource="localidades"
            recordId={editingId}
            fieldLabels={HISTORY_FIELD_LABELS.localidades}
            formatValue={historyFormatter('localidades')}
          />
        )}
      </AppDrawer>
    </div>
  );
};
