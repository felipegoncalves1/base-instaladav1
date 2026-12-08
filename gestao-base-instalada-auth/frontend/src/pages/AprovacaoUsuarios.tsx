import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { CheckCircle, Eye, RefreshCw, Search, ShieldAlert } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { approvalService } from '../services/approvalService';
import { ApprovalUserDrawer } from '../components/ApprovalUserDrawer';
import {
  Badge,
  Button,
  DataTable,
  EmptyState,
  ErrorState,
  Field,
  Input,
  PageHeader,
  Select,
  StatusBadge,
  notify,
  type DataTableColumn,
} from '../components/ui';
import { AUTH_TYPE_OPTIONS, authTypeLabel } from '../utils/enumLabels';
import { filterBySearch } from '../utils/search';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { formatDateTime, pluralize } from '../utils/format';

// ─── Types ────────────────────────────────────────────────────────────────────

interface PendingUser {
  id: number;
  name: string;
  email: string;
  login: string;
  auth_type: string;
  status: string;
  registered_at: string;
  request_id: number | null;
  request_status: string | null;
}

const PAGE_TITLE = 'Aprovação de Usuários';

// ─── Main component ───────────────────────────────────────────────────────────

export const AprovacaoUsuarios: React.FC = () => {
  const { permissions } = useAuth();
  const [searchParams, setSearchParams] = useSearchParams();

  const canRead   = permissions.some(p => p.module_name === 'aprovacao_usuarios' && p.can_read);
  const canUpdate = permissions.some(p => p.module_name === 'aprovacao_usuarios' && p.can_update);

  const [users, setUsers]       = useState<PendingUser[]>([]);
  const [loading, setLoading]   = useState(false);
  const [error, setError]       = useState<string | null>(null);
  const [search, setSearch]     = useState('');
  const [filterAuth, setFilterAuth] = useState('');
  const debouncedSearch = useDebouncedValue(search);
  const requestRef = useRef(0);

  const [drawerUserId, setDrawerUserId] = useState<number | null>(null);

  // ── Load pending users ────────────────────────────────────────────────────

  const load = useCallback(async () => {
    if (!canRead) return;
    const requestId = ++requestRef.current;
    setLoading(true);
    setError(null);
    try {
      const res = await approvalService.listPending();
      if (requestId !== requestRef.current) return;
      setUsers(res.data?.data ?? []);
    } catch (err: any) {
      if (requestId !== requestRef.current) return;
      setError(err.response?.data?.error || 'Verifique sua conexão e tente novamente.');
    } finally {
      if (requestId === requestRef.current) setLoading(false);
    }
  }, [canRead]);

  useEffect(() => { load(); }, [load]);

  // ── Auto-open from URL requestId ─────────────────────────────────────────

  useEffect(() => {
    const requestId = searchParams.get('requestId');
    if (!requestId || !canRead) return;

    const found = users.find(u => String(u.request_id) === requestId || String(u.id) === requestId);
    if (found) {
      setDrawerUserId(found.id);
    }
  }, [searchParams, users, canRead]);

  // ── Filtered list ─────────────────────────────────────────────────────────

  const filtered = useMemo(
    () => filterBySearch(users, debouncedSearch, u => [u.name, u.email, u.login])
      .filter(u => !filterAuth || u.auth_type === filterAuth),
    [users, debouncedSearch, filterAuth],
  );
  const hasFilters = !!search.trim() || !!filterAuth;

  const clearFilters = () => {
    setSearch('');
    setFilterAuth('');
  };

  const closeDrawer = () => {
    setDrawerUserId(null);
    setSearchParams({});
  };

  const columns: DataTableColumn<PendingUser>[] = [
    {
      id: 'nome',
      header: 'Nome / E-mail',
      accessor: u => u.name,
      sortable: true,
      cell: u => (
        <div className="min-w-0">
          <p className="font-medium text-slate-900">{u.name}</p>
          <p className="mt-0.5 text-xs text-slate-600">{u.email}</p>
        </div>
      ),
    },
    { id: 'login', header: 'Login', accessor: u => u.login, cell: u => <span className="font-mono text-xs text-slate-700">{u.login}</span> },
    { id: 'tipo', header: 'Tipo de login', cell: u => <Badge tone="neutral">{authTypeLabel(u.auth_type)}</Badge> },
    {
      id: 'solicitado',
      header: 'Solicitado em',
      accessor: u => u.registered_at,
      sortable: true,
      sortType: 'datetime',
      numeric: true,
      align: 'left',
      cell: u => formatDateTime(u.registered_at),
    },
    { id: 'status', header: 'Status', cell: u => <StatusBadge domain="usuario" status={u.status || 'PENDENTE'} /> },
    {
      id: 'acoes',
      header: 'Ações',
      actions: true,
      cell: u => (
        <Button
          variant="secondary"
          size="sm"
          leftIcon={<Eye className="h-4 w-4" aria-hidden="true" />}
          aria-label={canUpdate ? `Analisar cadastro de ${u.name}` : `Ver cadastro de ${u.name}`}
          onClick={() => setDrawerUserId(u.id)}
        >
          {canUpdate ? 'Analisar' : 'Ver'}
        </Button>
      ),
    },
  ];

  // ── No permission ─────────────────────────────────────────────────────────

  if (!canRead) {
    return (
      <div className="space-y-6">
        <PageHeader title={PAGE_TITLE} />
        <div className="rounded-xl border border-slate-200 bg-white">
          <EmptyState
            icon={<ShieldAlert className="h-6 w-6" />}
            title="Acesso negado"
            description="Você não tem permissão para ver as aprovações de usuários. Peça ao administrador a permissão de leitura em Aprovação de Usuários."
            action={<Button asChild variant="secondary"><Link to="/">Voltar ao início</Link></Button>}
          />
        </div>
      </div>
    );
  }

  return (
    <div className="space-y-5">
      <ApprovalUserDrawer
        userId={drawerUserId}
        canUpdate={canUpdate}
        onClose={closeDrawer}
        onApproved={() => {
          closeDrawer();
          notify.success('Usuário aprovado e acesso configurado com sucesso.');
          load();
        }}
        onRejected={() => {
          closeDrawer();
          notify.success('Cadastro rejeitado.');
          load();
        }}
      />

      <PageHeader
        title={PAGE_TITLE}
        description="Cadastros aguardando aprovação de acesso ao sistema."
        actions={
          <Button
            variant="secondary"
            leftIcon={<RefreshCw className="h-4 w-4" aria-hidden="true" />}
            onClick={load}
            loading={loading && users.length > 0}
            loadingText="Atualizando..."
          >
            Atualizar lista
          </Button>
        }
      />

      {/* Filters */}
      <div className="flex flex-col gap-3 sm:flex-row sm:items-end">
        <Field label="Buscar cadastros" hideLabel className="flex-1 sm:max-w-md">
          <div className="relative">
            <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-500" aria-hidden="true" />
            <Input
              type="search"
              value={search}
              onChange={e => setSearch(e.target.value)}
              placeholder="Buscar por nome, login ou e-mail"
              className="pl-9"
            />
          </div>
        </Field>
        <Field label="Tipo de login" hideLabel className="sm:w-56">
          <Select
            value={filterAuth}
            onChange={e => setFilterAuth(e.target.value)}
            placeholder="Todos os tipos de login"
            options={AUTH_TYPE_OPTIONS}
          />
        </Field>
      </div>

      {error ? (
        <div className="rounded-xl border border-slate-200 bg-white">
          <ErrorState
            title="Não foi possível carregar os cadastros pendentes."
            description={error}
            onRetry={load}
            retrying={loading}
          />
        </div>
      ) : (
        <DataTable
          caption="Cadastros aguardando aprovação"
          data={filtered}
          columns={columns}
          getRowId={u => String(u.id)}
          loading={loading && users.length === 0}
          busy={loading && users.length > 0}
          emptyState={
            hasFilters ? (
              <EmptyState
                title="Nenhum cadastro encontrado para os filtros aplicados."
                action={<Button variant="secondary" onClick={clearFilters}>Limpar filtros</Button>}
              />
            ) : (
              <EmptyState
                icon={<CheckCircle className="h-6 w-6" />}
                title="Nenhum cadastro pendente"
                description="Nenhum cadastro aguardando aprovação de acesso."
              />
            )
          }
        />
      )}

      {!loading && !error && (
        <p className="text-xs text-slate-600" aria-live="polite">
          {pluralize(filtered.length, 'cadastro pendente', 'cadastros pendentes')}
          {hasFilters && ` (${filtered.length === 1 ? 'filtrado' : 'filtrados'})`}
        </p>
      )}
    </div>
  );
};
