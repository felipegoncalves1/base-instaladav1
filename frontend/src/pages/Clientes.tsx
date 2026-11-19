import React, { useCallback, useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Plus, Pencil, Trash2, Search, Check } from 'lucide-react';
import { Pagination } from '../components/ui/Pagination';
import { useAuth } from '../context/AuthContext';
import { Toast } from '../components/ui/Toast';
import { AppDrawer } from '../components/AppDrawer';
import { ConfirmDialog as AppConfirmDialog } from '../components/ConfirmDialog';
import type { ToastType } from '../components/ui/Toast';
import { clientesService } from '../services/clientesService';
import type { Cliente, CreateClientePayload, UpdateClientePayload } from '../services/clientesService';
import { maskCNPJ } from '../utils/masks';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import { FavoritePageButton } from '../components/FavoritePageButton';
import { projetosService } from '../services/projetosService';
import type { Projeto } from '../services/projetosService';
import { contratosService } from '../services/contratosService';
import type { Contrato } from '../services/contratosService';
import { SearchableSelect } from '../components/SearchableSelect';

// â”€â”€â”€ permission hook â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

type ToastVariant = ToastType['type'];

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

// â”€â”€â”€ types â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

interface FormState {
  razao_social: string;
  nome_fantasia: string;
  cnpj: string;
  endereco: string;
  codigo_terceiros: string;
  status: string;
  projetoIds: number[];
  contratoIds: number[];
}

const emptyForm: FormState = {
  razao_social: '',
  nome_fantasia: '',
  cnpj: '',
  endereco: '',
  codigo_terceiros: '',
  status: 'ATIVO',
  projetoIds: [],
  contratoIds: []
};

const STATUSES = ['ATIVO', 'INATIVO'];

// â”€â”€â”€ sub-components â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

// â”€â”€â”€ status badge â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

function statusBadgeClass(status: string): string {
  if (status === 'ATIVO') return 'bg-green-100 text-green-700';
  if (status === 'INATIVO') return 'bg-slate-100 text-slate-600';
  return 'bg-amber-100 text-amber-700';
}

// â”€â”€â”€ main component â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

