import React, { useCallback, useEffect, useState } from 'react';
import { useSearchParams, useNavigate } from 'react-router-dom';
import { Plus, Pencil, Trash2, Search, Check, BookOpen } from 'lucide-react';
import { Pagination } from '../components/ui/Pagination';
import { useAuth } from '../context/AuthContext';
import { Toast } from '../components/ui/Toast';
import { AppDrawer } from '../components/AppDrawer';
import { ConfirmDialog as AppConfirmDialog } from '../components/ConfirmDialog';
import type { ToastType } from '../components/ui/Toast';
import { ativosService } from '../services/ativosService';
import type { Ativo, CreateAtivoPayload, UpdateAtivoPayload } from '../services/ativosService';
import { fabricantesService, tecnologiasService, tiposAtivoService, modelosAtivoService } from '../services/cadastrosService';
import type { SimpleItem, ModeloAtivo } from '../services/cadastrosService';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import { FavoritePageButton } from '../components/FavoritePageButton';
import { SearchableSelect } from '../components/SearchableSelect';
import type { SearchableSelectOption } from '../components/SearchableSelect';

// ─── types ────────────────────────────────────────────────────────────────────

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

interface FormState {
  descricao: string;
  codigo_terceiros: string;
  numero_serie: string;
  numero_serie_logico: string;
  patrimonio: string;
  modelo_id: string;
  status: string;
}

interface DerivedModelInfo {
  fabricante_nome: string;
  fabricante_codigo_terceiros: string | null;
  tecnologia_nome: string | null;
  tecnologia_codigo_terceiros: string | null;
  tipo_ativo_nome: string;
  tipo_ativo_codigo_terceiros: string | null;
  part_number: string | null;
  codigo_terceiros: string | null;
}

const emptyForm: FormState = {
  descricao: '',
  codigo_terceiros: '',
  numero_serie: '',
  numero_serie_logico: '',
  patrimonio: '',
  modelo_id: '',
  status: 'ATIVO',
};

const emptyDerived: DerivedModelInfo = {
  fabricante_nome: '',
  fabricante_codigo_terceiros: null,
  tecnologia_nome: null,
  tecnologia_codigo_terceiros: null,
  tipo_ativo_nome: '',
  tipo_ativo_codigo_terceiros: null,
  part_number: null,
  codigo_terceiros: null,
};

const STATUSES = ['ATIVO', 'BAIXADO', 'INATIVO', 'EM_MANUTENCAO', 'DESCARTADO'];

// ─── main component ───────────────────────────────────────────────────────────

