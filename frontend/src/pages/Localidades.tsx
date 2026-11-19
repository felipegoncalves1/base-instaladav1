import React, { useCallback, useEffect, useState } from 'react';
import { Plus, Pencil, Trash2, Search, MapPin } from 'lucide-react';
import { Pagination } from '../components/ui/Pagination';
import { useAuth } from '../context/AuthContext';
import { FavoritePageButton } from '../components/FavoritePageButton';
import { Toast } from '../components/ui/Toast';
import { AppDrawer } from '../components/AppDrawer';
import { ConfirmDialog as AppConfirmDialog } from '../components/ConfirmDialog';
import type { ToastType } from '../components/ui/Toast';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import api from '../services/api';
import { maskCNPJ, maskCEP, maskPhone } from '../utils/masks';
import { SearchableSelect } from '../components/SearchableSelect';

// ─── Permission hook ──────────────────────────────────────────────────────────

type ToastVariant = ToastType['type'];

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

interface FormState {
  cliente_id: string; codigo_localidade: string; nome: string;
  tipo_localidade: string; cnpj_unidade: string; endereco: string; numero: string;
  complemento: string; bairro: string; cidade: string; estado: string; cep: string;
  responsavel_nome: string; responsavel_email: string; responsavel_telefone: string;
  status: string;
}

const emptyForm: FormState = {
  cliente_id: '', codigo_localidade: '', nome: '', tipo_localidade: 'UNIDADE',
  cnpj_unidade: '', endereco: '', numero: '', complemento: '', bairro: '',
  cidade: '', estado: '', cep: '', responsavel_nome: '',
  responsavel_email: '', responsavel_telefone: '', status: 'ATIVO',
};

const TIPOS = ['MATRIZ', 'FILIAL', 'CD', 'LOJA', 'ESCRITORIO', 'UNIDADE', 'OUTRO'];
const ESTADOS_BR = ['AC','AL','AP','AM','BA','CE','DF','ES','GO','MA','MT','MS','MG','PA','PB','PR','PE','PI','RJ','RN','RS','RO','RR','SC','SP','SE','TO'];

// ─── Component ────────────────────────────────────────────────────────────────