export const Clientes: React.FC = () => {
  const { activeBU } = useAuth();
  const perm = useModulePermission('clientes');
  const [searchParams] = useSearchParams();

  const [items, setItems] = useState<Cliente[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const pageSize = 10;

  const [search, setSearch] = useState('');
  const [filterStatus, setFilterStatus] = useState('');
  const [filterProjetoId, setFilterProjetoId] = useState('');

  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const [projetos, setProjetos] = useState<Projeto[]>([]);
  const [contratos, setContratos] = useState<Contrato[]>([]);

  const [modalOpen, setModalOpen] = useState(false);
  const [editingId, setEditingId] = useState<number | null>(null);
  const [form, setForm] = useState<FormState>(emptyForm);
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const [confirmId, setConfirmId] = useState<number | null>(null);
  const [confirmName, setConfirmName] = useState('');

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
    try {
      const res = await projetosService.list({ status: 'ATIVO', pageSize: 200 });
      setProjetos(res.data?.data?.data ?? []);
    } catch {
      setProjetos([]);
    }
  }, [buId]);

  const loadContratos = useCallback(async () => {
    if (!buId) return;
    try {
      const res = await contratosService.list({ status: 'ATIVO', pageSize: 200 });
      setContratos(res.data?.data?.data ?? []);
    } catch {
      setContratos([]);
    }
  }, [buId]);

  const loadClientes = useCallback(async () => {
    if (!buId) return;
    setLoading(true);
    setError(null);
    try {
      const res = await clientesService.list({
        page,
        pageSize,
        search: search || undefined,
        status: filterStatus || undefined,
        projeto_id: filterProjetoId ? Number(filterProjetoId) : undefined
      });
      const result = res.data?.data;
      setItems(result?.data ?? []);
      setTotal(result?.total ?? 0);
    } catch {
      setError('Erro ao carregar clientes.');
    } finally {
      setLoading(false);
    }
  }, [buId, page, search, filterStatus, filterProjetoId]);

  useEffect(() => { setPage(1); }, [buId, search, filterStatus, filterProjetoId]);
  useEffect(() => { loadClientes(); }, [loadClientes]);
  useEffect(() => { loadProjetos(); }, [loadProjetos]);
  useEffect(() => { loadContratos(); }, [loadContratos]);
  // Auto-open create form when navigated from quick actions (?action=new)
  useEffect(() => {
    if (searchParams.get('action') === 'new' && perm.canCreate) openCreate();
  }, []); // eslint-disable-line react-hooks/exhaustive-deps

  // Contratos available in the form, filtered by selected projetos
  const availableContratos = contratos.filter(c => form.projetoIds.includes(Number(c.projeto_id)));

  const handleContratoToggle = (contratoId: number, checked: boolean) => {
    if (checked) {
      setForm(f => ({ ...f, contratoIds: [...f.contratoIds, contratoId] }));
    } else {
      setForm(f => ({ ...f, contratoIds: f.contratoIds.filter(id => id !== contratoId) }));
    }
  };

  const openCreate = () => {
    setEditingId(null);
    setForm(emptyForm);
    setFormError(null);
    setModalOpen(true);
  };

  const openEdit = async (item: Cliente) => {
    setEditingId(item.id);
    setFormError(null);
    setModalOpen(true);
    try {
      const res = await clientesService.getById(item.id);
      const data = res.data?.data;
      setForm({
        razao_social: data.razao_social ?? '',
        nome_fantasia: data.nome_fantasia ?? '',
        cnpj: maskCNPJ(data.cnpj ?? ''),
        endereco: data.endereco ?? '',
        codigo_terceiros: data.codigo_terceiros ?? '',
        status: data.status ?? 'ATIVO',
        projetoIds: data.projetoIds ?? [],
        contratoIds: data.contratoIds ?? []
      });
    } catch {
      setFormError('Erro ao carregar dados do cliente.');
    }
  };

  const closeModal = () => {
    setModalOpen(false);
    setEditingId(null);
    setForm(emptyForm);
    setFormError(null);
  };

  const handleSave = async () => {
    if (!form.razao_social.trim()) { setFormError('Razão social é obrigatória.'); return; }
    if (!form.cnpj.trim()) { setFormError('CNPJ é obrigatório.'); return; }
    if (!form.endereco.trim()) { setFormError('Endereço é obrigatório.'); return; }

    setSaving(true);
    setFormError(null);
    try {
      if (editingId) {
        const payload: UpdateClientePayload = {
          razao_social: form.razao_social.trim(),
          nome_fantasia: form.nome_fantasia.trim() || undefined,
          cnpj: form.cnpj.trim(),
          endereco: form.endereco.trim(),
          codigo_terceiros: form.codigo_terceiros.trim() || undefined,
          status: form.status,
          contratoIds: form.contratoIds
        };
        await clientesService.update(editingId, payload);
        addToast('success', 'Cliente atualizado com sucesso.');
      } else {
        const payload: CreateClientePayload = {
          razao_social: form.razao_social.trim(),
          nome_fantasia: form.nome_fantasia.trim() || undefined,
          cnpj: form.cnpj.trim(),
          endereco: form.endereco.trim(),
          codigo_terceiros: form.codigo_terceiros.trim() || undefined,
          status: form.status,
          contratoIds: form.contratoIds
        };
        await clientesService.create(payload);
        addToast('success', 'Cliente criado com sucesso.');
      }
      closeModal();
      loadClientes();
    } catch (err: any) {
      setFormError(err?.response?.data?.error || 'Erro ao salvar cliente.');
    } finally {
      setSaving(false);
    }
  };

  const handleDelete = (item: Cliente) => {
    setConfirmId(item.id);
    setConfirmName(item.razao_social);
  };

  const confirmDelete = async () => {
    if (!confirmId) return;
    try {
      await clientesService.delete(confirmId);
      addToast('success', 'Cliente inativado com sucesso.');
      loadClientes();
    } catch (err: any) {
      addToast('error', err?.response?.data?.error || 'Erro ao inativar cliente.');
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
        <p className="mt-2 text-sm text-muted-foreground">Selecione uma BU no menu superior para acessar o módulo de Clientes.</p>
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
        title="Confirmar ação"
        message={`Deseja inativar o cliente "${confirmName}"? Esta ação não pode ser desfeita.`}
        onConfirm={confirmDelete}
        onCancel={() => { setConfirmId(null); setConfirmName(''); }}
      />

      {/* Header */}
      <div className="flex items-center justify-between">
        <div className="flex items-center gap-3">
          <div>
            <h1 className="text-xl font-bold text-slate-800">Clientes</h1>
            <p className="text-sm text-slate-500 mt-0.5">Gerenciamento de clientes e vínculos da Business Unit ativa</p>
          </div>
          <FavoritePageButton moduleName="clientes" favoriteKey="clientes" label="Clientes" route="/clientes" icon="user-check" />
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
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
        <div className="relative lg:col-span-2">
          <Search className="absolute left-3 top-1/2 -translate-y-1/2 w-4 h-4 text-muted-foreground" />
          <input
            type="text"
            placeholder="Buscar por razão social, CNPJ, endereço..."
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

        <SearchableSelect
          options={projetos.map(p => ({ value: String(p.id), label: `${p.codigo_projeto} — ${p.nome_projeto}` }))}
          value={filterProjetoId}
          onChange={setFilterProjetoId}
          placeholder="Todos os projetos"
          emptyLabel="Todos os projetos"
        />
      </div>

      {/* Table */}
      <div className="rounded-xl border border-border bg-white overflow-hidden shadow-sm">
        {loading ? (
          <SkeletonTable rows={6} columns={6} className="border-0 rounded-none shadow-none" />
        ) : error ? (
          <div className="p-8 text-center text-sm text-red-500">{error}</div>
        ) : items.length === 0 ? (
          <div className="p-8 text-center text-sm text-muted-foreground">Nenhum cliente encontrado para os filtros aplicados.</div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead className="border-b border-border bg-slate-50">
                <tr>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Razão Social</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">CNPJ</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Endereço</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Cód. Terceiros</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Status</th>
                  {(perm.canUpdate || perm.canDelete) && (
                    <th className="text-right px-4 py-3 text-xs font-semibold text-muted-foreground uppercase tracking-wider">Ações</th>
                  )}
                </tr>
              </thead>
              <tbody className="divide-y divide-border">
                {items.map(item => (
                  <tr key={item.id} className="hover:bg-slate-50/80 transition">
                    <td className="px-4 py-3 font-medium text-foreground max-w-[220px]">
                      <div className="truncate" title={item.razao_social}>{item.razao_social}</div>
                      {item.nome_fantasia && <div className="text-xs text-slate-500 truncate" title={item.nome_fantasia}>{item.nome_fantasia}</div>}
                    </td>
                    <td className="px-4 py-3 font-mono text-xs text-slate-500">{item.cnpj}</td>
                    <td className="px-4 py-3 text-xs text-slate-500 max-w-[200px] truncate">{item.endereco}</td>
                    <td className="px-4 py-3 text-xs text-slate-500 max-w-[120px] truncate" title={item.codigo_terceiros || ''}>{item.codigo_terceiros || '-'}</td>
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
                              title="Inativar"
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
      <AppDrawer
        open={modalOpen}
        onClose={closeModal}
        title={editingId ? 'Editar Cliente' : 'Novo Cliente'}
        description="Preencha os dados e vínculos do cliente"
        size="xl"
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

              <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
                {/* Razão Social */}
                <div className="sm:col-span-2">
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Razão Social *</label>
                  <input
                    type="text"
                    value={form.razao_social}
                    onChange={e => setForm(f => ({ ...f, razao_social: e.target.value }))}
                    placeholder="Ex: Empresa Exemplo SA"
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
                  />
                </div>

                {/* Nome Fantasia */}
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Nome Fantasia</label>
                  <input
                    type="text"
                    value={form.nome_fantasia}
                    onChange={e => setForm(f => ({ ...f, nome_fantasia: e.target.value }))}
                    placeholder="Ex: Exemplo"
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
                  />
                </div>

                {/* CNPJ */}
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">CNPJ *</label>
                  <input
                    type="text"
                    value={form.cnpj}
                    onChange={e => setForm(f => ({ ...f, cnpj: maskCNPJ(e.target.value) }))}
                    placeholder="Ex: 12.345.678/0001-95"
                    maxLength={18}
                    inputMode="numeric"
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
                  />
                </div>

                {/* Endereço */}
                <div className="sm:col-span-2">
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Endereço *</label>
                  <input
                    type="text"
                    value={form.endereco}
                    onChange={e => setForm(f => ({ ...f, endereco: e.target.value }))}
                    placeholder="Ex: Rua das Flores, 100, São Paulo - SP"
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
                  />
                </div>

                {/* Código de Terceiros */}
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Código de Terceiros</label>
                  <input
                    type="text"
                    value={form.codigo_terceiros}
                    onChange={e => setForm(f => ({ ...f, codigo_terceiros: e.target.value }))}
                    placeholder="Ex: CLI-001"
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
                  />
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
              </div>

              {/* Projetos vinculados — somente leitura */}
              <div>
                <div className="flex items-center gap-2 mb-1.5">
                  <label className="block text-xs font-semibold text-slate-700 tracking-wide">Projetos vinculados</label>
                  <span className="text-[10px] text-amber-700 bg-amber-50 border border-amber-200 rounded px-1.5 py-0.5 font-medium">Gerenciado no cadastro do Projeto</span>
                </div>
                {form.projetoIds.length === 0 ? (
                  <p className="text-xs text-slate-500 italic">Nenhum projeto vinculado. Para vincular, acesse o cadastro do Projeto.</p>
                ) : (
                  <div className="max-h-36 overflow-y-auto border border-border rounded-lg p-2 space-y-1 bg-slate-50">
                    {projetos.filter(p => form.projetoIds.includes(p.id)).map(p => (
                      <div key={p.id} className="flex items-center gap-2 text-xs p-1 text-slate-600">
                        <span className="font-mono text-muted-foreground">{p.codigo_projeto}</span>
                        <span className="text-foreground">{p.nome_projeto}</span>
                      </div>
                    ))}
                  </div>
                )}
              </div>

              {/* Contratos vinculados */}
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Contratos vinculados</label>
                {form.projetoIds.length === 0 ? (
                  <p className="text-xs text-slate-500 italic">Os contratos disponíveis dependem dos projetos vinculados ao cliente. Vínculos são gerenciados no cadastro do Projeto.</p>
                ) : availableContratos.length === 0 ? (
                  <p className="text-xs text-slate-500 italic">Nenhum contrato ativo para os projetos selecionados.</p>
                ) : (
                  <div className="max-h-36 overflow-y-auto border border-border rounded-lg p-2 space-y-1 bg-white">
                    {availableContratos.map(c => (
                      <label key={c.id} className="flex items-center gap-2 text-xs cursor-pointer hover:bg-secondary/50 p-1 rounded">
                        <input
                          type="checkbox"
                          checked={form.contratoIds.includes(c.id)}
                          onChange={e => handleContratoToggle(c.id, e.target.checked)}
                          className="rounded"
                        />
                        <span className="font-mono text-foreground">{c.numero_contrato}</span>
                        <span className={`px-1.5 py-0.5 text-[10px] rounded-full ${c.tipo === 'CONTRATO' ? 'bg-violet-100 text-violet-700' : 'bg-amber-100 text-amber-700'}`}>
                          {c.tipo}
                        </span>
                      </label>
                    ))}
                  </div>
                )}
              </div>
            </div>
      </AppDrawer>
    </div>
  );
};

