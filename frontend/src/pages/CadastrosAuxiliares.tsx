import React, { useCallback, useEffect, useState } from 'react';
import { useParams } from 'react-router-dom';
import { Plus, Pencil, Trash2, Search, Check } from 'lucide-react';
import { Pagination } from '../components/ui/Pagination';
import { useAuth } from '../context/AuthContext';
import { FavoritePageButton } from '../components/FavoritePageButton';
import { Toast } from '../components/ui/Toast';
import { AppModal } from '../components/AppModal';
import { ConfirmDialog as AppConfirmDialog } from '../components/ConfirmDialog';
import type { ToastType } from '../components/ui/Toast';
import {
  fabricantesService,
  tecnologiasService,
  tiposAtivoService,
  modelosAtivoService,
} from '../services/cadastrosService';
import type { SimpleItem, ModeloAtivo, ListModelosParams } from '../services/cadastrosService';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import { SearchableSelect } from '../components/SearchableSelect';

// ─── types ────────────────────────────────────────────────────────────────────

type TabKey = 'fabricantes' | 'tecnologias' | 'tipos-ativo' | 'modelos-ativo';

const TAB_INFO: Record<TabKey, { title: string; subtitle: string; moduleName: string; route: string; icon: string }> = {
  'fabricantes':    { title: 'Fabricantes',      subtitle: 'Gerencie os fabricantes de equipamentos cadastrados no sistema.', moduleName: 'fabricantes',  route: '/cadastros/fabricantes',   icon: 'box' },
  'tecnologias':    { title: 'Tecnologias',      subtitle: 'Gerencie as tecnologias associadas aos equipamentos.',           moduleName: 'tecnologias',  route: '/cadastros/tecnologias',   icon: 'cpu' },
  'tipos-ativo':    { title: 'Tipos de Ativo',   subtitle: 'Gerencie os tipos de ativo disponíveis para cadastro.',          moduleName: 'tipos_ativo',  route: '/cadastros/tipos-ativo',   icon: 'layers' },
  'modelos-ativo':  { title: 'Modelos de Ativo', subtitle: 'Gerencie os modelos de equipamento por fabricante e tecnologia.', moduleName: 'modelos_ativo', route: '/cadastros/modelos-ativo', icon: 'server' },
};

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

// ─── generic SimpleTab (Fabricantes / Tecnologias / Tipos de Ativo) ──────────

type SimpleService = typeof fabricantesService;

interface SimpleTabProps {
  moduleName: string;
  service: SimpleService;
  entityLabel: string;
  activeBUId: number | null;
  addToast: (type: ToastType['type'], message: string) => void;
}