export const Localidades: React.FC = () => {
  const { activeBU } = useAuth();
  const perm = useModulePermission('localidades');

  const [items, setItems]   = useState<Localidade[]>([]);
  const [total, setTotal]   = useState(0);
  const [page, setPage]     = useState(1);
  const pageSize = 15;
  const [loading, setLoading] = useState(false);
  const [error, setError]   = useState<string | null>(null);

  // Filters
  const [search, setSearch]           = useState('');
  const [filterCliente, setFilterCliente] = useState('');
  const [filterStatus, setFilterStatus]   = useState('');
  const [filterCidade] = useState('');
  const [filterEstado, setFilterEstado]   = useState('');

  // Clientes list for dropdown
  const [clientes, setClientes] = useState<Cliente[]>([]);

  // Form
  const [drawerOpen, setDrawerOpen] = useState(false);
  const [editingId, setEditingId]   = useState<number | null>(null);
  const [form, setForm]             = useState<FormState>(emptyForm);
  const [formError, setFormError]   = useState<string | null>(null);
  const [saving, setSaving]         = useState(false);

  // Confirm delete
  const [confirmId, setConfirmId] = useState<number | null>(null);
  const [confirmName, setConfirmName] = useState('');

  const [toasts, setToasts] = useState<ToastType[]>([]);
  const addToast = useCallback((type: ToastVariant, message: string) => {
    const id = `${Date.now()}-${Math.random()}`;
    setToasts(prev => [...prev, { id, type, message }]);
  }, []);
  const removeToast = useCallback((id: string) => setToasts(prev => prev.filter(t => t.id !== id)), []);

  const buId = activeBU?.business_unit_id;

  // ── Load ────────────────────────────────────────────────────────────────

  const loadClientes = useCallback(async () => {
    if (!buId) return;
    try {
      const res = await api.get('/v1/clientes', { params: { pageSize: 500, status: 'ATIVO' } });
      setClientes(res.data?.data?.data ?? []);
    } catch {}
  }, [buId]);

  const loadItems = useCallback(async () => {
    if (!buId || !perm.canRead) return;
    setLoading(true); setError(null);
    try {
      const res = await api.get('/v1/localidades', {
        params: {
          page, pageSize, search: search || undefined,
          cliente_id: filterCliente || undefined,
          status: filterStatus || undefined,
          cidade: filterCidade || undefined,
          estado: filterEstado || undefined,
        }
      });
      setItems(res.data?.data?.data ?? []);
      setTotal(res.data?.data?.total ?? 0);
    } catch (err: any) {
      setError('Erro ao carregar localidades.');
    } finally { setLoading(false); }
  }, [buId, perm.canRead, page, search, filterCliente, filterStatus, filterCidade, filterEstado]);

  useEffect(() => { loadClientes(); }, [loadClientes]);
  useEffect(() => { loadItems(); }, [loadItems]);
  useEffect(() => { setPage(1); }, [buId, search, filterCliente, filterStatus, filterCidade, filterEstado]);

  // ── CRUD ────────────────────────────────────────────────────────────────

  const openCreate = () => {
    setEditingId(null); setForm(emptyForm); setFormError(null); setDrawerOpen(true);
  };

  const openEdit = async (item: Localidade) => {
    setEditingId(item.id); setFormError(null);
    setForm({
      cliente_id: String(item.cliente_id),
      codigo_localidade: item.codigo_localidade ?? '',
      nome: item.nome, tipo_localidade: item.tipo_localidade,
      cnpj_unidade: item.cnpj_unidade ?? '',
      endereco: item.endereco ?? '', numero: item.numero ?? '',
      complemento: item.complemento ?? '', bairro: item.bairro ?? '',
      cidade: item.cidade ?? '', estado: item.estado ?? '',
      cep: item.cep ? (item.cep.length === 8 ? `${item.cep.slice(0,5)}-${item.cep.slice(5)}` : item.cep) : '',
      responsavel_nome: item.responsavel_nome ?? '',
      responsavel_email: item.responsavel_email ?? '',
      responsavel_telefone: item.responsavel_telefone ? maskPhone(item.responsavel_telefone) : '',
      status: item.status,
    });
    setDrawerOpen(true);
  };

  const handleSave = async () => {
    if (!form.nome.trim())     { setFormError('Nome é obrigatório.'); return; }
    if (!form.cliente_id)      { setFormError('Cliente é obrigatório.'); return; }
    setSaving(true); setFormError(null);
    try {
      const payload = {
        cliente_id: Number(form.cliente_id),
        codigo_localidade: form.codigo_localidade.trim() || null,
        nome: form.nome.trim(),
        tipo_localidade: form.tipo_localidade,
        cnpj_unidade: form.cnpj_unidade.replace(/\D/g, '') || null,
        endereco: form.endereco.trim() || null,
        numero: form.numero.trim() || null,
        complemento: form.complemento.trim() || null,
        bairro: form.bairro.trim() || null,
        cidade: form.cidade.trim() || null,
        estado: form.estado.toUpperCase() || null,
        cep: form.cep.replace(/\D/g, '') || null,
        responsavel_nome: form.responsavel_nome.trim() || null,
        responsavel_email: form.responsavel_email.trim() || null,
        responsavel_telefone: form.responsavel_telefone.replace(/\D/g, '') || null,
        status: form.status,
      };
      if (editingId) {
        await api.put(`/v1/localidades/${editingId}`, payload);
        addToast('success', 'Localidade atualizada com sucesso.');
      } else {
        await api.post('/v1/localidades', payload);
        addToast('success', 'Localidade criada com sucesso.');
      }
      setDrawerOpen(false);
      loadItems();
    } catch (err: any) {
      setFormError(err.response?.data?.error || 'Erro ao salvar localidade.');
    } finally { setSaving(false); }
  };

  const handleDelete = async () => {
    if (!confirmId) return;
    try {
      await api.delete(`/v1/localidades/${confirmId}`);
      addToast('success', 'Localidade excluída com sucesso.');
      setConfirmId(null); setConfirmName('');
      loadItems();
    } catch (err: any) {
      addToast('error', err.response?.data?.error || 'Erro ao excluir localidade.');
    }
  };

  const totalPages = Math.max(1, Math.ceil(total / pageSize));

  // ── RENDER ──────────────────────────────────────────────────────────────

  return (
    <div className="space-y-5">
      <div className="fixed top-4 right-4 z-50 space-y-2 min-w-[300px]">
        {toasts.map(t => <Toast key={t.id} toast={t} onClose={removeToast} />)}
      </div>

      <AppConfirmDialog
        open={confirmId !== null}
        title="Excluir localidade"
        message={`Confirma a exclusão de "${confirmName}"?`}
        onConfirm={handleDelete}
        onCancel={() => { setConfirmId(null); setConfirmName(''); }}
      />

      {/* Header */}
      <div className="flex items-center justify-between">
        <div className="flex items-center gap-2.5">
          <MapPin className="w-5 h-5 text-primary" />
          <div>
            <h1 className="text-xl font-bold text-slate-800">Localidades</h1>
            <p className="text-sm text-slate-500 mt-0.5">Unidades físicas dos clientes da BU ativa</p>
          </div>
          <FavoritePageButton moduleName="localidades" favoriteKey="localidades" label="Localidades" route="/localidades" icon="map-pin" />
        </div>
        {perm.canCreate && (
          <button type="button" onClick={openCreate}
            className="flex items-center gap-2 px-4 py-2 text-sm font-semibold text-white bg-primary rounded-lg hover:bg-primary/90 shadow-sm transition">
            <Plus className="w-4 h-4" /> Nova Localidade
          </button>
        )}
      </div>

      {/* Filters */}
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-5 gap-3">
        <div className="relative lg:col-span-2">
          <Search className="absolute left-3 top-1/2 -translate-y-1/2 w-4 h-4 text-muted-foreground" />
          <input type="text" placeholder="Buscar por nome, código, cidade..." value={search}
            onChange={e => setSearch(e.target.value)}
            className="w-full pl-9 pr-4 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400" />
        </div>
        <SearchableSelect
          options={clientes.map(c => ({ value: String(c.id), label: c.razao_social }))}
          value={filterCliente}
          onChange={setFilterCliente}
          placeholder="Todos os clientes"
          emptyLabel="Todos os clientes"
        />
        <SearchableSelect
          value={filterEstado} onChange={setFilterEstado}
          options={ESTADOS_BR.map(s => ({ value: s, label: s }))}
          placeholder="Todos os estados" emptyLabel="Todos os estados"
        />
        <select value={filterStatus} onChange={e => setFilterStatus(e.target.value)}
          className="px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 text-slate-700">
          <option value="">Todos os status</option>
          <option value="ATIVO">ATIVO</option>
          <option value="INATIVO">INATIVO</option>
        </select>
      </div>

      {/* Table */}
      <div className="rounded-xl border border-border bg-white overflow-hidden shadow-sm">
        {loading ? (
          <SkeletonTable rows={7} columns={6} className="border-0 rounded-none shadow-none" />
        ) : error ? (
          <div className="p-8 text-center text-sm text-danger">{error}</div>
        ) : items.length === 0 ? (
          <div className="flex flex-col items-center justify-center py-16 text-center">
            <MapPin className="w-10 h-10 text-muted-foreground/30 mb-3" />
            <p className="text-sm font-semibold text-foreground">Nenhuma localidade encontrada.</p>
            <p className="text-xs text-muted-foreground mt-1">
              {search || filterCliente || filterStatus
                ? 'Tente ajustar os filtros de busca.'
                : 'Clique em "Nova Localidade" para começar.'}
            </p>
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead className="border-b border-border bg-slate-50">
                <tr>
                  <th className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider">Nome / Código</th>
                  <th className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider">Cliente</th>
                  <th className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider">Tipo</th>
                  <th className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider">Cidade / Estado</th>
                  <th className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider">Responsável</th>
                  <th className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider">Status</th>
                  {(perm.canUpdate || perm.canDelete) && (
                    <th className="px-4 py-3 text-right text-[10px] font-bold text-slate-500 uppercase tracking-wider">Ações</th>
                  )}
                </tr>
              </thead>
              <tbody className="divide-y divide-border">
                {items.map(item => (
                  <tr key={item.id} className="hover:bg-slate-50/80 transition-colors">
                    <td className="px-4 py-3">
                      <p className="font-semibold text-foreground text-sm">{item.nome}</p>
                      {item.codigo_localidade && <p className="text-xs text-muted-foreground font-mono">{item.codigo_localidade}</p>}
                    </td>
                    <td className="px-4 py-3 text-xs text-slate-600 max-w-[150px] truncate" title={item.cliente_nome}>
                      {item.cliente_nome}
                    </td>
                    <td className="px-4 py-3">
                      <span className="inline-flex px-2 py-0.5 text-[10px] font-semibold rounded-full bg-slate-100 text-slate-600 border border-slate-200">
                        {item.tipo_localidade}
                      </span>
                    </td>
                    <td className="px-4 py-3 text-xs text-slate-600">
                      {item.cidade && item.estado ? `${item.cidade} / ${item.estado}` : item.cidade || item.estado || '—'}
                    </td>
                    <td className="px-4 py-3 text-xs text-slate-600">
                      {item.responsavel_nome || '—'}
                    </td>
                    <td className="px-4 py-3">
                      <span className={`inline-flex px-2 py-0.5 text-[10px] font-bold rounded-full ${item.status === 'ATIVO' ? 'bg-green-100 text-green-700 border border-green-200' : 'bg-slate-100 text-slate-500 border border-slate-200'}`}>
                        {item.status}
                      </span>
                    </td>
                    {(perm.canUpdate || perm.canDelete) && (
                      <td className="px-4 py-3 text-right">
                        <div className="flex items-center justify-end gap-1.5">
                          {perm.canUpdate && (
                            <button type="button" onClick={() => openEdit(item)}
                              className="p-1.5 text-muted-foreground hover:text-primary hover:bg-primary/10 rounded-md transition">
                              <Pencil className="w-3.5 h-3.5" />
                            </button>
                          )}
                          {perm.canDelete && (
                            <button type="button" onClick={() => { setConfirmId(item.id); setConfirmName(item.nome); }}
                              className="p-1.5 text-muted-foreground hover:text-danger hover:bg-red-50 rounded-md transition">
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
        open={drawerOpen}
        onClose={() => setDrawerOpen(false)}
        title={editingId ? 'Editar Localidade' : 'Nova Localidade'}
        description="Unidade física do cliente"
        size="xl"
        footer={
          <div className="flex justify-end gap-2">
            <button type="button" onClick={() => setDrawerOpen(false)}
              className="px-4 py-2 text-sm font-medium border border-border rounded-lg hover:bg-slate-50">Cancelar</button>
            <button type="button" onClick={handleSave} disabled={saving}
              className="flex items-center gap-2 px-4 py-2 text-sm font-semibold text-white bg-primary rounded-lg hover:bg-primary/90 shadow-sm disabled:opacity-50">
              {saving && <div className="w-4 h-4 border-2 border-white border-t-transparent rounded-full animate-spin" />}
              {saving ? 'Salvando...' : editingId ? 'Salvar' : 'Criar'}
            </button>
          </div>
        }
      >
        <div className="space-y-4">
          {formError && <div className="p-3 bg-red-50 border border-red-200 rounded-lg text-sm text-danger">{formError}</div>}

          <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
            {/* Cliente */}
            <div className="md:col-span-2 space-y-1">
              <label className="block text-xs font-bold text-foreground">Cliente *</label>
              <SearchableSelect
                options={clientes.map(c => ({ value: String(c.id), label: c.razao_social }))}
                value={form.cliente_id}
                onChange={v => setForm(f => ({ ...f, cliente_id: v }))}
                placeholder="Selecione o cliente"
                emptyLabel="Nenhum cliente encontrado"
                disabled={!!editingId}
              />
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-bold text-foreground">Nome *</label>
              <input type="text" value={form.nome} onChange={e => setForm(f => ({ ...f, nome: e.target.value }))}
                placeholder="Ex: Filial São Paulo" className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25" />
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-bold text-foreground">Código da Localidade</label>
              <input type="text" value={form.codigo_localidade} onChange={e => setForm(f => ({ ...f, codigo_localidade: e.target.value }))}
                placeholder="Ex: SP-001" className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25" />
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-bold text-foreground">Tipo</label>
              <select value={form.tipo_localidade} onChange={e => setForm(f => ({ ...f, tipo_localidade: e.target.value }))}
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25">
                {TIPOS.map(t => <option key={t} value={t}>{t}</option>)}
              </select>
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-bold text-foreground">CNPJ da Unidade</label>
              <input type="text" value={form.cnpj_unidade}
                onChange={e => setForm(f => ({ ...f, cnpj_unidade: maskCNPJ(e.target.value) }))}
                placeholder="Ex: 12.345.678/0001-95" maxLength={18} inputMode="numeric"
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25" />
            </div>

            <div className="md:col-span-2 space-y-1">
              <label className="block text-xs font-bold text-foreground">Endereço</label>
              <input type="text" value={form.endereco} onChange={e => setForm(f => ({ ...f, endereco: e.target.value }))}
                placeholder="Rua / Av. / Praça" className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25" />
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-bold text-foreground">Número</label>
              <input type="text" value={form.numero} onChange={e => setForm(f => ({ ...f, numero: e.target.value }))}
                placeholder="123" className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25" />
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-bold text-foreground">Complemento</label>
              <input type="text" value={form.complemento} onChange={e => setForm(f => ({ ...f, complemento: e.target.value }))}
                placeholder="Andar, sala..." className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25" />
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-bold text-foreground">Bairro</label>
              <input type="text" value={form.bairro} onChange={e => setForm(f => ({ ...f, bairro: e.target.value }))}
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25" />
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-bold text-foreground">CEP</label>
              <input type="text" value={form.cep} onChange={e => setForm(f => ({ ...f, cep: maskCEP(e.target.value) }))}
                placeholder="00000-000" maxLength={9} inputMode="numeric"
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25" />
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-bold text-foreground">Cidade</label>
              <input type="text" value={form.cidade} onChange={e => setForm(f => ({ ...f, cidade: e.target.value }))}
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25" />
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-bold text-foreground">Estado</label>
              <SearchableSelect
                value={form.estado} onChange={v => setForm(f => ({ ...f, estado: v }))}
                options={ESTADOS_BR.map(s => ({ value: s, label: s }))}
                placeholder="Selecione"
              />
            </div>

            {/* Responsável */}
            <div className="md:col-span-2 border-t border-border pt-3">
              <p className="text-xs font-bold text-muted-foreground uppercase tracking-wider mb-3">Responsável</p>
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-bold text-foreground">Nome do Responsável</label>
              <input type="text" value={form.responsavel_nome} onChange={e => setForm(f => ({ ...f, responsavel_nome: e.target.value }))}
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25" />
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-bold text-foreground">Telefone</label>
              <input type="text" value={form.responsavel_telefone}
                onChange={e => setForm(f => ({ ...f, responsavel_telefone: maskPhone(e.target.value) }))}
                placeholder="(11) 99999-9999" maxLength={16} inputMode="tel"
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25" />
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-bold text-foreground">E-mail</label>
              <input type="email" value={form.responsavel_email} onChange={e => setForm(f => ({ ...f, responsavel_email: e.target.value }))}
                placeholder="responsavel@empresa.com"
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25" />
            </div>

            <div className="space-y-1">
              <label className="block text-xs font-bold text-foreground">Status</label>
              <select value={form.status} onChange={e => setForm(f => ({ ...f, status: e.target.value }))}
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25">
                <option value="ATIVO">ATIVO</option>
                <option value="INATIVO">INATIVO</option>
              </select>
            </div>
          </div>
        </div>
      </AppDrawer>
    </div>
  );
};
