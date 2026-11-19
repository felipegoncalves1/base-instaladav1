import React, { useCallback, useEffect, useState } from 'react';
import { useSearchParams, useNavigate } from 'react-router-dom';
import { Plus, Pencil, Trash2, Search, Check, BookOpen } from 'lucide-react';
import { Pagination } from '../components/ui/Pagination';
import { useAuth } from '../context/AuthContext';
import { Toast } from '../components/ui/Toast';
import { AppModal } from '../components/AppModal';
import { ConfirmDialog as AppConfirmDialog } from '../components/ConfirmDialog';
import type { ToastType } from '../components/ui/Toast';
import { contratosService } from '../services/contratosService';
import type { Contrato, CreateContratoPayload, UpdateContratoPayload } from '../services/contratosService';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import { FavoritePageButton } from '../components/FavoritePageButton';
import { projetosService } from '../services/projetosService';
import type { Projeto } from '../services/projetosService';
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
  projeto_id: string;
  numero_contrato: string;
  tipo: string;
  descricao: string;
  data_inicio: string;
  data_fim: string;
  status: string;
}

const emptyForm: FormState = {
  projeto_id: '',
  numero_contrato: '',
  tipo: 'CONTRATO',
  descricao: '',
  data_inicio: '',
  data_fim: '',
  status: 'ATIVO'
};

const STATUSES = ['ATIVO', 'INATIVO', 'ENCERRADO', 'CANCELADO'];
const TIPOS = ['CONTRATO', 'ADITIVO'];

// â”€â”€â”€ sub-components â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

// â”€â”€â”€ status badge â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

function statusBadgeClass(status: string): string {
  if (status === 'ATIVO') return 'bg-green-100 text-green-700';
  if (status === 'CANCELADO') return 'bg-red-100 text-red-700';
  if (status === 'INATIVO') return 'bg-slate-100 text-slate-600';
  if (status === 'ENCERRADO') return 'bg-blue-100 text-blue-700';
  return 'bg-amber-100 text-amber-700';
}

function tipoBadgeClass(tipo: string): string {
  if (tipo === 'CONTRATO') return 'bg-violet-100 text-violet-700';
  return 'bg-amber-100 text-amber-700';
}

// â”€â”€â”€ main component â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

