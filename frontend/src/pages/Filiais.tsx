import React, { useCallback, useEffect, useState } from 'react';
import { Plus, Pencil, Trash2, Search, Building2 } from 'lucide-react';
import { Pagination } from '../components/ui/Pagination';
import { useAuth } from '../context/AuthContext';
import { FavoritePageButton } from '../components/FavoritePageButton';
import { Toast } from '../components/ui/Toast';
import { AppDrawer } from '../components/AppDrawer';
import { ConfirmDialog as AppConfirmDialog } from '../components/ConfirmDialog';
import type { ToastType } from '../components/ui/Toast';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import { SearchableSelect } from '../components/SearchableSelect';
import { filiaisService, type Filial, type FilialPayload } from '../services/filiaisService';

type ToastVariant = ToastType['type'];

function useModulePermission(mod: string) {
  const { permissions } = useAuth();
  const p = (Array.isArray(permissions) ? permissions : []).find(x => x.module_name === mod);
  return { canRead: !!p?.can_read, canCreate: !!p?.can_create, canUpdate: !!p?.can_update, canDelete: !!p?.can_delete };
}

const ESTADOS_BR = ['AC','AL','AP','AM','BA','CE','DF','ES','GO','MA','MT','MS','MG','PA','PB','PR','PE','PI','RJ','RN','RS','RO','RR','SC','SP','SE','TO'];

interface FormState {
  codigo: string; nome: string; codigo_terceiros: string; cnpj: string;
  inscricao_estadual: string; cidade: string; estado: string; status: string;
}

const emptyForm: FormState = {
  codigo: '', nome: '', codigo_terceiros: '', cnpj: '',
  inscricao_estadual: '', cidade: '', estado: '', status: 'ATIVO',
};

