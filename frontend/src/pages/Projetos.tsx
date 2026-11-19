import React, { useCallback, useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Plus, Pencil, Trash2, Search, Check } from 'lucide-react';
import { Pagination } from '../components/ui/Pagination';
import { useAuth } from '../context/AuthContext';
import { Toast } from '../components/ui/Toast';
import { AppModal } from '../components/AppModal';
import { ConfirmDialog as AppConfirmDialog } from '../components/ConfirmDialog';
import type { ToastType } from '../components/ui/Toast';
import { projetosService } from '../services/projetosService';
import type { Projeto, CreateProjetoPayload, UpdateProjetoPayload } from '../services/projetosService';
import { clientesService } from '../services/clientesService';
import type { Cliente } from '../services/clientesService';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import { FavoritePageButton } from '../components/FavoritePageButton';

// ─── toast helpers ─────────────────────────────────────────────────────────────

type ToastVariant = ToastType['type'];

// ─── permission hook ──────────────────────────────────────────────────────────

function useModulePermission(moduleName: string) {
  const { permissions } = useAuth();
  const perm = permissions.find((p) => p.module_name === moduleName);
  return {
    canRead: perm?.can_read ?? false,
    canCreate: perm?.can_create ?? false,
    canUpdate: perm?.can_update ?? false,
    canDelete: perm?.can_delete ?? false,
  };
}

// ─── types ────────────────────────────────────────────────────────────────────

interface FormState {
  codigo_projeto: string;
  nome_projeto: string;
  descricao: string;
  segmento: string;
  data_inicio: string;
  data_fim: string;
  status: string;
  clienteIds: number[];
}

const emptyForm: FormState = {
  codigo_projeto: '',
  nome_projeto: '',
  descricao: '',
  segmento: '',
  data_inicio: '',
  data_fim: '',
  status: 'ATIVO',
  clienteIds: []
};

const STATUSES = ['ATIVO', 'INATIVO', 'CONCLUIDO', 'CANCELADO'];


// ─── status badge ─────────────────────────────────────────────────────────────

function statusBadgeClass(status: string): string {
  if (status === 'ATIVO') return 'bg-green-100 text-green-700';
  if (status === 'CANCELADO') return 'bg-red-100 text-red-700';
  if (status === 'INATIVO') return 'bg-slate-100 text-slate-600';
  if (status === 'CONCLUIDO') return 'bg-blue-100 text-blue-700';
  return 'bg-amber-100 text-amber-700';
}

// ─── main component ──────────────────────────────────────────────────────────

