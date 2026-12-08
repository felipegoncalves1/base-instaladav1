import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Ban, Building2, Pencil, Plus, RotateCcw, Search } from 'lucide-react';
import { z } from 'zod';
import { useAuth } from '../context/AuthContext';
import { FavoritePageButton } from '../components/FavoritePageButton';
import { AppDrawer } from '../components/AppDrawer';
import { AppModal } from '../components/AppModal';
import { SearchableSelect } from '../components/SearchableSelect';
import {
  Button,
  DataTable,
  DialogCancelButton,
  EmptyState,
  ErrorState,
  Field,
  Form,
  FormAlert,
  FormErrorSummary,
  FormField,
  FormRootError,
  IconButton,
  Input,
  PageHeader,
  Pagination,
  Select,
  StatusBadge,
  Textarea,
  notify,
  useZodForm,
  type DataTableColumn,
  applyApiErrors,
} from '../components/ui';
import { filiaisService, type Filial, type FilialPayload, type FilialUsoCiclo } from '../services/filiaisService';
import { formatCNPJ, pluralize } from '../utils/format';
import { isCNPJFormat, maskCNPJ, normalizeCNPJ } from '../utils/masks';
import { statusLabel, statusOptions } from '../utils/statusRegistry';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { HistorySection } from '../components/HistoryTimeline';
import { HISTORY_FIELD_LABELS, historyFormatter } from '../components/historyLabels';
import { offerReloadOnConflict, useRecordVersion } from '../hooks/useRecordVersion';

// ─── Filiais (bloco B02 — FIL-01) ─────────────────────────────────────────────
// Cadastro no modelo do Novo OE: Código da Filial no ERP (único na empresa, sem
// diferenciar maiúsculas, inclusive entre inativas), Descrição e os campos
// fiscais. A situação muda só por "Inativar" (permissão excluir) e "Reativar"
// (permissão alterar), com justificativa; não há exclusão.

function useModulePermission(mod: string) {
  const { permissions } = useAuth();
  const p = (Array.isArray(permissions) ? permissions : []).find(x => x.module_name === mod);
  return { canRead: !!p?.can_read, canCreate: !!p?.can_create, canUpdate: !!p?.can_update, canDelete: !!p?.can_delete };
}

const ESTADOS_BR = ['AC','AL','AP','AM','BA','CE','DF','ES','GO','MA','MT','MS','MG','PA','PB','PR','PE','PI','RJ','RN','RS','RO','RR','SC','SP','SE','TO'];
const ESTADO_OPTIONS = ESTADOS_BR.map(uf => ({ value: uf, label: uf }));
const STATUS_OPTIONS = statusOptions('filial', ['ATIVO', 'INATIVO']);
const PAGE_SIZE = 15;

const obrigatorio = (campo: string) => `O campo ${campo} é obrigatório.`;
const maximo = (campo: string, n: number) => `O campo ${campo} permite no máximo ${n} caracteres.`;

const filialSchema = z.object({
  codigo: z.string().trim().min(1, obrigatorio('Código da Filial no ERP')).max(30, maximo('Código da Filial no ERP', 30)),
  nome: z.string().trim().min(1, obrigatorio('Descrição')).max(120, maximo('Descrição', 120)),
  codigo_terceiros: z.string().trim().max(100, maximo('Código de Terceiros', 100)),
  cnpj: z.string().refine(v => !normalizeCNPJ(v) || isCNPJFormat(v), 'O CNPJ informado é inválido.'),
  inscricao_estadual: z.string().trim().max(50, maximo('Inscrição Estadual', 50)),
  cidade: z.string().trim().max(100, maximo('Cidade', 100)),
  estado: z.string().refine(v => !v || ESTADOS_BR.includes(v), 'O campo UF deve ser uma unidade federativa válida.'),
});

type FormValues = z.input<typeof filialSchema>;

const emptyForm: FormValues = {
  codigo: '', codigo_terceiros: '', nome: '', cnpj: '', inscricao_estadual: '', cidade: '', estado: '',
};

type SituacaoAcao = 'inativar' | 'reativar';