export const Filiais: React.FC = () => {
  const { activeBU } = useAuth();
  const perm = useModulePermission('filiais');

  const [items, setItems]   = useState<Filial[]>([]);
  const [total, setTotal]   = useState(0);
  const [page, setPage]     = useState(1);
  const pageSize = 15;
  const [loading, setLoading] = useState(false);
  const [error, setError]   = useState<string | null>(null);

  // Filters
  const [search, setSearch]       = useState('');
  const [filterStatus, setFilterStatus] = useState('');
  const [filterEstado, setFilterEstado] = useState('');

  // Form
  const [drawerOpen, setDrawerOpen] = useState(false);
  const [editingId, setEditingId]   = useState<number | null>(null);
  const [form, setForm]             = useState<FormState>(emptyForm);
  const [saving, setSaving]         = useState(false);
  const [formError, setFormError]   = useState<string | null>(null);

  // Delete
  const [confirmOpen, setConfirmOpen]   = useState(false);
  const [deletingId, setDeletingId]     = useState<number | null>(null);
  const [deletingNome, setDeletingNome] = useState('');
  const [deleting, setDeleting]         = useState(false);

  // Toast
  const [toasts, setToasts] = useState<ToastType[]>([]);
  const addToast = useCallback((type: ToastVariant, message: string) => {
    const id = `${Date.now()}-${Math.random()}`;
    setToasts(prev => [...prev, { id, type, message }]);
  }, []);
  const removeToast = useCallback((id: string) => setToasts(prev => prev.filter(t => t.id !== id)), []);
  const showToast = (message: string, type: ToastVariant = 'success') => addToast(type, message);

  const totalPages = Math.max(1, Math.ceil(total / pageSize));

  const load = useCallback(async (p = page) => {
    if (!activeBU) return;
    setLoading(true);
    setError(null);
    try {
      const res = await filiaisService.list({
        page: p, pageSize, search: search || undefined,
        status: filterStatus || undefined, estado: filterEstado || undefined,
      });
      setItems(res.data.data.data);
      setTotal(res.data.data.total);
    } catch (err: any) {
      setError(err?.response?.data?.error || 'Erro ao carregar filiais.');
    } finally {
      setLoading(false);
    }
  }, [activeBU, page, search, filterStatus, filterEstado]);

  useEffect(() => { setPage(1); }, [search, filterStatus, filterEstado]);
  useEffect(() => { load(page); }, [page, activeBU]);

  const handleSearch = (e: React.FormEvent) => { e.preventDefault(); load(1); };

  const openCreate = () => {
    setEditingId(null);
    setForm(emptyForm);
    setFormError(null);
    setDrawerOpen(true);
  };

  const openEdit = (item: Filial) => {
    setEditingId(item.id);
    setForm({
      codigo: item.codigo, nome: item.nome,
      codigo_terceiros: item.codigo_terceiros ?? '',
      cnpj: item.cnpj ?? '',
      inscricao_estadual: item.inscricao_estadual ?? '',
      cidade: item.cidade ?? '',
      estado: item.estado ?? '',
      status: item.status,
    });
    setFormError(null);
    setDrawerOpen(true);
  };

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    setFormError(null);
    try {
      const payload: FilialPayload = {
        codigo: form.codigo.trim(),
        nome: form.nome.trim(),
        codigo_terceiros: form.codigo_terceiros.trim() || null,
        cnpj: form.cnpj.trim() || null,
        inscricao_estadual: form.inscricao_estadual.trim() || null,
        cidade: form.cidade.trim() || null,
        estado: form.estado || null,
        status: form.status,
      };
      if (editingId) {
        await filiaisService.update(editingId, payload);
        showToast('Filial atualizada com sucesso.');
      } else {
        await filiaisService.create(payload);
        showToast('Filial criada com sucesso.');
      }
      setDrawerOpen(false);
      load(1);
    } catch (err: any) {
      setFormError(err?.response?.data?.error || 'Erro ao salvar filial.');
    } finally {
      setSaving(false);
    }
  };

  const openDelete = (item: Filial) => {
    setDeletingId(item.id);
    setDeletingNome(item.nome);
    setConfirmOpen(true);
  };

  const handleDelete = async () => {
    if (!deletingId) return;
    setDeleting(true);
    try {
      await filiaisService.remove(deletingId);
      showToast('Filial removida com sucesso.');
      setConfirmOpen(false);
      load(page > 1 && items.length === 1 ? page - 1 : page);
    } catch (err: any) {
      showToast(err?.response?.data?.error || 'Erro ao remover filial.', 'error');
      setConfirmOpen(false);
    } finally {
      setDeleting(false);
    }
  };

  const statusBadge = (s: string) => s === 'ATIVO'
    ? <span className="inline-flex items-center gap-1 rounded-full bg-green-100 px-2 py-0.5 text-xs font-semibold text-green-800">Ativo</span>
    : <span className="inline-flex items-center gap-1 rounded-full bg-slate-100 px-2 py-0.5 text-xs font-semibold text-slate-600">Inativo</span>;

  return (
    <div className="flex flex-col h-full min-h-0">
      {toasts.map(t => <Toast key={t.id} toast={t} onClose={removeToast} />)}

      {/* Header */}
      <div className="flex items-center justify-between px-6 py-4 border-b border-border bg-white flex-shrink-0">
        <div className="flex items-center gap-3">
          <Building2 className="w-6 h-6 text-primary" />
          <div>
            <h1 className="text-xl font-bold text-foreground">Filiais</h1>
            <p className="text-xs text-muted-foreground">Cadastro de filiais de saída para emissão fiscal</p>
          </div>
          <FavoritePageButton moduleName="filiais" favoriteKey="filiais" label="Filiais" route="/cadastros/filiais" icon="building-2" />
        </div>
        {perm.canCreate && (
          <button
            onClick={openCreate}
            className="flex items-center gap-2 rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-white hover:bg-primary/90 transition"
          >
            <Plus className="w-4 h-4" /> Nova Filial
          </button>
        )}
      </div>

      {/* Filters */}
      <div className="px-6 py-3 border-b border-border bg-white flex-shrink-0">
        <form onSubmit={handleSearch} className="flex flex-wrap gap-3 items-end">
          <div className="flex-1 min-w-[200px]">
            <label className="block text-xs font-medium text-muted-foreground mb-1">Buscar</label>
            <div className="relative">
              <Search className="absolute left-2.5 top-2.5 w-4 h-4 text-muted-foreground" />
              <input
                type="text"
                value={search}
                onChange={e => setSearch(e.target.value)}
                placeholder="Código, nome, CNPJ, cidade..."
                className="w-full pl-8 pr-3 py-2 text-sm border border-border rounded-lg focus:outline-none focus:ring-2 focus:ring-primary/30"
              />
            </div>
          </div>
          <div>
            <label className="block text-xs font-medium text-muted-foreground mb-1">Status</label>
            <select
              value={filterStatus}
              onChange={e => setFilterStatus(e.target.value)}
              className="text-sm border border-border rounded-lg px-3 py-2 focus:outline-none focus:ring-2 focus:ring-primary/30"
            >
              <option value="">Todos</option>
              <option value="ATIVO">Ativo</option>
              <option value="INATIVO">Inativo</option>
            </select>
          </div>
          <div>
            <label className="block text-xs font-medium text-muted-foreground mb-1">Estado</label>
            <SearchableSelect
              value={filterEstado} onChange={setFilterEstado}
              options={ESTADOS_BR.map(uf => ({ value: uf, label: uf }))}
              placeholder="Todos" emptyLabel="Todos"
            />
          </div>
          <button type="submit" className="flex items-center gap-2 rounded-lg bg-primary px-3 py-2 text-sm font-semibold text-white hover:bg-primary/90 transition">
            <Search className="w-4 h-4" /> Buscar
          </button>
        </form>
      </div>

      {/* Table */}
      <div className="flex-1 overflow-auto px-6 py-4 min-h-0">
        {loading ? (
          <SkeletonTable rows={8} columns={6} />
        ) : error ? (
          <div className="rounded-xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700">{error}</div>
        ) : (
          <div className="overflow-x-auto rounded-xl border border-border bg-white shadow-sm">
            <table className="w-full text-sm">
              <thead>
                <tr className="border-b border-border bg-slate-50">
                  <th className="px-4 py-3 text-left text-xs font-semibold text-muted-foreground uppercase tracking-wide">Código</th>
                  <th className="px-4 py-3 text-left text-xs font-semibold text-muted-foreground uppercase tracking-wide">Nome</th>
                  <th className="px-4 py-3 text-left text-xs font-semibold text-muted-foreground uppercase tracking-wide">CNPJ</th>
                  <th className="px-4 py-3 text-left text-xs font-semibold text-muted-foreground uppercase tracking-wide">Cidade/UF</th>
                  <th className="px-4 py-3 text-left text-xs font-semibold text-muted-foreground uppercase tracking-wide">Cód. Terceiros</th>
                  <th className="px-4 py-3 text-left text-xs font-semibold text-muted-foreground uppercase tracking-wide">Status</th>
                  {(perm.canUpdate || perm.canDelete) && (
                    <th className="px-4 py-3 text-right text-xs font-semibold text-muted-foreground uppercase tracking-wide">Ações</th>
                  )}
                </tr>
              </thead>
              <tbody>
                {items.length === 0 ? (
                  <tr>
                    <td colSpan={7} className="px-4 py-8 text-center text-sm text-muted-foreground">
                      Nenhuma filial encontrada.
                    </td>
                  </tr>
                ) : items.map((item, idx) => (
                  <tr key={item.id} className={`border-b border-border last:border-0 ${idx % 2 === 0 ? 'bg-white' : 'bg-slate-50/50'} hover:bg-primary/5 transition`}>
                    <td className="px-4 py-3 font-mono text-sm font-semibold text-foreground">{item.codigo}</td>
                    <td className="px-4 py-3 font-medium text-foreground">{item.nome}</td>
                    <td className="px-4 py-3 text-muted-foreground">{item.cnpj ?? '—'}</td>
                    <td className="px-4 py-3 text-muted-foreground">
                      {item.cidade ? `${item.cidade}${item.estado ? `/${item.estado}` : ''}` : '—'}
                    </td>
                    <td className="px-4 py-3 text-muted-foreground">{item.codigo_terceiros ?? '—'}</td>
                    <td className="px-4 py-3">{statusBadge(item.status)}</td>
                    {(perm.canUpdate || perm.canDelete) && (
                      <td className="px-4 py-3 text-right">
                        <div className="flex items-center justify-end gap-1">
                          {perm.canUpdate && (
                            <button onClick={() => openEdit(item)} title="Editar"
                              className="p-1.5 rounded-lg hover:bg-primary/10 text-muted-foreground hover:text-primary transition">
                              <Pencil className="w-4 h-4" />
                            </button>
                          )}
                          {perm.canDelete && (
                            <button onClick={() => openDelete(item)} title="Remover"
                              className="p-1.5 rounded-lg hover:bg-red-50 text-muted-foreground hover:text-red-600 transition">
                              <Trash2 className="w-4 h-4" />
                            </button>
                          )}
                        </div>
                      </td>
                    )}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {/* Pagination */}
      {!loading && total > 0 && (
        <div className="px-6 py-3 border-t border-border bg-white flex-shrink-0">
          <Pagination page={page} totalPages={totalPages} total={total} pageSize={pageSize} onPageChange={setPage} showGoTo />
        </div>
      )}

      {/* Form Drawer */}
      <AppDrawer
        open={drawerOpen}
        onClose={() => setDrawerOpen(false)}
        title={editingId ? 'Editar Filial' : 'Nova Filial'}
        size="md"
      >
        <form onSubmit={handleSave} className="flex flex-col gap-4">
          {formError && (
            <div className="rounded-xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700">{formError}</div>
          )}

          <div className="grid grid-cols-2 gap-4">
            <div>
              <label className="block text-xs font-semibold text-muted-foreground mb-1">Código *</label>
              <input
                required value={form.codigo} onChange={e => setForm(f => ({ ...f, codigo: e.target.value }))}
                maxLength={50} placeholder="Ex: SP01"
                className="w-full px-3 py-2 text-sm border border-border rounded-lg focus:outline-none focus:ring-2 focus:ring-primary/30"
              />
            </div>
            <div>
              <label className="block text-xs font-semibold text-muted-foreground mb-1">Cód. Terceiros</label>
              <input
                value={form.codigo_terceiros} onChange={e => setForm(f => ({ ...f, codigo_terceiros: e.target.value }))}
                maxLength={100} placeholder="Código no sistema legado"
                className="w-full px-3 py-2 text-sm border border-border rounded-lg focus:outline-none focus:ring-2 focus:ring-primary/30"
              />
            </div>
          </div>

          <div>
            <label className="block text-xs font-semibold text-muted-foreground mb-1">Nome *</label>
            <input
              required value={form.nome} onChange={e => setForm(f => ({ ...f, nome: e.target.value }))}
              maxLength={200} placeholder="Nome completo da filial"
              className="w-full px-3 py-2 text-sm border border-border rounded-lg focus:outline-none focus:ring-2 focus:ring-primary/30"
            />
          </div>

          <div className="grid grid-cols-2 gap-4">
            <div>
              <label className="block text-xs font-semibold text-muted-foreground mb-1">CNPJ</label>
              <input
                value={form.cnpj} onChange={e => setForm(f => ({ ...f, cnpj: e.target.value }))}
                maxLength={20} placeholder="00.000.000/0000-00"
                className="w-full px-3 py-2 text-sm border border-border rounded-lg focus:outline-none focus:ring-2 focus:ring-primary/30"
              />
            </div>
            <div>
              <label className="block text-xs font-semibold text-muted-foreground mb-1">Inscrição Estadual</label>
              <input
                value={form.inscricao_estadual} onChange={e => setForm(f => ({ ...f, inscricao_estadual: e.target.value }))}
                maxLength={50}
                className="w-full px-3 py-2 text-sm border border-border rounded-lg focus:outline-none focus:ring-2 focus:ring-primary/30"
              />
            </div>
          </div>

          <div className="grid grid-cols-2 gap-4">
            <div>
              <label className="block text-xs font-semibold text-muted-foreground mb-1">Cidade</label>
              <input
                value={form.cidade} onChange={e => setForm(f => ({ ...f, cidade: e.target.value }))}
                maxLength={100}
                className="w-full px-3 py-2 text-sm border border-border rounded-lg focus:outline-none focus:ring-2 focus:ring-primary/30"
              />
            </div>
            <div>
              <label className="block text-xs font-semibold text-muted-foreground mb-1">Estado (UF)</label>
              <SearchableSelect
                value={form.estado} onChange={v => setForm(f => ({ ...f, estado: v }))}
                options={ESTADOS_BR.map(uf => ({ value: uf, label: uf }))}
                placeholder="—"
              />
            </div>
          </div>

          <div>
            <label className="block text-xs font-semibold text-muted-foreground mb-1">Status</label>
            <select
              value={form.status} onChange={e => setForm(f => ({ ...f, status: e.target.value }))}
              className="w-full px-3 py-2 text-sm border border-border rounded-lg focus:outline-none focus:ring-2 focus:ring-primary/30"
            >
              <option value="ATIVO">Ativo</option>
              <option value="INATIVO">Inativo</option>
            </select>
          </div>

          <div className="flex justify-end gap-3 pt-2">
            <button type="button" onClick={() => setDrawerOpen(false)}
              className="px-4 py-2 text-sm font-semibold text-muted-foreground hover:text-foreground transition">
              Cancelar
            </button>
            <button type="submit" disabled={saving}
              className="flex items-center gap-2 rounded-lg bg-primary px-5 py-2 text-sm font-semibold text-white hover:bg-primary/90 disabled:opacity-60 transition">
              {saving ? 'Salvando...' : editingId ? 'Salvar alterações' : 'Criar filial'}
            </button>
          </div>
        </form>
      </AppDrawer>

      {/* Delete Confirm */}
      <AppConfirmDialog
        open={confirmOpen}
        title="Remover Filial"
        message={`Deseja inativar a filial "${deletingNome}"? Ela não aparecerá mais nas seleções de novas notas, mas continuará preservada no histórico dos ciclos.`}
        confirmLabel="Inativar"
        onConfirm={handleDelete}
        onCancel={() => setConfirmOpen(false)}
        loading={deleting}
        variant="danger"
      />
    </div>
  );
};