export const Projetos: React.FC = () => {
  const { activeBU } = useAuth();
  const perm = useModulePermission('projetos');
  const [searchParams] = useSearchParams();

  const [items, setItems] = useState<Projeto[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const pageSize = 10;

  const [search, setSearch] = useState('');
  const [filterStatus, setFilterStatus] = useState('');
  const [filterSegmento, setFilterSegmento] = useState('');
  const [filterDataInicio, setFilterDataInicio] = useState('');
  const [filterDataFim, setFilterDataFim] = useState('');

  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const [modalOpen, setModalOpen] = useState(false);
  const [editingId, setEditingId] = useState<number | null>(null);
  const [form, setForm] = useState<FormState>(emptyForm);
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const [confirmId, setConfirmId] = useState<number | null>(null);
  const [confirmName, setConfirmName] = useState('');

  const [availableClientes, setAvailableClientes] = useState<Cliente[]>([]);
  const [loadingClientes, setLoadingClientes] = useState(false);
  const [clienteSearch, setClienteSearch] = useState('');

  const [toasts, setToasts] = useState<ToastType[]>([]);

  const addToast = useCallback((type: ToastVariant, message: string) => {
    const id = `${Date.now()}-${Math.random()}`;
    setToasts(prev => [...prev, { id, type, message }]);
  }, []);

  const removeToast = useCallback((id: string) => {
    setToasts(prev => prev.filter(t => t.id !== id));
  }, []);

  const buId = activeBU?.business_unit_id;

  const loadProjetos = useCallback(async () => {
    if (!buId) return;
    setLoading(true);
    setError(null);
    try {
      const res = await projetosService.list({
        page,
        pageSize,
        search: search || undefined,
        status: filterStatus || undefined,
        segmento: filterSegmento || undefined,
        data_inicio: filterDataInicio || undefined,
        data_fim: filterDataFim || undefined
      });
      const result = res.data?.data;
      setItems(result?.data ?? []);
      setTotal(result?.total ?? 0);
    } catch {
      setError('Erro ao carregar projetos.');
    } finally {
      setLoading(false);
    }
  }, [buId, page, search, filterStatus, filterSegmento, filterDataInicio, filterDataFim]);

  useEffect(() => {
    setPage(1);
  }, [buId, search, filterStatus, filterSegmento, filterDataInicio, filterDataFim]);

  useEffect(() => {
    loadProjetos();
  }, [loadProjetos]);

  useEffect(() => {
    if (searchParams.get('action') === 'new' && perm.canCreate) openCreate();
  }, []); // eslint-disable-line react-hooks/exhaustive-deps

  const loadAvailableClientes = async () => {
    if (!buId) return;
    setLoadingClientes(true);
    try {
      const res = await clientesService.list({ pageSize: 200, status: 'ATIVO' });
      setAvailableClientes(res.data?.data?.data ?? []);
    } catch {
      setAvailableClientes([]);
    } finally {
      setLoadingClientes(false);
    }
  };

  const openCreate = () => {
    setEditingId(null);
    setForm(emptyForm);
    setFormError(null);
    setModalOpen(true);
    loadAvailableClientes();
  };

  const openEdit = async (item: Projeto) => {
    setEditingId(item.id);
    setFormError(null);
    setModalOpen(true);
    loadAvailableClientes();
    try {
      const res = await projetosService.getById(item.id);
      const data = res.data?.data;
      setForm({
        codigo_projeto: data.codigo_projeto ?? item.codigo_projeto,
        nome_projeto: data.nome_projeto ?? item.nome_projeto,
        descricao: data.descricao ?? '',
        segmento: data.segmento ?? '',
        data_inicio: data.data_inicio ? data.data_inicio.substring(0, 10) : '',
        data_fim: data.data_fim ? data.data_fim.substring(0, 10) : '',
        status: data.status ?? item.status,
        clienteIds: data.clienteIds ?? []
      });
    } catch {
      setFormError('Erro ao carregar dados do projeto.');
    }
  };

  const closeModal = () => {
    setModalOpen(false);
    setEditingId(null);
    setForm(emptyForm);
    setFormError(null);
  };

  const handleSave = async () => {
    if (!form.codigo_projeto.trim()) { setFormError('Código do projeto é obrigatório.'); return; }
    if (!form.nome_projeto.trim()) { setFormError('Nome do projeto é obrigatório.'); return; }
    if (form.data_inicio && form.data_fim && form.data_fim < form.data_inicio) {
      setFormError('Data de fim deve ser maior ou igual à data de início.');
      return;
    }

    setSaving(true);
    setFormError(null);
    try {
      if (editingId) {
        const payload: UpdateProjetoPayload = {
          codigo_projeto: form.codigo_projeto.trim(),
          nome_projeto: form.nome_projeto.trim(),
          descricao: form.descricao.trim() || undefined,
          segmento: form.segmento.trim() || undefined,
          data_inicio: form.data_inicio || undefined,
          data_fim: form.data_fim || undefined,
          status: form.status,
          clienteIds: form.clienteIds
        };
        await projetosService.update(editingId, payload);
        addToast('success', 'Projeto atualizado com sucesso.');
      } else {
        const payload: CreateProjetoPayload = {
          codigo_projeto: form.codigo_projeto.trim(),
          nome_projeto: form.nome_projeto.trim(),
          descricao: form.descricao.trim() || undefined,
          segmento: form.segmento.trim() || undefined,
          data_inicio: form.data_inicio || undefined,
          data_fim: form.data_fim || undefined,
          status: form.status,
          clienteIds: form.clienteIds.length > 0 ? form.clienteIds : undefined
        };
        await projetosService.create(payload);
        addToast('success', 'Projeto criado com sucesso.');
      }
      closeModal();
      loadProjetos();
    } catch (err: any) {
      setFormError(err?.response?.data?.error || 'Erro ao salvar projeto.');
    } finally {
      setSaving(false);
    }
  };

  const handleDelete = (item: Projeto) => {
    setConfirmId(item.id);
    setConfirmName(item.nome_projeto);
  };

  const confirmDelete = async () => {
    if (!confirmId) return;
    try {
      await projetosService.delete(confirmId);
      addToast('success', 'Projeto cancelado com sucesso.');
      loadProjetos();
    } catch (err: any) {
      addToast('error', err?.response?.data?.error || 'Erro ao cancelar projeto.');
    } finally {
      setConfirmId(null);
      setConfirmName('');
    }
  };

  const totalPages = Math.max(1, Math.ceil(total / pageSize));

  if (!buId) {
    return (
      <div className="rounded-2xl border border-dashed border-border bg-secondary/50 px-6 py-10 text-center">
        <p className="text-sm font-semibold text-foreground">Nenhuma Business Unit ativa</p>
        <p className="mt-2 text-sm text-muted-foreground">Selecione uma BU no menu superior para acessar o módulo de Projetos.</p>
      </div>
    );
  }

  return (
    <div className="space-y-6">
      {/* Toast container */}
      <div className="fixed top-4 right-4 z-50 space-y-2 min-w-[300px]">
        {toasts.map(t => (
          <Toast key={t.id} toast={t} onClose={removeToast} />
        ))}
      </div>

      <AppConfirmDialog
        open={confirmId !== null}
        title="Cancelar projeto"
        message={`Deseja cancelar o projeto "${confirmName}"? Esta ação não pode ser desfeita.`}
        onConfirm={confirmDelete}
        onCancel={() => { setConfirmId(null); setConfirmName(''); }}
      />

      {/* Header */}
      <div className="flex items-center justify-between">
        <div className="flex items-center gap-3">
          <div>
            <h1 className="text-xl font-bold text-slate-800">Projetos</h1>
            <p className="text-sm text-slate-500 mt-0.5">Gerenciamento de projetos da Business Unit ativa</p>
          </div>
          <FavoritePageButton moduleName="projetos" favoriteKey="projetos" label="Projetos" route="/projetos" icon="folder-kanban" />
        </div>
        {perm.canCreate && (
          <button
            type="button"
            onClick={openCreate}
            className="flex items-center gap-2 px-4 py-2 text-sm font-semibold text-white bg-primary rounded-lg hover:bg-primary/90 shadow-sm transition"
          >
            <Plus className="w-4 h-4" />
            Novo
          </button>
        )}
      </div>

      {/* Filters */}
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-5 gap-3">
        <div className="relative xl:col-span-2">
          <Search className="absolute left-3 top-1/2 -translate-y-1/2 w-4 h-4 text-muted-foreground" />
          <input
            type="text"
            placeholder="Buscar por código, nome ou descrição..."
            value={search}
            onChange={e => setSearch(e.target.value)}
            className="w-full pl-9 pr-4 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
          />
        </div>

        <select
          value={filterStatus}
          onChange={e => setFilterStatus(e.target.value)}
          className="px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 text-slate-700"
        >
          <option value="">Todos os status</option>
          {STATUSES.map(s => <option key={s} value={s}>{s}</option>)}
        </select>

        <input
          type="text"
          placeholder="Segmento"
          value={filterSegmento}
          onChange={e => setFilterSegmento(e.target.value)}
          className="px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 text-slate-700"
        />

        <div className="flex gap-2 xl:col-span-1">
          <input
            type="date"
            title="Data início (de)"
            value={filterDataInicio}
            onChange={e => setFilterDataInicio(e.target.value)}
            className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 text-slate-700"
          />
          <input
            type="date"
            title="Data fim (até)"
            value={filterDataFim}
            onChange={e => setFilterDataFim(e.target.value)}
            className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 text-slate-700"
          />
        </div>
      </div>

      {/* Table */}
      <div className="rounded-xl border border-border bg-white overflow-hidden shadow-sm">
        {loading ? (
          <SkeletonTable rows={6} columns={5} className="border-0 rounded-none shadow-none" />
        ) : error ? (
          <div className="p-8 text-center text-sm text-red-500">{error}</div>
        ) : items.length === 0 ? (
          <div className="p-8 text-center text-sm text-muted-foreground">Nenhum projeto encontrado para os filtros aplicados.</div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead className="border-b border-border bg-slate-50">
                <tr>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Código</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Nome</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Segmento</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Início</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Fim</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Status</th>
                  {(perm.canUpdate || perm.canDelete) && (
                    <th className="text-right px-4 py-3 text-xs font-semibold text-muted-foreground uppercase tracking-wider">Ações</th>
                  )}
                </tr>
              </thead>
              <tbody className="divide-y divide-border">
                {items.map(item => (
                  <tr key={item.id} className="hover:bg-slate-50/80 transition">
                    <td className="px-4 py-3 font-mono text-xs font-medium text-foreground">{item.codigo_projeto}</td>
                    <td className="px-4 py-3 max-w-[200px] truncate" title={item.nome_projeto}>{item.nome_projeto}</td>
                    <td className="px-4 py-3 text-muted-foreground">{item.segmento ?? '-'}</td>
                    <td className="px-4 py-3 text-muted-foreground">{item.data_inicio ? item.data_inicio.substring(0, 10) : '-'}</td>
                    <td className="px-4 py-3 text-muted-foreground">{item.data_fim ? item.data_fim.substring(0, 10) : '-'}</td>
                    <td className="px-4 py-3">
                      <span className={`inline-flex px-2 py-0.5 text-[11px] font-semibold rounded-full ${statusBadgeClass(item.status)}`}>
                        {item.status}
                      </span>
                    </td>
                    {(perm.canUpdate || perm.canDelete) && (
                      <td className="px-4 py-3">
                        <div className="flex items-center justify-end gap-1">
                          {perm.canUpdate && (
                            <button
                              type="button"
                              title="Editar"
                              onClick={() => openEdit(item)}
                              className="p-1.5 text-muted-foreground hover:text-primary hover:bg-primary/10 rounded-md transition"
                            >
                              <Pencil className="w-3.5 h-3.5" />
                            </button>
                          )}
                          {perm.canDelete && (
                            <button
                              type="button"
                              title="Cancelar"
                              onClick={() => handleDelete(item)}
                              className="p-1.5 text-muted-foreground hover:text-red-500 hover:bg-red-50 rounded-md transition"
                            >
                              <Trash2 className="w-3.5 h-3.5" />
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
      <Pagination page={page} totalPages={totalPages} total={total} pageSize={pageSize} onPageChange={setPage} showGoTo className="mt-2" />

      {/* Modal */}
      <AppModal
        open={modalOpen}
        onClose={closeModal}
        title={editingId ? 'Editar Projeto' : 'Novo Projeto'}
        description="Preencha os dados do projeto"
        size="lg"
        footer={
          <>
            <button type="button" onClick={closeModal}
              className="px-4 py-2 text-sm font-medium text-slate-600 border border-slate-200 rounded-lg hover:bg-slate-50 transition">
              Cancelar
            </button>
            <button type="button" onClick={handleSave} disabled={saving}
              className="flex items-center gap-2 px-4 py-2 text-sm font-semibold text-white bg-primary rounded-lg hover:bg-primary/90 shadow-sm transition disabled:opacity-60">
              <Check className="w-3.5 h-3.5" />
              {saving ? 'Salvando...' : 'Salvar'}
            </button>
          </>
        }
      >
        <div className="space-y-4">
              {formError && (
                <div className="rounded-lg border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-600">
                  {formError}
                </div>
              )}

              {/* BU informativo */}
              <div className="flex items-center gap-2 px-3 py-2 rounded-lg bg-primary/5 border border-primary/20">
                <span className="text-xs text-slate-500">Business Unit:</span>
                <span className="text-xs font-semibold text-primary">{activeBU?.business_unit_name}</span>
              </div>

              {/* Código do Projeto */}
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Código do Projeto *</label>
                <input
                  type="text"
                  value={form.codigo_projeto}
                  onChange={e => setForm(f => ({ ...f, codigo_projeto: e.target.value }))}
                  placeholder="Ex: PROJ-2026-001"
                  className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
                />
              </div>

              {/* Nome do Projeto */}
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Nome do Projeto *</label>
                <input
                  type="text"
                  value={form.nome_projeto}
                  onChange={e => setForm(f => ({ ...f, nome_projeto: e.target.value }))}
                  placeholder="Nome do projeto"
                  className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
                />
              </div>

              {/* Descrição */}
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Descrição</label>
                <textarea
                  value={form.descricao}
                  onChange={e => setForm(f => ({ ...f, descricao: e.target.value }))}
                  placeholder="Descrição do projeto (opcional)"
                  rows={3}
                  className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400 resize-none"
                />
              </div>

              {/* Segmento */}
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Segmento</label>
                <input
                  type="text"
                  value={form.segmento}
                  onChange={e => setForm(f => ({ ...f, segmento: e.target.value }))}
                  placeholder="Ex: Telecom, Energia, Governo..."
                  className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
                />
              </div>

              {/* Datas */}
              <div className="grid grid-cols-2 gap-4">
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Data de Início</label>
                  <input
                    type="date"
                    value={form.data_inicio}
                    onChange={e => setForm(f => ({ ...f, data_inicio: e.target.value }))}
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
                  />
                </div>
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Data de Fim</label>
                  <input
                    type="date"
                    value={form.data_fim}
                    onChange={e => setForm(f => ({ ...f, data_fim: e.target.value }))}
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
                  />
                </div>
              </div>

              {/* Status */}
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Status</label>
                <select
                  value={form.status}
                  onChange={e => setForm(f => ({ ...f, status: e.target.value }))}
                  className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
                >
                  {STATUSES.map(s => <option key={s} value={s}>{s}</option>)}
                </select>
              </div>

              {/* Clientes vinculados */}
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Clientes vinculados</label>
                {form.clienteIds.length > 0 && (
                  <div className="flex flex-wrap gap-1.5 mb-2">
                    {form.clienteIds.map(id => {
                      const c = availableClientes.find(cl => cl.id === id);
                      return c ? (
                        <span key={id} className="inline-flex items-center gap-1 px-2 py-0.5 text-[10px] font-semibold bg-primary/10 text-primary rounded-full border border-primary/20">
                          {c.nome_fantasia || c.razao_social}
                          <button type="button" onClick={() => setForm(f => ({ ...f, clienteIds: f.clienteIds.filter(cid => cid !== id) }))}
                            className="ml-0.5 hover:text-red-600 transition-colors" aria-label="Remover">×</button>
                        </span>
                      ) : null;
                    })}
                  </div>
                )}
                {loadingClientes ? (
                  <p className="text-xs text-slate-500 italic">Carregando clientes...</p>
                ) : availableClientes.length === 0 ? (
                  <p className="text-xs text-slate-500 italic">Nenhum cliente ativo disponível.</p>
                ) : (
                  <div className="border border-border rounded-lg bg-white overflow-hidden">
                    <div className="p-2 border-b border-slate-100">
                      <input
                        type="text"
                        value={clienteSearch}
                        onChange={e => setClienteSearch(e.target.value)}
                        placeholder="Pesquisar cliente..."
                        className="w-full px-2 py-1.5 text-xs border border-slate-200 rounded focus:outline-none focus:ring-1 focus:ring-primary/30"
                      />
                    </div>
                    <div className="max-h-36 overflow-y-auto p-2 space-y-1">
                      {availableClientes.filter(c => {
                        if (!clienteSearch.trim()) return true;
                        const q = clienteSearch.toLowerCase();
                        return (c.nome_fantasia || c.razao_social || '').toLowerCase().includes(q) || (c.cnpj || '').includes(q);
                      }).map(c => (
                        <label key={c.id} className="flex items-center gap-2 text-xs cursor-pointer hover:bg-secondary/50 p-1 rounded">
                          <input
                            type="checkbox"
                            checked={form.clienteIds.includes(c.id)}
                            onChange={e => {
                              const id = c.id;
                              setForm(f => ({
                                ...f,
                                clienteIds: e.target.checked
                                  ? [...f.clienteIds, id]
                                  : f.clienteIds.filter(cid => cid !== id)
                              }));
                            }}
                            className="rounded"
                          />
                          <span className="font-medium text-foreground">{c.nome_fantasia || c.razao_social}</span>
                          <span className="text-muted-foreground font-mono text-[10px]">{c.cnpj}</span>
                        </label>
                      ))}
                      {availableClientes.filter(c => {
                        if (!clienteSearch.trim()) return true;
                        const q = clienteSearch.toLowerCase();
                        return (c.nome_fantasia || c.razao_social || '').toLowerCase().includes(q) || (c.cnpj || '').includes(q);
                      }).length === 0 && (
                        <p className="text-xs text-slate-400 text-center py-2 italic">Nenhum cliente encontrado.</p>
                      )}
                    </div>
                  </div>
                )}
              </div>
        </div>
      </AppModal>
    </div>
  );
};