export const Filiais: React.FC = () => {
  const { activeBU } = useAuth();
  const perm = useModulePermission('filiais');

  const [items, setItems]   = useState<Filial[]>([]);
  const [total, setTotal]   = useState(0);
  const [page, setPage]     = useState(1);
  const [loading, setLoading] = useState(false);
  const [error, setError]   = useState<string | null>(null);

  // Filtros (busca aplicada sozinha, com debounce — UX-031)
  const [search, setSearch]             = useState('');
  const [filterStatus, setFilterStatus] = useState('');
  const [filterEstado, setFilterEstado] = useState('');
  const debouncedSearch = useDebouncedValue(search.trim());

  // Formulário
  const [drawerOpen, setDrawerOpen] = useState(false);
  const [editing, setEditing]       = useState<Filial | null>(null);
  const [historyKey, setHistoryKey] = useState(0);
  const recordVersion = useRecordVersion();
  const form = useZodForm(filialSchema, { defaultValues: emptyForm });

  // Inativação e reativação
  const [situacao, setSituacao] = useState<{ filial: Filial; acao: SituacaoAcao } | null>(null);

  const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE));
  const requestRef = useRef(0);

  const load = useCallback(async () => {
    if (!activeBU) return;
    const requestId = ++requestRef.current;
    setLoading(true);
    setError(null);
    try {
      const res = await filiaisService.list({
        page, pageSize: PAGE_SIZE, search: debouncedSearch || undefined,
        status: filterStatus || undefined, estado: filterEstado || undefined,
      });
      if (requestId !== requestRef.current) return;
      setItems(res.data.data.data);
      setTotal(res.data.data.total);
    } catch (err: any) {
      if (requestId !== requestRef.current) return;
      setError(err?.response?.data?.error || 'Verifique sua conexão e tente novamente.');
    } finally {
      if (requestId === requestRef.current) setLoading(false);
    }
  }, [activeBU, page, debouncedSearch, filterStatus, filterEstado]);

  // Filtro alterado → volta à página 1 antes de consultar (evita consulta dupla).
  const filterKey = JSON.stringify([activeBU?.business_unit_id, debouncedSearch, filterStatus, filterEstado]);
  const lastFilterKey = useRef(filterKey);
  useEffect(() => {
    if (lastFilterKey.current !== filterKey) {
      lastFilterKey.current = filterKey;
      if (page !== 1) { setPage(1); return; }
    }
    load();
  }, [filterKey, page, load]);

  const hasFilters = !!(search || filterStatus || filterEstado);
  const clearFilters = () => { setSearch(''); setFilterStatus(''); setFilterEstado(''); };

  const openCreate = () => {
    setEditing(null);
    form.reset(emptyForm);
    setDrawerOpen(true);
  };

  const openEdit = (item: Filial) => {
    setEditing(item);
    recordVersion.remember(item);
    form.reset({
      codigo: item.codigo, nome: item.nome,
      codigo_terceiros: item.codigo_terceiros ?? '',
      cnpj: item.cnpj ? maskCNPJ(item.cnpj) : '',
      inscricao_estadual: item.inscricao_estadual ?? '',
      cidade: item.cidade ?? '',
      estado: item.estado ?? '',
    });
    setDrawerOpen(true);
  };

  const handleSave = async (values: FormValues) => {
    const payload: FilialPayload = {
      codigo: values.codigo.trim(),
      nome: values.nome.trim(),
      codigo_terceiros: values.codigo_terceiros.trim() || null,
      cnpj: normalizeCNPJ(values.cnpj) || null,
      inscricao_estadual: values.inscricao_estadual.trim() || null,
      cidade: values.cidade.trim() || null,
      estado: values.estado || null,
    };
    try {
      if (editing) {
        await filiaisService.update(editing.id, { ...payload, ...recordVersion.payload() });
        notify.success('Filial atualizada com sucesso.');
      } else {
        await filiaisService.create(payload);
        notify.success('Filial criada com sucesso.');
      }
      setDrawerOpen(false);
      if (page !== 1) setPage(1); else load();
    } catch (err: any) {
      const apiError = applyApiErrors(form, err, 'Erro ao salvar filial.');
      if (editing) {
        const id = editing.id;
        offerReloadOnConflict(apiError, () => void filiaisService.getById(id).then(res => openEdit(res.data?.data as Filial)));
      }
    }
  };

  const afterSituacao = (filial: Filial) => {
    setSituacao(null);
    if (editing && editing.id === filial.id) {
      setEditing(filial);
      recordVersion.remember(filial);
      setHistoryKey(k => k + 1);
    }
    load();
  };

  const canInativar = (item: Filial) => perm.canDelete && item.status === 'ATIVO';
  const canReativar = (item: Filial) => perm.canUpdate && item.status === 'INATIVO';
  const showActions = perm.canUpdate || perm.canDelete;

  const columns: DataTableColumn<Filial>[] = [
    { id: 'codigo', header: 'Código da Filial no ERP', cell: item => <span className="font-mono font-semibold text-slate-900">{item.codigo}</span> },
    { id: 'nome', header: 'Descrição', cell: item => <span className="font-medium text-slate-900">{item.nome}</span> },
    { id: 'cnpj', header: 'CNPJ', cell: item => <span className="whitespace-nowrap tabular-nums text-slate-700">{formatCNPJ(item.cnpj)}</span> },
    {
      id: 'cidade',
      header: 'Cidade/UF',
      cell: item => <span className="text-slate-700">{item.cidade ? `${item.cidade}${item.estado ? `/${item.estado}` : ''}` : '—'}</span>,
    },
    { id: 'terceiros', header: 'Código de Terceiros', cell: item => <span className="text-slate-700">{item.codigo_terceiros ?? '—'}</span> },
    { id: 'status', header: 'Situação', cell: item => <StatusBadge domain="filial" status={item.status} /> },
  ];
  if (showActions) {
    columns.push({
      id: 'acoes',
      header: 'Ações',
      actions: true,
      cell: item => (
        <>
          {perm.canUpdate && (
            <IconButton label={`Editar filial ${item.nome}`} icon={<Pencil />} onClick={() => openEdit(item)} />
          )}
          {canInativar(item) && (
            <IconButton
              label={`Inativar filial ${item.nome}`}
              icon={<Ban />}
              className="ml-2"
              onClick={() => setSituacao({ filial: item, acao: 'inativar' })}
            />
          )}
          {canReativar(item) && (
            <IconButton
              label={`Reativar filial ${item.nome}`}
              icon={<RotateCcw />}
              className="ml-2"
              onClick={() => setSituacao({ filial: item, acao: 'reativar' })}
            />
          )}
        </>
      ),
    });
  }

  const header = (
    <PageHeader
      title="Filiais"
      description="Cadastro de filiais da empresa pelo código da filial no ERP, com os dados fiscais usados nas NFs dos ciclos."
      meta={<FavoritePageButton moduleName="filiais" favoriteKey="filiais" label="Filiais" route="/cadastros/filiais" icon="building-2" />}
      actions={perm.canCreate && activeBU ? (
        <Button leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={openCreate}>Nova filial</Button>
      ) : undefined}
    />
  );

  if (!activeBU) {
    return (
      <div className="space-y-5">
        {header}
        <EmptyState
          title="Nenhuma empresa ativa"
          description="Selecione a empresa no menu superior para acessar as filiais."
        />
      </div>
    );
  }

  return (
    <div className="space-y-5">
      {header}

      {/* Filtros */}
      <div className="grid grid-cols-1 items-end gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <Field label="Buscar filiais" hideLabel className="sm:col-span-2">
          {p => (
            <div className="relative">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-500" aria-hidden="true" />
              <Input
                {...p}
                type="search"
                value={search}
                onChange={e => setSearch(e.target.value)}
                placeholder="Código, descrição, CNPJ, cidade..."
                className="pl-9"
              />
            </div>
          )}
        </Field>
        <Field label="Situação">
          <Select
            value={filterStatus}
            onChange={e => setFilterStatus(e.target.value)}
            placeholder="Todas as situações"
            options={STATUS_OPTIONS}
          />
        </Field>
        <Field label="UF">
          <SearchableSelect
            value={filterEstado}
            onChange={setFilterEstado}
            options={ESTADO_OPTIONS}
            placeholder="Todas as UFs"
            emptyLabel="Todas as UFs"
          />
        </Field>
      </div>

      {/* Lista */}
      {error ? (
        <div className="rounded-xl border border-slate-200 bg-white">
          <ErrorState title="Não foi possível carregar filiais." description={error} onRetry={load} retrying={loading} />
        </div>
      ) : (
        <DataTable
          caption="Lista de filiais"
          tableKey="filiais"
          data={items}
          columns={columns}
          getRowId={item => String(item.id)}
          onRowClick={perm.canUpdate ? openEdit : undefined}
          rowLabel={item => `Editar filial ${item.nome}`}
          loading={loading && items.length === 0}
          busy={loading && items.length > 0}
          emptyState={
            <EmptyState
              icon={<Building2 className="h-6 w-6" />}
              title="Nenhuma filial encontrada."
              description={hasFilters ? 'Tente ajustar ou limpar os filtros.' : undefined}
              action={hasFilters ? <Button variant="secondary" onClick={clearFilters}>Limpar filtros</Button> : undefined}
            />
          }
        />
      )}

      {/* Uma página só: o Pagination não aparece, então a contagem fica aqui. */}
      {!error && total > 0 && totalPages <= 1 && total <= PAGE_SIZE && (
        <p data-testid="pagination-info" role="status" className="text-xs text-slate-600">
          {pluralize(total, 'filial', 'filiais')}
        </p>
      )}
      <Pagination
        page={page}
        totalPages={totalPages}
        total={total}
        pageSize={PAGE_SIZE}
        onPageChange={setPage}
        showGoTo
        itemLabel={{ singular: 'filial', plural: 'filiais' }}
      />

      {/* Drawer de criação/edição (sem o campo Situação: muda só por Inativar/Reativar) */}
      <AppDrawer
        open={drawerOpen}
        onClose={() => setDrawerOpen(false)}
        title={editing ? 'Editar filial' : 'Nova filial'}
        description={editing ? `Situação: ${statusLabel('filial', editing.status)}` : 'A filial é cadastrada como Ativa na empresa ativa.'}
        size="md"
        isDirty={form.formState.isDirty}
        footer={
          <>
            <DialogCancelButton />
            <Button type="submit" form="form-filial" loading={form.formState.isSubmitting} loadingText="Salvando...">
              {editing ? 'Salvar alterações' : 'Criar filial'}
            </Button>
          </>
        }
      >
        <Form form={form} onSubmit={handleSave} id="form-filial" className="flex flex-col gap-4">
          <FormErrorSummary />
          <FormRootError />

          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <FormField name="codigo" label="Código da Filial no ERP" required>
              {f => <Input {...f} maxLength={30} placeholder="Ex.: SP01" />}
            </FormField>
            <FormField name="codigo_terceiros" label="Código de Terceiros">
              {f => <Input {...f} maxLength={100} placeholder="Código no sistema legado" />}
            </FormField>
          </div>

          <FormField name="nome" label="Descrição" required>
            {f => <Input {...f} maxLength={120} placeholder="Descrição da filial" />}
          </FormField>

          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <FormField name="cnpj" label="CNPJ" description="Aceita o formato alfanumérico (letras nas 12 primeiras posições).">
              {f => (
                <Input
                  {...f}
                  onChange={e => f.onChange(maskCNPJ(e.target.value))}
                  maxLength={18}
                  autoCapitalize="characters"
                  spellCheck={false}
                  placeholder="00.000.000/0000-00"
                />
              )}
            </FormField>
            <FormField name="inscricao_estadual" label="Inscrição Estadual">
              {f => <Input {...f} maxLength={50} />}
            </FormField>
          </div>

          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <FormField name="cidade" label="Cidade">
              {f => <Input {...f} maxLength={100} />}
            </FormField>
            <FormField name="estado" label="UF">
              {f => (
                <SearchableSelect
                  portal
                  ref={f.ref}
                  value={f.value}
                  onChange={f.onChange}
                  onBlur={f.onBlur}
                  options={ESTADO_OPTIONS}
                  placeholder="Selecione a UF"
                />
              )}
            </FormField>
          </div>
        </Form>
        {editing && (canInativar(editing) || canReativar(editing)) && (
          <div className="mt-4 flex flex-wrap gap-2 border-t border-slate-200 pt-4">
            {canInativar(editing) && (
              <Button variant="secondary" leftIcon={<Ban className="h-4 w-4" aria-hidden="true" />}
                onClick={() => setSituacao({ filial: editing, acao: 'inativar' })}>
                Inativar filial
              </Button>
            )}
            {canReativar(editing) && (
              <Button variant="secondary" leftIcon={<RotateCcw className="h-4 w-4" aria-hidden="true" />}
                onClick={() => setSituacao({ filial: editing, acao: 'reativar' })}>
                Reativar filial
              </Button>
            )}
          </div>
        )}
        {editing && (
          <HistorySection
            key={historyKey}
            resource="filiais"
            recordId={editing.id}
            fieldLabels={HISTORY_FIELD_LABELS.filiais}
            formatValue={historyFormatter('filiais')}
          />
        )}
      </AppDrawer>

      {situacao && (
        <FilialSituacaoModal
          filial={situacao.filial}
          acao={situacao.acao}
          onClose={() => setSituacao(null)}
          onChanged={afterSituacao}
        />
      )}
    </div>
  );
};

