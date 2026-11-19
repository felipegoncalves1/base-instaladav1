import React, { useCallback, useEffect, useState } from 'react';
import { useSearchParams, useNavigate } from 'react-router-dom';
import {
  Users, Search, CheckCircle, Eye, Clock,
  ShieldAlert, RefreshCw, Filter
} from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import api from '../services/api';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import { ApprovalUserDrawer } from '../components/ApprovalUserDrawer';
import { Toast } from '../components/ui/Toast';
import type { ToastType } from '../components/ui/Toast';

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

// ─── Helpers ──────────────────────────────────────────────────────────────────

function fmtDate(iso: string | null | undefined): string {
  if (!iso) return '—';
  return new Date(iso).toLocaleString('pt-BR', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });
}

function authTypeBadge(type: string) {
  return type === 'ad'
    ? <span className="inline-flex px-2 py-0.5 text-[10px] font-bold rounded-full bg-blue-100 text-blue-700 border border-blue-200">AD / LDAP</span>
    : <span className="inline-flex px-2 py-0.5 text-[10px] font-bold rounded-full bg-slate-100 text-slate-600 border border-slate-200">Local</span>;
}

// ─── Main component ───────────────────────────────────────────────────────────

export const AprovacaoUsuarios: React.FC = () => {
  const { permissions } = useAuth();
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();

  const canRead   = permissions.some(p => p.module_name === 'aprovacao_usuarios' && p.can_read);
  const canUpdate = permissions.some(p => p.module_name === 'aprovacao_usuarios' && p.can_update);

  const [users, setUsers]       = useState<PendingUser[]>([]);
  const [loading, setLoading]   = useState(false);
  const [error, setError]       = useState<string | null>(null);
  const [search, setSearch]     = useState('');
  const [filterAuth, setFilterAuth] = useState('');

  const [drawerUserId, setDrawerUserId] = useState<number | null>(null);

  const [toasts, setToasts] = useState<ToastType[]>([]);
  const addToast = useCallback((type: 'success' | 'error' | 'info', message: string) => {
    const id = `${Date.now()}-${Math.random()}`;
    setToasts(prev => [...prev, { id, type, message }]);
  }, []);
  const removeToast = useCallback((id: string) => setToasts(prev => prev.filter(t => t.id !== id)), []);

  // ── Load pending users ────────────────────────────────────────────────────

  const load = useCallback(async () => {
    if (!canRead) return;
    setLoading(true);
    setError(null);
    try {
      const res = await api.get('/v1/admin/approval/pending');
      setUsers(res.data?.data ?? []);
    } catch (err: any) {
      setError(err.response?.data?.error || 'Erro ao carregar cadastros pendentes.');
    } finally {
      setLoading(false);
    }
  }, [canRead]);

  useEffect(() => { load(); }, [load]);

  // ── Auto-open from URL requestId ─────────────────────────────────────────

  useEffect(() => {
    const requestId = searchParams.get('requestId');
    if (!requestId || !canRead) return;

    // Find the user with this request_id and open drawer
    const found = users.find(u => String(u.request_id) === requestId || String(u.id) === requestId);
    if (found) {
      setDrawerUserId(found.id);
    }
  }, [searchParams, users, canRead]);

  // ── Filtered list ─────────────────────────────────────────────────────────

  const filtered = users.filter(u => {
    const q = search.toLowerCase();
    const matchSearch = !q || u.name.toLowerCase().includes(q) || u.email.toLowerCase().includes(q) || u.login.toLowerCase().includes(q);
    const matchAuth = !filterAuth || u.auth_type === filterAuth;
    return matchSearch && matchAuth;
  });

  // ── No permission ─────────────────────────────────────────────────────────

  if (!canRead) {
    return (
      <div className="flex flex-col items-center justify-center py-20 space-y-3 bg-white rounded-xl border border-border">
        <ShieldAlert className="w-10 h-10 text-danger/50" />
        <p className="text-sm font-semibold text-foreground">Acesso negado</p>
        <p className="text-xs text-muted-foreground text-center max-w-sm">
          Você não possui permissão para visualizar aprovações de usuários.
          Contate o administrador para obter a permissão <strong>aprovacao_usuarios</strong>.
        </p>
        <button onClick={() => navigate('/')} className="text-xs font-bold text-primary hover:underline">
          Voltar ao Início
        </button>
      </div>
    );
  }

  return (
    <div className="space-y-5">
      {/* Toasts */}
      <div className="fixed top-4 right-4 z-50 space-y-2 min-w-[300px]">
        {toasts.map(t => <Toast key={t.id} toast={t} onClose={removeToast} />)}
      </div>

      {/* Drawer for approval */}
      <ApprovalUserDrawer
        userId={drawerUserId}
        canUpdate={canUpdate}
        onClose={() => {
          setDrawerUserId(null);
          setSearchParams({});
        }}
        onApproved={() => {
          setDrawerUserId(null);
          setSearchParams({});
          addToast('success', 'Usuário aprovado e acesso configurado com sucesso.');
          load();
        }}
        onRejected={() => {
          setDrawerUserId(null);
          setSearchParams({});
          addToast('success', 'Solicitação rejeitada.');
          load();
        }}
      />

      {/* Header */}
      <div className="flex items-center justify-between">
        <div>
          <div className="flex items-center gap-2.5 mb-0.5">
            <Users className="w-5 h-5 text-primary" />
            <h1 className="text-xl font-bold text-foreground">Aprovação de Usuários</h1>
          </div>
          <p className="text-sm text-muted-foreground">
            Cadastros aguardando aprovação de acesso ao sistema.
          </p>
        </div>
        <button onClick={load} className="p-1.5 rounded-md text-muted-foreground hover:text-foreground hover:bg-slate-100 transition-colors" title="Atualizar">
          <RefreshCw className="w-4 h-4" />
        </button>
      </div>

      {/* Filters */}
      <div className="flex flex-col sm:flex-row gap-3">
        <div className="relative flex-1 max-w-md">
          <Search className="absolute left-3 top-1/2 -translate-y-1/2 w-4 h-4 text-muted-foreground" />
          <input
            type="text"
            value={search}
            onChange={e => setSearch(e.target.value)}
            placeholder="Buscar por nome, login ou e-mail..."
            className="w-full pl-9 pr-4 py-2.5 text-sm border border-border rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
          />
        </div>
        <div className="flex items-center gap-2">
          <Filter className="w-4 h-4 text-muted-foreground flex-shrink-0" />
          <select
            value={filterAuth}
            onChange={e => setFilterAuth(e.target.value)}
            className="px-3 py-2.5 text-sm border border-border rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 text-slate-700"
          >
            <option value="">Todos os tipos</option>
            <option value="local">Senha Local</option>
            <option value="ad">AD / LDAP</option>
          </select>
        </div>
      </div>

      {/* Table */}
      <div className="rounded-xl border border-border bg-white overflow-hidden shadow-sm">
        {loading ? (
          <SkeletonTable rows={5} columns={6} className="border-0 rounded-none shadow-none" />
        ) : error ? (
          <div className="p-8 text-center text-sm text-danger">{error}</div>
        ) : filtered.length === 0 ? (
          <div className="flex flex-col items-center justify-center py-16 space-y-3">
            <CheckCircle className="w-10 h-10 text-green-500/40" />
            <p className="text-sm font-semibold text-foreground">Nenhum cadastro pendente</p>
            <p className="text-xs text-muted-foreground">
              {search || filterAuth ? 'Nenhum resultado para os filtros aplicados.' : 'Nenhum cadastro aguardando aprovação de acesso.'}
            </p>
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead className="border-b border-border bg-slate-50">
                <tr>
                  <th className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider">Nome / E-mail</th>
                  <th className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider">Login</th>
                  <th className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider">Tipo Auth</th>
                  <th className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider">Data Solicitação</th>
                  <th className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider">Status</th>
                  <th className="px-4 py-3 text-right text-[10px] font-bold text-slate-500 uppercase tracking-wider">Ações</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-border">
                {filtered.map(user => (
                  <tr key={user.id} className="hover:bg-slate-50/80 transition-colors">
                    <td className="px-4 py-3">
                      <p className="font-semibold text-foreground text-sm">{user.name}</p>
                      <p className="text-xs text-muted-foreground mt-0.5">{user.email}</p>
                    </td>
                    <td className="px-4 py-3 text-xs text-slate-600 font-mono">{user.login}</td>
                    <td className="px-4 py-3">{authTypeBadge(user.auth_type)}</td>
                    <td className="px-4 py-3">
                      <div className="flex items-center gap-1.5 text-xs text-slate-500">
                        <Clock className="w-3.5 h-3.5" />
                        {fmtDate(user.registered_at)}
                      </div>
                    </td>
                    <td className="px-4 py-3">
                      <span className="inline-flex px-2 py-0.5 text-[10px] font-bold rounded-full bg-yellow-100 text-yellow-700 border border-yellow-200">
                        PENDENTE
                      </span>
                    </td>
                    <td className="px-4 py-3">
                      <div className="flex items-center justify-end gap-1.5">
                        <button
                          type="button"
                          onClick={() => setDrawerUserId(user.id)}
                          className="flex items-center gap-1 px-2.5 py-1.5 text-xs font-semibold text-primary border border-primary/20 rounded-lg hover:bg-primary/5 transition-colors"
                          title="Ver detalhes e aprovar"
                        >
                          <Eye className="w-3.5 h-3.5" />
                          {canUpdate ? 'Analisar' : 'Ver'}
                        </button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {/* Stats */}
      {!loading && !error && (
        <p className="text-xs text-muted-foreground">
          {filtered.length} cadastro{filtered.length !== 1 ? 's' : ''} pendente{filtered.length !== 1 ? 's' : ''}
          {(search || filterAuth) && ` (filtrado${filtered.length !== 1 ? 's' : ''})`}
        </p>
      )}
    </div>
  );
};