export const Contratos: React.FC = () => {
  const { activeBU } = useAuth();
  const perm = useModulePermission('contratos');
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();

  const [items, setItems] = useState<Contrato[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const pageSize = 10;

  const [search, setSearch] = useState('');
  const [filterStatus, setFilterStatus] = useState('');
  const [filterTipo, setFilterTipo] = useState('');
  const [filterProjetoId, setFilterProjetoId] = useState('');
  const [filterDataInicio, setFilterDataInicio] = useState('');
  const [filterDataFim, setFilterDataFim] = useState('');

  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const [projetos, setProjetos] = useState<Projeto[]>([]);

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
      const res = await projetosService.list({ status: 'ATIVO', pageSize: 100 });
      const result = res.data?.data;
      setProjetos(result?.data ?? []);
    } catch {
      setProjetos([]);
    }
  }, [buId]);

  const loadContratos = useCallback(async () => {
    if (!buId) return;
    setLoading(true);
    setError(null);
    try {
      const res = await contratosService.list({
        page,
        pageSize,
        search: search || undefined,
        status: filterStatus || undefined,
        tipo: filterTipo || undefined,
        projeto_id: filterProjetoId ? Number(filterProjetoId) : undefined,
        data_inicio: filterDataInicio || undefined,
        data_fim: filterDataFim || undefined
      });
      const result = res.data?.data;
      setItems(result?.data ?? []);
      setTotal(result?.total ?? 0);
    } catch {
      setError('Erro ao carregar contratos.');
    } finally {
      setLoading(false);
    }
  }, [buId, page, search, filterStatus, filterTipo, filterProjetoId, filterDataInicio, filterDataFim]);

  useEffect(() => {
    setPage(1);
  }, [buId, search, filterStatus, filterTipo, filterProjetoId, filterDataInicio, filterDataFim]);

  useEffect(() => {
    loadContratos();
  }, [loadContratos]);

  useEffect(() => {
    loadProjetos();
  }, [loadProjetos]);

  useEffect(() => {
    if (searchParams.get('action') === 'new' && perm.canCreate) openCreate();
  }, []); // eslint-disable-line react-hooks/exhaustive-deps

  const openCreate = () => {
    setEditingId(null);
    setForm(emptyForm);
    setFormError(null);
    setModalOpen(true);
  };

  const openEdit = (item: Contrato) => {
    setEditingId(item.id);
    setForm({
      projeto_id: String(item.projeto_id),
      numero_contrato: item.numero_contrato,
      tipo: item.tipo,
      descricao: item.descricao ?? '',
      data_inicio: item.data_inicio ? item.data_inicio.substring(0, 10) : '',
      data_fim: item.data_fim ? item.data_fim.substring(0, 10) : '',
      status: item.status
    });
    setFormError(null);
    setModalOpen(true);
  };

  const closeModal = () => {
    setModalOpen(false);
    setEditingId(null);
    setForm(emptyForm);
    setFormError(null);
  };

  const handleSave = async () => {
    if (!form.projeto_id) { setFormError('Projeto é obrigatório.'); return; }
    if (!form.numero_contrato.trim()) { setFormError('Número do contrato é obrigatório.'); return; }
    if (!form.tipo) { setFormError('Tipo é obrigatório.'); return; }
    if (form.data_inicio && form.data_fim && form.data_fim < form.data_inicio) {
      setFormError('Data de fim deve ser maior ou igual à data de início.');
      return;
    }

    setSaving(true);
    setFormError(null);
    try {
      if (editingId) {
        const payload: UpdateContratoPayload = {
          projeto_id: Number(form.projeto_id),
          numero_contrato: form.numero_contrato.trim(),
          tipo: form.tipo,
          descricao: form.descricao.trim() || undefined,
          data_inicio: form.data_inicio || undefined,
          data_fim: form.data_fim || undefined,
          status: form.status
        };
        await contratosService.update(editingId, payload);
        addToast('success', 'Contrato atualizado com sucesso.');
      } else {
        const payload: CreateContratoPayload = {
          projeto_id: Number(form.projeto_id),
          numero_contrato: form.numero_contrato.trim(),
          tipo: form.tipo,
          descricao: form.descricao.trim() || undefined,
          data_inicio: form.data_inicio || undefined,
          data_fim: form.data_fim || undefined,
          status: form.status
        };
        await contratosService.create(payload);
        addToast('success', 'Contrato criado com sucesso.');
      }
      closeModal();
      loadContratos();
    } catch (err: any) {
      setFormError(err?.response?.data?.error || 'Erro ao salvar contrato.');
    } finally {
      setSaving(false);
    }
  };

  const handleDelete = (item: Contrato) => {
    setConfirmId(item.id);
    setConfirmName(item.numero_contrato);
  };

  const confirmDelete = async () => {
    if (!confirmId) return;
    try {
      await contratosService.delete(confirmId);
      addToast('success', 'Contrato cancelado com sucesso.');
      loadContratos();
    } catch (err: any) {
      addToast('error', err?.response?.data?.error || 'Erro ao cancelar contrato.');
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
        <p className="mt-2 text-sm text-muted-foreground">Selecione uma BU no menu superior para acessar o módulo de Contratos.</p>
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
        message={`Deseja cancelar o contrato "${confirmName}"? Esta ação não pode ser desfeita.`}
        onConfirm={confirmDelete}
        onCancel={() => { setConfirmId(null); setConfirmName(''); }}
      />

      {/* Header */}
      <div className="flex items-center justify-between">
        <div className="flex items-center gap-3">
          <div>
            <h1 className="text-xl font-bold text-slate-800">Contratos e Aditivos</h1>
            <p className="text-sm text-slate-500 mt-0.5">Gerenciamento de contratos e aditivos da Business Unit ativa</p>
          </div>
          <FavoritePageButton moduleName="contratos" favoriteKey="contratos" label="Contratos" route="/contratos" icon="file-text" />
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
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-6 gap-3">
        <div className="relative xl:col-span-2">
          <Search className="absolute left-3 top-1/2 -translate-y-1/2 w-4 h-4 text-muted-foreground" />
          <input
            type="text"
            placeholder="Buscar por número, descrição ou projeto..."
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

        <select
          value={filterTipo}
          onChange={e => setFilterTipo(e.target.value)}
          className="px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 text-slate-700"
        >
          <option value="">Todos os tipos</option>
          {TIPOS.map(t => <option key={t} value={t}>{t}</option>)}
        </select>

        <SearchableSelect
          options={projetos.map(p => ({ value: String(p.id), label: `${p.codigo_projeto} — ${p.nome_projeto}` }))}
          value={filterProjetoId}
          onChange={setFilterProjetoId}
          placeholder="Todos os projetos"
          emptyLabel="Todos os projetos"
        />

        <div className="flex gap-2">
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
          <SkeletonTable rows={6} columns={6} className="border-0 rounded-none shadow-none" />
        ) : error ? (
          <div className="p-8 text-center text-sm text-red-500">{error}</div>
        ) : items.length === 0 ? (
          <div className="p-8 text-center text-sm text-muted-foreground">Nenhum contrato encontrado para os filtros aplicados.</div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead className="border-b border-border bg-slate-50">
                <tr>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Número</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Tipo</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Projeto</th>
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
                    <td className="px-4 py-3 font-mono text-xs font-medium text-foreground max-w-[160px] truncate" title={item.numero_contrato}>{item.numero_contrato}</td>
                    <td className="px-4 py-3">
                      <span className={`inline-flex px-2 py-0.5 text-[11px] font-semibold rounded-full ${tipoBadgeClass(item.tipo)}`}>
                        {item.tipo}
                      </span>
                    </td>
                    <td className="px-4 py-3 text-muted-foreground">
                      <span className="font-mono text-xs">{item.projeto_codigo}</span>
                      {item.projeto_nome && <span className="ml-1 text-foreground">{item.projeto_nome}</span>}
                    </td>
                    <td className="px-4 py-3 text-muted-foreground">{item.data_inicio ? item.data_inicio.substring(0, 10) : '-'}</td>
                    <td className="px-4 py-3 text-muted-foreground">{item.data_fim ? item.data_fim.substring(0, 10) : '-'}</td>
                    <td className="px-4 py-3">
                      <span className={`inline-flex px-2 py-0.5 text-[11px] font-semibold rounded-full ${statusBadgeClass(item.status)}`}>
                        {item.status}
                      </span>
                    </td>
                    {(perm.canRead || perm.canUpdate || perm.canDelete) && (
                      <td className="px-4 py-3">
                        <div className="flex items-center justify-end gap-1">
                          {perm.canRead && (
                            <button
                              type="button"
                              title="Ver dossiê"
                              onClick={() => navigate(`/contratos/${item.id}/dossie`)}
                              className="p-1.5 text-muted-foreground hover:text-green-700 hover:bg-green-50 rounded-md transition"
                            >
                              <BookOpen className="w-3.5 h-3.5" />
                            </button>
                          )}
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
        title={editingId ? 'Editar Contrato' : 'Novo Contrato / Aditivo'}
        description="Preencha os dados do contrato"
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

              {/* Projeto */}
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Projeto *</label>
                <SearchableSelect
                  options={projetos.map(p => ({ value: String(p.id), label: `${p.codigo_projeto} — ${p.nome_projeto}` }))}
                  value={form.projeto_id}
                  onChange={v => setForm(f => ({ ...f, projeto_id: v }))}
                  placeholder="Selecione um projeto"
                  emptyLabel="Nenhum projeto encontrado"
                />
              </div>

              {/* Número */}
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Número do Contrato *</label>
                <input
                  type="text"
                  value={form.numero_contrato}
                  onChange={e => setForm(f => ({ ...f, numero_contrato: e.target.value }))}
                  placeholder="Ex: CTR-2026-001"
                  className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
                />
              </div>

              {/* Tipo */}
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Tipo *</label>
                <select
                  value={form.tipo}
                  onChange={e => setForm(f => ({ ...f, tipo: e.target.value }))}
                  className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
                >
                  {TIPOS.map(t => <option key={t} value={t}>{t}</option>)}
                </select>
              </div>

              {/* Descrição */}
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Descrição</label>
                <textarea
                  value={form.descricao}
                  onChange={e => setForm(f => ({ ...f, descricao: e.target.value }))}
                  placeholder="Descrição do contrato (opcional)"
                  rows={3}
                  className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400 resize-none"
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
            </div>
      </AppModal>
    </div>
  );
};