// ─── Inativar / Reativar (com confirmação e justificativa) ────────────────────

const situacaoSchema = z.object({
  justificativa: z.string().trim().min(1, 'Informe a justificativa.').max(1000, maximo('Justificativa', 1000)),
});

const USO_LABEL: Record<FilialUsoCiclo['uso'], string> = {
  NF_ENVIO: 'filial de saída da NF de Envio',
  NF_DEVOLUCAO: 'filial de entrada da NF de devolução',
  NF_ENVIO_E_DEVOLUCAO: 'NF de Envio e NF de devolução',
};

export const FilialSituacaoModal: React.FC<{
  filial: Filial;
  acao: SituacaoAcao;
  onClose: () => void;
  onChanged: (filial: Filial) => void;
}> = ({ filial, acao, onClose, onChanged }) => {
  const form = useZodForm(situacaoSchema, { defaultValues: { justificativa: '' } });
  const [ciclos, setCiclos] = useState<FilialUsoCiclo[]>([]);
  const [maisCiclos, setMaisCiclos] = useState(0);
  const titulo = acao === 'inativar' ? 'Inativar filial' : 'Reativar filial';

  const onSubmit = async (values: z.output<typeof situacaoSchema>) => {
    setCiclos([]);
    setMaisCiclos(0);
    try {
      const call = acao === 'inativar' ? filiaisService.inativar : filiaisService.reativar;
      const res = await call(filial.id, values.justificativa.trim(), filial.version);
      notify.success(acao === 'inativar' ? 'Filial inativada com sucesso.' : 'Filial reativada com sucesso.');
      onChanged(res.data.data);
    } catch (err) {
      const apiError = applyApiErrors(form, err, acao === 'inativar' ? 'Erro ao inativar a filial.' : 'Erro ao reativar a filial.');
      if (apiError.code === 'FILIAL_EM_USO') {
        const details = apiError.details as Array<Record<string, any>>;
        setCiclos(details.filter(d => d?.code === 'CICLO_NAO_ENCERRADO') as FilialUsoCiclo[]);
        setMaisCiclos(Number(details.find(d => d?.code === 'MAIS_CICLOS')?.quantidade ?? 0));
      }
    }
  };

  return (
    <AppModal
      open
      onClose={onClose}
      title={titulo}
      description={`${filial.codigo} - ${filial.nome}`}
      isDirty={form.formState.isDirty}
      footer={
        <>
          <DialogCancelButton />
          <Button
            type="submit"
            form="form-situacao-filial"
            variant={acao === 'inativar' ? 'danger' : 'primary'}
            loading={form.formState.isSubmitting}
            loadingText="Salvando..."
          >
            {titulo}
          </Button>
        </>
      }
    >
      <Form form={form} onSubmit={onSubmit} id="form-situacao-filial" className="flex flex-col gap-4">
        <FormRootError />
        {ciclos.length > 0 && (
          <div data-testid="filial-ciclos-em-uso">
            <p className="text-sm font-medium text-slate-800">Ciclos não encerrados que usam a filial:</p>
            <ul className="mt-1 list-disc space-y-0.5 pl-5 text-sm text-slate-700">
              {ciclos.map(c => (
                <li key={c.ciclo_id}>
                  <span className="font-mono">{c.ciclo_codigo}</span> — {statusLabel('ciclo', c.status)} ({USO_LABEL[c.uso] ?? c.uso})
                </li>
              ))}
            </ul>
            {maisCiclos > 0 && <p className="mt-1 text-xs text-slate-600">e mais {pluralize(maisCiclos, 'ciclo', 'ciclos')}.</p>}
          </div>
        )}
        {acao === 'inativar' ? (
          <FormAlert tone="warning">
            A filial inativa deixa de aparecer nas opções das NFs dos ciclos, mas continua nos ciclos em que já está gravada.
          </FormAlert>
        ) : (
          <p className="text-sm text-slate-700">A filial volta a aparecer nas opções das NFs dos ciclos.</p>
        )}
        <FormField name="justificativa" label="Justificativa" required>
          {f => <Textarea {...f} rows={3} maxLength={1000} placeholder="Motivo da mudança de situação" />}
        </FormField>
      </Form>
    </AppModal>
  );
};