export const Ativos: React.FC = () => {
  const { activeBU } = useAuth();
  const perm = useModulePermission('ativos');
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();

  const [items, setItems] = useState<Ativo[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const pageSize = 10;

  const [search, setSearch] = useState('');
  const [filterStatus, setFilterStatus] = useState('');
  const [filterFabricante, setFilterFabricante] = useState('');
  const [filterTecnologia, setFilterTecnologia] = useState('');
  const [filterTipo, setFilterTipo] = useState('');
  const [filterModelo, setFilterModelo] = useState('');

  const [fabricantes, setFabricantes] = useState<SimpleItem[]>([]);
  const [tecnologias, setTecnologias] = useState<SimpleItem[]>([]);
  const [tiposAtivo, setTiposAtivo] = useState<SimpleItem[]>([]);
  const [modelos, setModelos] = useState<ModeloAtivo[]>([]);

  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const [modalOpen, setModalOpen] = useState(false);
  const [editingId, setEditingId] = useState<number | null>(null);
  const [form, setForm] = useState<FormState>(emptyForm);
  const [derived, setDerived] = useState<DerivedModelInfo>(emptyDerived);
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

  const loadCombos = useCallback(async () => {
    if (!buId) return;
    try {
      const [fabRes, tecRes, taRes, modRes] = await Promise.all([
        fabricantesService.list({ status: 'ATIVO', pageSize: 200 }),
        tecnologiasService.list({ status: 'ATIVO', pageSize: 200 }),
        tiposAtivoService.list({ status: 'ATIVO', pageSize: 200 }),
        modelosAtivoService.list({ status: 'ATIVO', pageSize: 200 })
      ]);
      setFabricantes((fabRes.data?.data?.data as SimpleItem[]) ?? []);
      setTecnologias((tecRes.data?.data?.data as SimpleItem[]) ?? []);
      setTiposAtivo((taRes.data?.data?.data as SimpleItem[]) ?? []);
      setModelos((modRes.data?.data?.data as ModeloAtivo[]) ?? []);
    } catch {
      // silently ignore — combos are optional
    }
  }, [buId]);

  const loadAtivos = useCallback(async () => {
    if (!buId) return;
    setLoading(true);
    setError(null);
    try {
      const res = await ativosService.list({
        page,
        pageSize,
        search: search || undefined,
        status: filterStatus || undefined,
        fabricante_id: filterFabricante ? Number(filterFabricante) : undefined,
        tecnologia_id: filterTecnologia ? Number(filterTecnologia) : undefined,
        tipo_ativo_id: filterTipo ? Number(filterTipo) : undefined,
        modelo_id: filterModelo ? Number(filterModelo) : undefined
      });
      const result = res.data?.data;
      setItems(result?.data ?? []);
      setTotal(result?.total ?? 0);
    } catch {
      setError('Erro ao carregar ativos.');
    } finally {
      setLoading(false);
    }
  }, [buId, page, search, filterStatus, filterFabricante, filterTecnologia, filterTipo, filterModelo]);

  useEffect(() => { loadCombos(); }, [loadCombos]);
  useEffect(() => { setPage(1); }, [buId, search, filterStatus, filterFabricante, filterTecnologia, filterTipo, filterModelo]);
  useEffect(() => { loadAtivos(); }, [loadAtivos]);

  useEffect(() => {
    if (searchParams.get('action') === 'new' && perm.canCreate) openCreate();
  }, []); // eslint-disable-line react-hooks/exhaustive-deps

  function resolveModeloDerived(modeloId: string): DerivedModelInfo {
    if (!modeloId) return emptyDerived;
    const m = modelos.find(x => String(x.id) === modeloId);
    if (!m) return emptyDerived;
    return {
      fabricante_nome: m.fabricante_nome ?? '',
      fabricante_codigo_terceiros: m.fabricante_codigo_terceiros ?? null,
      tecnologia_nome: m.tecnologia_nome ?? null,
      tecnologia_codigo_terceiros: m.tecnologia_codigo_terceiros ?? null,
      tipo_ativo_nome: m.tipo_ativo_nome ?? '',
      tipo_ativo_codigo_terceiros: m.tipo_ativo_codigo_terceiros ?? null,
      part_number: m.part_number ?? null,
      codigo_terceiros: m.codigo_terceiros ?? null,
    };
  }

  const openCreate = () => {
    setEditingId(null);
    setForm(emptyForm);
    setDerived(emptyDerived);
    setFormError(null);
    setModalOpen(true);
  };

  const openEdit = (item: Ativo) => {
    setEditingId(item.id);
    const newForm: FormState = {
      descricao: item.descricao,
      codigo_terceiros: item.codigo_terceiros ?? '',
      numero_serie: item.numero_serie ?? '',
      numero_serie_logico: item.numero_serie_logico ?? '',
      patrimonio: item.patrimonio ?? '',
      modelo_id: String(item.modelo_id ?? ''),
      status: item.status,
    };
    setForm(newForm);
    setDerived(resolveModeloDerived(String(item.modelo_id ?? '')));
    setFormError(null);
    setModalOpen(true);
  };

  const closeModal = () => {
    setModalOpen(false);
    setEditingId(null);
    setForm(emptyForm);
    setDerived(emptyDerived);
    setFormError(null);
  };

  const handleModeloChange = (v: string) => {
    setForm(f => ({ ...f, modelo_id: v }));
    setDerived(resolveModeloDerived(v));
  };

  const handleSave = async () => {
    if (!form.descricao.trim()) { setFormError('Descrição é obrigatória.'); return; }
    if (!form.modelo_id) { setFormError('Modelo é obrigatório.'); return; }

    setSaving(true);
    setFormError(null);
    try {
      if (editingId) {
        const payload: UpdateAtivoPayload = {
          descricao: form.descricao.trim(),
          modelo_id: Number(form.modelo_id),
          codigo_terceiros: form.codigo_terceiros.trim() || undefined,
          numero_serie: form.numero_serie.trim() || undefined,
          numero_serie_logico: form.numero_serie_logico.trim() || undefined,
          patrimonio: form.patrimonio.trim() || undefined,
          status: form.status,
        };
        await ativosService.update(editingId, payload);
        addToast('success', 'Ativo atualizado com sucesso.');
      } else {
        const payload: CreateAtivoPayload = {
          descricao: form.descricao.trim(),
          modelo_id: Number(form.modelo_id),
          codigo_terceiros: form.codigo_terceiros.trim() || undefined,
          numero_serie: form.numero_serie.trim() || undefined,
          numero_serie_logico: form.numero_serie_logico.trim() || undefined,
          patrimonio: form.patrimonio.trim() || undefined,
        };
        await ativosService.create(payload);
        addToast('success', 'Ativo criado com sucesso.');
      }
      closeModal();
      loadAtivos();
    } catch (err: any) {
      setFormError(err?.response?.data?.error || 'Erro ao salvar ativo.');
    } finally {
      setSaving(false);
    }
  };

  const handleDelete = (item: Ativo) => {
    setConfirmId(item.id);
    setConfirmName(item.descricao);
  };

  const confirmDelete = async () => {
    if (!confirmId) return;
    try {
      await ativosService.delete(confirmId);
      addToast('success', 'Ativo baixado com sucesso.');
      loadAtivos();
    } catch (err: any) {
      addToast('error', err?.response?.data?.error || 'Erro ao inativar ativo.');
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
        <p className="mt-2 text-sm text-muted-foreground">Selecione uma BU no menu superior para acessar o módulo de Ativos.</p>
      </div>
    );
  }

  const modeloOptions: SearchableSelectOption[] = modelos.map(m => ({
    value: String(m.id),
    label: `${m.nome}${m.part_number ? ` [${m.part_number}]` : ''}${m.fabricante_nome ? ` (${m.fabricante_nome})` : ''}`,
  }));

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
        message={`Deseja inativar o ativo "${confirmName}"? Esta ação não pode ser desfeita.`}
        onConfirm={confirmDelete}
        onCancel={() => { setConfirmId(null); setConfirmName(''); }}
      />

      {/* Header */}
      <div className="flex items-center justify-between">
        <div className="flex items-center gap-3">
          <div>
            <h1 className="text-xl font-bold text-slate-800">Ativos</h1>
            <p className="text-sm text-slate-500 mt-0.5">Gerenciamento de ativos da Business Unit ativa</p>
          </div>
          <FavoritePageButton moduleName="ativos" favoriteKey="ativos" label="Ativos" route="/ativos" icon="hard-drive" />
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
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4 gap-3">
        <div className="relative">
          <Search className="absolute left-3 top-1/2 -translate-y-1/2 w-4 h-4 text-muted-foreground" />
          <input
            type="text"
            placeholder="Descrição, serial, patrimônio, part number..."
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
          options={fabricantes.map(f => ({ value: String(f.id), label: f.nome }))}
          value={filterFabricante}
          onChange={setFilterFabricante}
          placeholder="Todos os fabricantes"
          emptyLabel="Todos os fabricantes"
        />

        <SearchableSelect
          options={tecnologias.map(t => ({ value: String(t.id), label: t.nome }))}
          value={filterTecnologia}
          onChange={setFilterTecnologia}
          placeholder="Todas as tecnologias"
          emptyLabel="Todas as tecnologias"
        />

        <SearchableSelect
          options={tiposAtivo.map(t => ({ value: String(t.id), label: t.nome }))}
          value={filterTipo}
          onChange={setFilterTipo}
          placeholder="Todos os tipos"
          emptyLabel="Todos os tipos"
        />

        <SearchableSelect
          options={modelos.map(m => ({ value: String(m.id), label: m.nome }))}
          value={filterModelo}
          onChange={setFilterModelo}
          placeholder="Todos os modelos"
          emptyLabel="Todos os modelos"
        />
      </div>

      {/* Table */}
      <div className="rounded-xl border border-border bg-white overflow-hidden shadow-sm">
        {loading ? (
          <SkeletonTable rows={6} columns={5} className="border-0 rounded-none shadow-none" />
        ) : error ? (
          <div className="p-8 text-center text-sm text-red-500">{error}</div>
        ) : items.length === 0 ? (
          <div className="p-8 text-center text-sm text-muted-foreground">Nenhum ativo encontrado para os filtros aplicados.</div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead className="border-b border-border bg-slate-50">
                <tr>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Descrição</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Fabricante</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Modelo</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">N° Série</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Patrimônio</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Localidade Atual</th>
                  <th className="text-left px-4 py-3 text-[10px] font-bold text-slate-500 uppercase tracking-widest">Status</th>
                  {(perm.canUpdate || perm.canDelete) && (
                    <th className="text-right px-4 py-3 text-xs font-semibold text-muted-foreground uppercase tracking-wider">Ações</th>
                  )}
                </tr>
              </thead>
              <tbody className="divide-y divide-border">
                {items.map(item => (
                  <tr key={item.id} className="hover:bg-slate-50/80 transition">
                    <td className="px-4 py-3 font-medium text-foreground">{item.descricao}</td>
                    <td className="px-4 py-3 text-muted-foreground">{item.fabricante_nome ?? '-'}</td>
                    <td className="px-4 py-3 text-muted-foreground">
                      <span>{item.modelo_nome ?? '-'}</span>
                      {item.modelo_part_number && (
                        <span className="ml-1.5 font-mono text-[10px] bg-blue-50 text-blue-600 px-1.5 py-0.5 rounded">
                          {item.modelo_part_number}
                        </span>
                      )}
                    </td>
                    <td className="px-4 py-3 text-muted-foreground">
                      <span>{item.numero_serie ?? '-'}</span>
                      {item.numero_serie_logico && (
                        <span className="block text-[11px] text-slate-400 leading-tight mt-0.5" title="N° Série Lógico">SNL: {item.numero_serie_logico}</span>
                      )}
                    </td>
                    <td className="px-4 py-3 text-muted-foreground">{item.patrimonio ?? '-'}</td>
                    <td className="px-4 py-3 text-muted-foreground max-w-[140px] truncate" title={item.localidade_atual_nome ?? undefined}>{item.localidade_atual_nome ?? '-'}</td>
                    <td className="px-4 py-3">
                      <span className={`inline-flex px-2 py-0.5 text-[11px] font-semibold rounded-full ${
                        item.status === 'ATIVO' ? 'bg-green-100 text-green-700' :
                        item.status === 'BAIXADO' || item.status === 'DESCARTADO' ? 'bg-red-100 text-red-700' :
                        item.status === 'INATIVO' ? 'bg-slate-100 text-slate-600' :
                        'bg-amber-100 text-amber-700'
                      }`}>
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
                              onClick={() => navigate(`/ativos/${item.id}/dossie`)}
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

      {/* Drawer form */}
      <AppDrawer
        open={modalOpen}
        onClose={closeModal}
        title={editingId ? 'Editar Ativo' : 'Novo Ativo'}
        description="Preencha os dados do ativo"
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
        <div className="space-y-5">
          {formError && (
            <div className="rounded-lg border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-600">
              {formError}
            </div>
          )}

          {/* Descrição */}
          <div>
            <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Descrição *</label>
            <input
              type="text"
              value={form.descricao}
              onChange={e => setForm(f => ({ ...f, descricao: e.target.value }))}
              placeholder="Descrição do ativo"
              className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
            />
          </div>

          {/* Modelo — primary field */}
          <div>
            <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Modelo *</label>
            <SearchableSelect
              options={modeloOptions}
              value={form.modelo_id}
              onChange={handleModeloChange}
              placeholder="Selecione o modelo"
              emptyLabel="Nenhum modelo disponível"
            />
            <p className="text-[11px] text-slate-400 mt-1">
              Fabricante, tipo e tecnologia são derivados do modelo selecionado.
            </p>
          </div>

          {/* Derived model info — read only */}
          {form.modelo_id && (
            <div className="rounded-lg border border-slate-200 bg-slate-50 px-4 py-3 space-y-2">
              <p className="text-[10px] font-bold text-slate-500 uppercase tracking-widest mb-2">Dados do Modelo</p>
              <div className="grid grid-cols-2 gap-x-4 gap-y-2 text-xs">
                <div>
                  <span className="text-slate-400 block">Fabricante</span>
                  <span className="font-medium text-slate-700">{derived.fabricante_nome || '—'}</span>
                  {derived.fabricante_codigo_terceiros && (
                    <span className="ml-1.5 font-mono text-[10px] bg-slate-200 text-slate-600 px-1 rounded">{derived.fabricante_codigo_terceiros}</span>
                  )}
                </div>
                <div>
                  <span className="text-slate-400 block">Tipo de Ativo</span>
                  <span className="font-medium text-slate-700">{derived.tipo_ativo_nome || '—'}</span>
                  {derived.tipo_ativo_codigo_terceiros && (
                    <span className="ml-1.5 font-mono text-[10px] bg-slate-200 text-slate-600 px-1 rounded">{derived.tipo_ativo_codigo_terceiros}</span>
                  )}
                </div>
                <div>
                  <span className="text-slate-400 block">Tecnologia</span>
                  <span className="font-medium text-slate-700">{derived.tecnologia_nome || '—'}</span>
                  {derived.tecnologia_codigo_terceiros && (
                    <span className="ml-1.5 font-mono text-[10px] bg-slate-200 text-slate-600 px-1 rounded">{derived.tecnologia_codigo_terceiros}</span>
                  )}
                </div>
                {derived.part_number && (
                  <div>
                    <span className="text-slate-400 block">Part Number</span>
                    <span className="font-mono font-medium text-blue-700">{derived.part_number}</span>
                  </div>
                )}
                {derived.codigo_terceiros && (
                  <div>
                    <span className="text-slate-400 block">Código de Terceiros (Modelo)</span>
                    <span className="font-mono font-medium text-slate-700">{derived.codigo_terceiros}</span>
                  </div>
                )}
              </div>
            </div>
          )}

          {/* Número de Série + N° de Série Lógico */}
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Número de Série</label>
              <input
                type="text"
                value={form.numero_serie}
                onChange={e => setForm(f => ({ ...f, numero_serie: e.target.value }))}
                placeholder="N° de série (opcional)"
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
              />
            </div>
            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">N° de Série Lógico</label>
              <input
                type="text"
                value={form.numero_serie_logico}
                onChange={e => setForm(f => ({ ...f, numero_serie_logico: e.target.value }))}
                placeholder="SN lógico (opcional)"
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
              />
            </div>
          </div>

          {/* Patrimônio */}
          <div>
            <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Patrimônio</label>
            <input
              type="text"
              value={form.patrimonio}
              onChange={e => setForm(f => ({ ...f, patrimonio: e.target.value }))}
              placeholder="Patrimônio (opcional)"
              className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
            />
          </div>

          {/* Código de Terceiros (do ativo — editável) */}
          <div>
            <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Código de Terceiros</label>
            <input
              type="text"
              value={form.codigo_terceiros}
              onChange={e => setForm(f => ({ ...f, codigo_terceiros: e.target.value }))}
              placeholder="Código em sistema externo (opcional)"
              className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400 font-mono"
            />
          </div>

          {/* Status — only on edit */}
          {editingId && (
            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Status</label>
              <select
                value={form.status}
                onChange={e => setForm(f => ({ ...f, status: e.target.value }))}
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60"
              >
                {STATUSES.map(s => <option key={s} value={s}>{s}</option>)}
              </select>
            </div>
          )}
        </div>
      </AppDrawer>
    </div>
  );
};