const SimpleTab: React.FC<SimpleTabProps> = ({ moduleName, service, entityLabel, activeBUId, addToast }) => {
  const perm = useModulePermission(moduleName);

  const [items, setItems] = useState<SimpleItem[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize] = useState(10);
  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [loading, setLoading] = useState(false);

  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<SimpleItem | null>(null);
  const [formNome, setFormNome] = useState('');
  const [formCodigoTerceiros, setFormCodigoTerceiros] = useState('');
  const [formStatus, setFormStatus] = useState('ATIVO');
  const [formLoading, setFormLoading] = useState(false);

  const [deleteTarget, setDeleteTarget] = useState<SimpleItem | null>(null);

  const load = useCallback(async () => {
    if (!activeBUId) return;
    setLoading(true);
    try {
      const res = await service.list({ page, pageSize, search: search || undefined, status: statusFilter || undefined });
      if (res.data?.success) {
        setItems(res.data.data.data);
        setTotal(res.data.data.total);
      }
    } catch {
      addToast('error', `Erro ao carregar ${entityLabel.toLowerCase()}.`);
    } finally {
      setLoading(false);
    }
  }, [activeBUId, page, pageSize, search, statusFilter, service, entityLabel, addToast]);

  useEffect(() => {
    load();
  }, [load]);

  useEffect(() => {
    setPage(1);
  }, [activeBUId]);

  function openCreate() {
    setEditing(null);
    setFormNome('');
    setFormCodigoTerceiros('');
    setFormStatus('ATIVO');
    setFormOpen(true);
  }

  function openEdit(item: SimpleItem) {
    setEditing(item);
    setFormNome(item.nome);
    setFormCodigoTerceiros(item.codigo_terceiros ?? '');
    setFormStatus(item.status);
    setFormOpen(true);
  }

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    if (!formNome.trim()) {
      addToast('error', 'Nome é obrigatório.');
      return;
    }
    setFormLoading(true);
    try {
      if (editing) {
        await service.update(editing.id, {
          nome: formNome,
          status: formStatus,
          codigo_terceiros: formCodigoTerceiros || null,
        });
        addToast('success', `${entityLabel} atualizado com sucesso.`);
      } else {
        await service.create({
          nome: formNome,
          codigo_terceiros: formCodigoTerceiros || undefined,
        });
        addToast('success', `${entityLabel} criado com sucesso.`);
      }
      setFormOpen(false);
      load();
    } catch (err: any) {
      addToast('error', err?.response?.data?.error || `Erro ao salvar ${entityLabel.toLowerCase()}.`);
    } finally {
      setFormLoading(false);
    }
  }

  async function handleDelete() {
    if (!deleteTarget) return;
    try {
      await service.delete(deleteTarget.id);
      addToast('success', `${entityLabel} inativado com sucesso.`);
      setDeleteTarget(null);
      load();
    } catch (err: any) {
      addToast('error', err?.response?.data?.error || `Erro ao inativar ${entityLabel.toLowerCase()}.`);
      setDeleteTarget(null);
    }
  }

  const totalPages = Math.max(1, Math.ceil(total / pageSize));

  if (!perm.canRead) {
    return (
      <div className="rounded-xl border border-dashed border-border bg-secondary/50 px-6 py-10 text-center text-sm text-muted-foreground">
        Você não possui permissão para visualizar este módulo.
      </div>
    );
  }

  return (
    <div>
      {/* toolbar */}
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <div className="relative flex-1 min-w-[180px]">
          <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
          <input
            type="text"
            placeholder="Buscar por nome ou código..."
            value={search}
            onChange={(e) => { setSearch(e.target.value); setPage(1); }}
            className="w-full rounded-lg border border-border bg-white py-2 pl-9 pr-3 text-sm outline-none focus:ring-1 focus:ring-primary"
          />
        </div>
        <select
          value={statusFilter}
          onChange={(e) => { setStatusFilter(e.target.value); setPage(1); }}
          className="rounded-lg border border-border bg-white px-3 py-2 text-sm outline-none focus:ring-1 focus:ring-primary"
        >
          <option value="">Todos os status</option>
          <option value="ATIVO">Ativo</option>
          <option value="INATIVO">Inativo</option>
        </select>
        {perm.canCreate && (
          <button
            onClick={openCreate}
            className="flex items-center gap-2 rounded-lg bg-primary px-4 py-2 text-sm font-medium text-white hover:bg-primary/90"
          >
            <Plus className="h-4 w-4" />
            Novo
          </button>
        )}
      </div>

      {/* table */}
      {loading ? (
        <SkeletonTable rows={5} columns={5} />
      ) : items.length === 0 ? (
        <div className="rounded-xl border border-dashed border-border bg-slate-50 px-6 py-10 text-center text-sm text-muted-foreground">
          Nenhum registro encontrado.
        </div>
      ) : (
        <div className="overflow-x-auto rounded-xl border border-border">
          <table className="w-full text-sm">
            <thead className="bg-secondary text-xs font-semibold uppercase tracking-wide text-muted-foreground">
              <tr>
                <th className="px-4 py-3 text-left">Nome</th>
                <th className="px-4 py-3 text-left">Código de Terceiros</th>
                <th className="px-4 py-3 text-left">Status</th>
                <th className="px-4 py-3 text-left">Criado em</th>
                <th className="px-4 py-3 text-right">Ações</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-border bg-white">
              {items.map((item) => (
                <tr key={item.id} className="hover:bg-slate-50">
                  <td className="px-4 py-3 font-medium text-foreground">{item.nome}</td>
                  <td className="px-4 py-3 text-muted-foreground">
                    {item.codigo_terceiros ? (
                      <span className="font-mono text-xs bg-slate-100 px-2 py-0.5 rounded">{item.codigo_terceiros}</span>
                    ) : (
                      <span className="text-slate-400">—</span>
                    )}
                  </td>
                  <td className="px-4 py-3">
                    <span
                      className={`inline-flex rounded-full px-2.5 py-0.5 text-xs font-semibold ${
                        item.status === 'ATIVO'
                          ? 'bg-green-100 text-green-700'
                          : 'bg-red-100 text-red-600'
                      }`}
                    >
                      {item.status}
                    </span>
                  </td>
                  <td className="px-4 py-3 text-muted-foreground">
                    {new Date(item.created_at).toLocaleDateString('pt-BR')}
                  </td>
                  <td className="px-4 py-3 text-right">
                    <div className="flex items-center justify-end gap-2">
                      {perm.canUpdate && (
                        <button
                          onClick={() => openEdit(item)}
                          className="rounded-md p-1.5 text-muted-foreground hover:bg-secondary hover:text-foreground"
                          title="Editar"
                        >
                          <Pencil className="h-4 w-4" />
                        </button>
                      )}
                      {perm.canDelete && (
                        <button
                          onClick={() => setDeleteTarget(item)}
                          className="rounded-md p-1.5 text-muted-foreground hover:bg-red-50 hover:text-danger"
                          title="Inativar"
                        >
                          <Trash2 className="h-4 w-4" />
                        </button>
                      )}
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {/* pagination */}
      <Pagination page={page} totalPages={totalPages} total={total} pageSize={pageSize} onPageChange={setPage} showGoTo className="mt-4" />

      {/* form modal */}
      <AppModal
        open={formOpen}
        onClose={() => setFormOpen(false)}
        title={editing ? `Editar ${entityLabel}` : `Novo ${entityLabel}`}
        size="md"
        footer={
          <>
            <button type="button" onClick={() => setFormOpen(false)}
              className="px-4 py-2 text-sm font-medium text-slate-600 border border-slate-200 rounded-lg hover:bg-slate-50 transition">
              Cancelar
            </button>
            <button type="submit" form="cadastro-aux-form" disabled={formLoading}
              className="flex items-center gap-2 px-4 py-2 text-sm font-semibold text-white bg-primary rounded-lg hover:bg-primary/90 shadow-sm transition disabled:opacity-60">
              <Check className="w-3.5 h-3.5" />
              {formLoading ? 'Salvando...' : 'Salvar'}
            </button>
          </>
        }
      >
        <form id="cadastro-aux-form" onSubmit={handleSubmit} className="space-y-4">
          <div>
            <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Nome *</label>
            <input
              type="text"
              value={formNome}
              onChange={(e) => setFormNome(e.target.value)}
              placeholder={`Nome do ${entityLabel.toLowerCase()}`}
              className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
              autoFocus
            />
          </div>
          <div>
            <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Código de Terceiros</label>
            <input
              type="text"
              value={formCodigoTerceiros}
              onChange={(e) => setFormCodigoTerceiros(e.target.value)}
              placeholder="Código em sistema externo (opcional)"
              className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400 font-mono"
            />
          </div>
          {editing && (
            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Status</label>
              <select
                value={formStatus}
                onChange={(e) => setFormStatus(e.target.value)}
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60"
              >
                <option value="ATIVO">Ativo</option>
                <option value="INATIVO">Inativo</option>
              </select>
            </div>
          )}
        </form>
      </AppModal>

      {/* confirm dialog */}
      <AppConfirmDialog
        open={deleteTarget !== null}
        title="Confirmar inativação"
        message={`Deseja inativar "${deleteTarget?.nome ?? ""}"? Esta ação pode ser revertida editando o registro.`}
        variant="warning"
        onConfirm={handleDelete}
        onCancel={() => setDeleteTarget(null)}
      />
    </div>
  );
};

// ─── ModelosAtivoTab ──────────────────────────────────────────────────────────

interface ModelosTabProps {
  activeBUId: number | null;
  addToast: (type: ToastType['type'], message: string) => void;
}

const ModelosAtivoTab: React.FC<ModelosTabProps> = ({ activeBUId, addToast }) => {
  const perm = useModulePermission('modelos_ativo');

  const [items, setItems] = useState<ModeloAtivo[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const [pageSize] = useState(10);
  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [filterFab, setFilterFab] = useState('');
  const [filterTec, setFilterTec] = useState('');
  const [filterTipo, setFilterTipo] = useState('');
  const [loading, setLoading] = useState(false);

  const [fabricantes, setFabricantes] = useState<SimpleItem[]>([]);
  const [tecnologias, setTecnologias] = useState<SimpleItem[]>([]);
  const [tiposAtivo, setTiposAtivo] = useState<SimpleItem[]>([]);

  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<ModeloAtivo | null>(null);
  const [form, setForm] = useState({
    fabricante_id: '',
    tecnologia_id: '',
    tipo_ativo_id: '',
    nome: '',
    part_number: '',
    codigo_terceiros: '',
    descricao: '',
    status: 'ATIVO',
  });
  const [formLoading, setFormLoading] = useState(false);
  const [deleteTarget, setDeleteTarget] = useState<ModeloAtivo | null>(null);

  const loadOptions = useCallback(async () => {
    if (!activeBUId) return;
    try {
      const [fabRes, tecRes, tipoRes] = await Promise.all([
        fabricantesService.list({ status: 'ATIVO', pageSize: 200 }),
        tecnologiasService.list({ status: 'ATIVO', pageSize: 200 }),
        tiposAtivoService.list({ status: 'ATIVO', pageSize: 200 })
      ]);
      if (fabRes.data?.success) setFabricantes(fabRes.data.data.data);
      if (tecRes.data?.success) setTecnologias(tecRes.data.data.data);
      if (tipoRes.data?.success) setTiposAtivo(tipoRes.data.data.data);
    } catch {
      // silently ignore options load error
    }
  }, [activeBUId]);

  const load = useCallback(async () => {
    if (!activeBUId) return;
    setLoading(true);
    try {
      const params: ListModelosParams = {
        page,
        pageSize,
        search: search || undefined,
        status: statusFilter || undefined,
        fabricante_id: filterFab ? Number(filterFab) : undefined,
        tecnologia_id: filterTec ? Number(filterTec) : undefined,
        tipo_ativo_id: filterTipo ? Number(filterTipo) : undefined
      };
      const res = await modelosAtivoService.list(params);
      if (res.data?.success) {
        setItems(res.data.data.data);
        setTotal(res.data.data.total);
      }
    } catch {
      addToast('error', 'Erro ao carregar modelos de ativo.');
    } finally {
      setLoading(false);
    }
  }, [activeBUId, page, pageSize, search, statusFilter, filterFab, filterTec, filterTipo, addToast]);

  useEffect(() => { loadOptions(); }, [loadOptions]);
  useEffect(() => { load(); }, [load]);
  useEffect(() => { setPage(1); }, [activeBUId]);

  function openCreate() {
    setEditing(null);
    setForm({
      fabricante_id: '',
      tecnologia_id: '',
      tipo_ativo_id: '',
      nome: '',
      part_number: '',
      codigo_terceiros: '',
      descricao: '',
      status: 'ATIVO',
    });
    setFormOpen(true);
  }

  function openEdit(item: ModeloAtivo) {
    setEditing(item);
    setForm({
      fabricante_id: String(item.fabricante_id),
      tecnologia_id: item.tecnologia_id ? String(item.tecnologia_id) : '',
      tipo_ativo_id: String(item.tipo_ativo_id),
      nome: item.nome,
      part_number: item.part_number ?? '',
      codigo_terceiros: item.codigo_terceiros ?? '',
      descricao: item.descricao ?? '',
      status: item.status,
    });
    setFormOpen(true);
  }

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    if (!form.nome.trim()) { addToast('error', 'Nome é obrigatório.'); return; }
    if (!form.fabricante_id) { addToast('error', 'Fabricante é obrigatório.'); return; }
    if (!form.tipo_ativo_id) { addToast('error', 'Tipo de ativo é obrigatório.'); return; }

    setFormLoading(true);
    try {
      if (editing) {
        await modelosAtivoService.update(editing.id, {
          fabricante_id: Number(form.fabricante_id),
          tecnologia_id: form.tecnologia_id ? Number(form.tecnologia_id) : null,
          tipo_ativo_id: Number(form.tipo_ativo_id),
          nome: form.nome,
          part_number: form.part_number || null,
          codigo_terceiros: form.codigo_terceiros || null,
          descricao: form.descricao || undefined,
          status: form.status,
        });
        addToast('success', 'Modelo de ativo atualizado com sucesso.');
      } else {
        await modelosAtivoService.create({
          fabricante_id: Number(form.fabricante_id),
          tecnologia_id: form.tecnologia_id ? Number(form.tecnologia_id) : null,
          tipo_ativo_id: Number(form.tipo_ativo_id),
          nome: form.nome,
          part_number: form.part_number || undefined,
          codigo_terceiros: form.codigo_terceiros || undefined,
          descricao: form.descricao || undefined,
        });
        addToast('success', 'Modelo de ativo criado com sucesso.');
      }
      setFormOpen(false);
      load();
    } catch (err: any) {
      addToast('error', err?.response?.data?.error || 'Erro ao salvar modelo de ativo.');
    } finally {
      setFormLoading(false);
    }
  }

  async function handleDelete() {
    if (!deleteTarget) return;
    try {
      await modelosAtivoService.delete(deleteTarget.id);
      addToast('success', 'Modelo de ativo inativado com sucesso.');
      setDeleteTarget(null);
      load();
    } catch (err: any) {
      addToast('error', err?.response?.data?.error || 'Erro ao inativar modelo de ativo.');
      setDeleteTarget(null);
    }
  }

  const totalPages = Math.max(1, Math.ceil(total / pageSize));

  if (!perm.canRead) {
    return (
      <div className="rounded-xl border border-dashed border-border bg-secondary/50 px-6 py-10 text-center text-sm text-muted-foreground">
        Você não possui permissão para visualizar este módulo.
      </div>
    );
  }

  return (
    <div>
      {/* toolbar */}
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <div className="relative flex-1 min-w-[160px]">
          <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
          <input
            type="text"
            placeholder="Buscar por nome, part number ou código..."
            value={search}
            onChange={(e) => { setSearch(e.target.value); setPage(1); }}
            className="w-full rounded-lg border border-border bg-white py-2 pl-9 pr-3 text-sm outline-none focus:ring-1 focus:ring-primary"
          />
        </div>
        <select value={statusFilter} onChange={(e) => { setStatusFilter(e.target.value); setPage(1); }}
          className="rounded-lg border border-border bg-white px-3 py-2 text-sm outline-none">
          <option value="">Todos os status</option>
          <option value="ATIVO">Ativo</option>
          <option value="INATIVO">Inativo</option>
        </select>
        <SearchableSelect
          className="min-w-[170px]"
          options={fabricantes.map((f) => ({ value: String(f.id), label: f.nome }))}
          value={filterFab}
          onChange={(v) => { setFilterFab(v); setPage(1); }}
          placeholder="Todos os fabricantes"
          emptyLabel="Todos os fabricantes"
        />
        <SearchableSelect
          className="min-w-[170px]"
          options={tecnologias.map((t) => ({ value: String(t.id), label: t.nome }))}
          value={filterTec}
          onChange={(v) => { setFilterTec(v); setPage(1); }}
          placeholder="Todas as tecnologias"
          emptyLabel="Todas as tecnologias"
        />
        <SearchableSelect
          className="min-w-[170px]"
          options={tiposAtivo.map((t) => ({ value: String(t.id), label: t.nome }))}
          value={filterTipo}
          onChange={(v) => { setFilterTipo(v); setPage(1); }}
          placeholder="Todos os tipos"
          emptyLabel="Todos os tipos"
        />
        {perm.canCreate && (
          <button onClick={openCreate}
            className="flex items-center gap-2 rounded-lg bg-primary px-4 py-2 text-sm font-medium text-white hover:bg-primary/90">
            <Plus className="h-4 w-4" />
            Novo
          </button>
        )}
      </div>

      {/* table */}
      {loading ? (
        <SkeletonTable rows={5} columns={7} />
      ) : items.length === 0 ? (
        <div className="rounded-xl border border-dashed border-border bg-slate-50 px-6 py-10 text-center text-sm text-muted-foreground">
          Nenhum registro encontrado.
        </div>
      ) : (
        <div className="overflow-x-auto rounded-xl border border-border">
          <table className="w-full text-sm">
            <thead className="bg-secondary text-xs font-semibold uppercase tracking-wide text-muted-foreground">
              <tr>
                <th className="px-4 py-3 text-left">Nome</th>
                <th className="px-4 py-3 text-left">Part Number</th>
                <th className="px-4 py-3 text-left">Código de Terceiros</th>
                <th className="px-4 py-3 text-left">Fabricante</th>
                <th className="px-4 py-3 text-left">Tecnologia</th>
                <th className="px-4 py-3 text-left">Tipo</th>
                <th className="px-4 py-3 text-left">Status</th>
                <th className="px-4 py-3 text-right">Ações</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-border bg-white">
              {items.map((item) => (
                <tr key={item.id} className="hover:bg-slate-50">
                  <td className="px-4 py-3 font-medium text-foreground">{item.nome}</td>
                  <td className="px-4 py-3">
                    {item.part_number ? (
                      <span className="font-mono text-xs bg-blue-50 text-blue-700 px-2 py-0.5 rounded">{item.part_number}</span>
                    ) : (
                      <span className="text-slate-400">—</span>
                    )}
                  </td>
                  <td className="px-4 py-3">
                    {item.codigo_terceiros ? (
                      <span className="font-mono text-xs bg-slate-100 px-2 py-0.5 rounded">{item.codigo_terceiros}</span>
                    ) : (
                      <span className="text-slate-400">—</span>
                    )}
                  </td>
                  <td className="px-4 py-3 text-muted-foreground">{item.fabricante_nome}</td>
                  <td className="px-4 py-3 text-muted-foreground">{item.tecnologia_nome ?? <span className="text-slate-400">—</span>}</td>
                  <td className="px-4 py-3 text-muted-foreground">{item.tipo_ativo_nome}</td>
                  <td className="px-4 py-3">
                    <span className={`inline-flex rounded-full px-2.5 py-0.5 text-xs font-semibold ${
                      item.status === 'ATIVO' ? 'bg-green-100 text-green-700' : 'bg-red-100 text-red-600'
                    }`}>
                      {item.status}
                    </span>
                  </td>
                  <td className="px-4 py-3 text-right">
                    <div className="flex items-center justify-end gap-2">
                      {perm.canUpdate && (
                        <button onClick={() => openEdit(item)}
                          className="rounded-md p-1.5 text-muted-foreground hover:bg-secondary hover:text-foreground" title="Editar">
                          <Pencil className="h-4 w-4" />
                        </button>
                      )}
                      {perm.canDelete && (
                        <button onClick={() => setDeleteTarget(item)}
                          className="rounded-md p-1.5 text-muted-foreground hover:bg-red-50 hover:text-danger" title="Inativar">
                          <Trash2 className="h-4 w-4" />
                        </button>
                      )}
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {/* pagination */}
      <Pagination page={page} totalPages={totalPages} total={total} pageSize={pageSize} onPageChange={setPage} showGoTo className="mt-4" />

      {/* form modal */}
      <AppModal
        open={formOpen}
        onClose={() => setFormOpen(false)}
        title={editing ? 'Editar Modelo de Ativo' : 'Novo Modelo de Ativo'}
        description="Preencha os dados do modelo de ativo"
        size="lg"
        footer={
          <>
            <button type="button" onClick={() => setFormOpen(false)}
              className="px-4 py-2 text-sm font-medium text-slate-600 border border-slate-200 rounded-lg hover:bg-slate-50 transition">
              Cancelar
            </button>
            <button type="submit" form="modelo-ativo-form" disabled={formLoading}
              className="flex items-center gap-2 px-4 py-2 text-sm font-semibold text-white bg-primary rounded-lg hover:bg-primary/90 shadow-sm transition disabled:opacity-60">
              <Check className="w-3.5 h-3.5" />
              {formLoading ? 'Salvando...' : 'Salvar'}
            </button>
          </>
        }
      >
        <form id="modelo-ativo-form" onSubmit={handleSubmit} className="space-y-4">
          <div>
            <label className="mb-1.5 block text-xs font-semibold text-foreground">Nome *</label>
            <input type="text" value={form.nome} onChange={(e) => setForm({ ...form, nome: e.target.value })}
              placeholder="Nome do modelo"
              className="w-full rounded-lg border border-border px-3 py-2 text-sm outline-none focus:ring-1 focus:ring-primary"
              autoFocus />
          </div>

          <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
            <div>
              <label className="mb-1.5 block text-xs font-semibold text-foreground">Fabricante *</label>
              <SearchableSelect
                options={fabricantes.map((f) => ({ value: String(f.id), label: f.nome }))}
                value={form.fabricante_id}
                onChange={(v) => setForm({ ...form, fabricante_id: v })}
                placeholder="Selecione..."
              />
            </div>
            <div>
              <label className="mb-1.5 block text-xs font-semibold text-foreground">
                Tecnologia <span className="text-slate-400 font-normal">(Opcional)</span>
              </label>
              <SearchableSelect
                options={tecnologias.map((t) => ({ value: String(t.id), label: t.nome }))}
                value={form.tecnologia_id}
                onChange={(v) => setForm({ ...form, tecnologia_id: v })}
                placeholder="Nenhuma"
                emptyLabel="Nenhuma"
              />
            </div>
            <div>
              <label className="mb-1.5 block text-xs font-semibold text-foreground">Tipo de Ativo *</label>
              <SearchableSelect
                options={tiposAtivo.map((t) => ({ value: String(t.id), label: t.nome }))}
                value={form.tipo_ativo_id}
                onChange={(v) => setForm({ ...form, tipo_ativo_id: v })}
                placeholder="Selecione..."
              />
            </div>
          </div>

          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <div>
              <label className="mb-1.5 block text-xs font-semibold text-foreground">Part Number</label>
              <input type="text" value={form.part_number} onChange={(e) => setForm({ ...form, part_number: e.target.value })}
                placeholder="Ex.: ABC-1234 (opcional)"
                className="w-full rounded-lg border border-border px-3 py-2 text-sm outline-none focus:ring-1 focus:ring-primary font-mono" />
            </div>
            <div>
              <label className="mb-1.5 block text-xs font-semibold text-foreground">Código de Terceiros</label>
              <input type="text" value={form.codigo_terceiros} onChange={(e) => setForm({ ...form, codigo_terceiros: e.target.value })}
                placeholder="Código em sistema externo (opcional)"
                className="w-full rounded-lg border border-border px-3 py-2 text-sm outline-none focus:ring-1 focus:ring-primary font-mono" />
            </div>
          </div>

          <div>
            <label className="mb-1.5 block text-xs font-semibold text-foreground">Descrição</label>
            <textarea value={form.descricao} onChange={(e) => setForm({ ...form, descricao: e.target.value })}
              placeholder="Descrição opcional"
              rows={2}
              className="w-full rounded-lg border border-border px-3 py-2 text-sm outline-none focus:ring-1 focus:ring-primary resize-none" />
          </div>

          {editing && (
            <div>
              <label className="mb-1.5 block text-xs font-semibold text-foreground">Status</label>
              <select value={form.status} onChange={(e) => setForm({ ...form, status: e.target.value })}
                className="w-full rounded-lg border border-border px-3 py-2 text-sm outline-none focus:ring-1 focus:ring-primary">
                <option value="ATIVO">Ativo</option>
                <option value="INATIVO">Inativo</option>
              </select>
            </div>
          )}
        </form>
      </AppModal>

      <AppConfirmDialog
        open={deleteTarget !== null}
        title="Confirmar inativação"
        message={`Deseja inativar o modelo "${deleteTarget?.nome}"?`}
        variant="warning"
        onConfirm={handleDelete}
        onCancel={() => setDeleteTarget(null)}
      />
    </div>
  );
};

// ─── Main Page ────────────────────────────────────────────────────────────────

export const CadastrosAuxiliares: React.FC = () => {
  const { tab } = useParams<{ tab: string }>();
  const { activeBU } = useAuth();

  const [toasts, setToasts] = useState<ToastType[]>([]);

  const addToast = useCallback((type: ToastType['type'], message: string) => {
    const id = Math.random().toString(36).slice(2);
    setToasts((prev) => [...prev, { id, type, message }]);
  }, []);

  const removeToast = useCallback((id: string) => {
    setToasts((prev) => prev.filter((t) => t.id !== id));
  }, []);

  const activeTab = (tab as TabKey) || 'fabricantes';

  if (!activeBU) {
    return (
      <div className="rounded-xl border border-dashed border-border bg-secondary/50 px-6 py-10 text-center">
        <p className="text-sm font-semibold text-foreground">Business Unit não selecionada</p>
        <p className="mt-2 text-sm text-muted-foreground">
          Selecione uma Business Unit ativa no menu superior para acessar os cadastros.
        </p>
      </div>
    );
  }

  return (
    <div>
      {/* Toast container */}
      <div className="fixed bottom-6 right-6 z-50 w-80 space-y-2">
        {toasts.map((t) => (
          <Toast key={t.id} toast={t} onClose={removeToast} />
        ))}
      </div>

      <div className="mb-6 flex items-start justify-between">
        <div className="flex items-center gap-3">
          <div>
            <h2 className="text-xl font-bold text-foreground">{TAB_INFO[activeTab].title}</h2>
            <p className="mt-1 text-sm text-muted-foreground">{TAB_INFO[activeTab].subtitle}</p>
          </div>
          <FavoritePageButton
            moduleName={TAB_INFO[activeTab].moduleName}
            favoriteKey={TAB_INFO[activeTab].route.replace('/cadastros/', 'cadastros-')}
            label={TAB_INFO[activeTab].title}
            route={TAB_INFO[activeTab].route}
            icon={TAB_INFO[activeTab].icon}
          />
        </div>
      </div>

      {/* Content */}
      {activeTab === 'fabricantes' && (
        <SimpleTab
          moduleName="fabricantes"
          service={fabricantesService}
          entityLabel="Fabricante"
          activeBUId={activeBU.business_unit_id}
          addToast={addToast}
        />
      )}
      {activeTab === 'tecnologias' && (
        <SimpleTab
          moduleName="tecnologias"
          service={tecnologiasService}
          entityLabel="Tecnologia"
          activeBUId={activeBU.business_unit_id}
          addToast={addToast}
        />
      )}
      {activeTab === 'tipos-ativo' && (
        <SimpleTab
          moduleName="tipos_ativo"
          service={tiposAtivoService}
          entityLabel="Tipo de Ativo"
          activeBUId={activeBU.business_unit_id}
          addToast={addToast}
        />
      )}
      {activeTab === 'modelos-ativo' && (
        <ModelosAtivoTab
          activeBUId={activeBU.business_unit_id}
          addToast={addToast}
        />
      )}
    </div>
  );
};
