import React, { useCallback, useEffect, useState } from 'react';
import { AppDrawer } from './AppDrawer';
import { SkeletonUserAccessCard } from './ui/SkeletonForm';
import { SearchableSelect } from './SearchableSelect';
import api from '../services/api';
import {
  Globe, Lock, Search, Check, X, Plus, AlertTriangle,
  ShieldCheck, Building, ChevronDown, ChevronRight, User, Mail, XCircle
} from 'lucide-react';
import { maskBRL } from '../utils/masks';

// ─── Types ────────────────────────────────────────────────────────────────────

interface PendingUserDetail {
  id: number;
  name: string;
  email: string;
  login: string;
  auth_type: string;
  status: string;
  created_at: string;
  request_id: number | null;
  request_status: string | null;
}

interface AccessData {
  availableRoles: Array<{ id: number; name: string }>;
  availableBusinessUnits: Array<{ id: number; name: string; code: string }>;
}

interface PermRow { module_name: string; description: string | null; can_create: boolean; can_read: boolean; can_update: boolean; can_delete: boolean }
type AccessMode = 'GLOBAL_BU' | 'PROJECT_RESTRICTED';

interface BuConfig {
  businessUnitId: number;
  businessUnitName: string;
  roleId: number;
  accessMode: AccessMode;
  projectIds: number[];
  projects: Array<{ id: number; codigo_projeto: string; nome_projeto: string }>;
  permissionsSummary: PermRow[];
  showCrud: boolean;
  projectSearch: string;
  projectResults: Array<{ id: number; codigo_projeto: string; nome_projeto: string }>;
  loadingProjects: boolean;
}

const MODULE_LABELS: Record<string, string> = {
  dashboard: 'Dashboard', base_instalada: 'Base Instalada', ativos: 'Ativos',
  projetos: 'Projetos', contratos: 'Contratos', clientes: 'Clientes',
  fabricantes: 'Fabricantes', tecnologias: 'Tecnologias', tipos_ativo: 'Tipos de Ativo',
  modelos_ativo: 'Modelos de Ativo', usuarios: 'Usuários', papeis_permissoes: 'Papéis e Permissões',
  business_units: 'Business Units', smtp: 'E-mail/SMTP', auditoria: 'Auditoria',
  seguranca: 'Segurança', configuracoes_ldap: 'Auth AD', aprovacao_usuarios: 'Aprovação',
};

function fmtDate(iso: string | null | undefined) {
  if (!iso) return '—';
  return new Date(iso).toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' } as any);
}

interface Props {
  userId: number | null;
  canUpdate: boolean;
  onClose: () => void;
  onApproved: () => void;
  onRejected: () => void;
}

// ─── Component ────────────────────────────────────────────────────────────────

export const ApprovalUserDrawer: React.FC<Props> = ({ userId, canUpdate, onClose, onApproved, onRejected }) => {
  const [loading, setLoading] = useState(false);
  const [saving, setSaving]   = useState(false);
  const [userDetail, setUserDetail] = useState<PendingUserDetail | null>(null);
  const [accessData, setAccessData] = useState<AccessData | null>(null);
  const [error, setError] = useState<string | null>(null);

  // BU configs state
  const [buConfigs, setBuConfigs] = useState<BuConfig[]>([]);
  const [showAddBu, setShowAddBu] = useState(false);
  const [addBuId, setAddBuId]     = useState('');
  const [addRoleId, setAddRoleId] = useState('');
  const [addMode, setAddMode]     = useState<AccessMode>('GLOBAL_BU');

  // Reject
  const [showReject, setShowReject] = useState(false);
  const [rejectReason, setRejectReason] = useState('');
  const [rejectSaving, setRejectSaving] = useState(false);

  // Permissions cache per role
  const [rolePermsCache, setRolePermsCache] = useState<Record<number, PermRow[]>>({});

  const fetchRolePerms = useCallback(async (roleId: number): Promise<PermRow[]> => {
    if (rolePermsCache[roleId]) return rolePermsCache[roleId];
    try {
      const res = await api.get('/permissions', { params: { role_id: roleId } });
      const perms: PermRow[] = (res.data.data || []).map((p: any) => ({
        module_name: p.module_name, description: p.description || null,
        can_create: !!p.can_create, can_read: !!p.can_read, can_update: !!p.can_update, can_delete: !!p.can_delete,
      }));
      setRolePermsCache(prev => ({ ...prev, [roleId]: perms }));
      return perms;
    } catch { return []; }
  }, [rolePermsCache]);

  const load = useCallback(async () => {
    if (!userId) return;
    setLoading(true);
    setError(null);
    setBuConfigs([]);
    setShowAddBu(false);
    setShowReject(false);
    setRejectReason('');
    try {
      const [detailRes, accessRes] = await Promise.all([
        api.get(`/v1/admin/approval/pending/${userId}`),
        api.get(`/v1/admin/users/${userId}/access`),
      ]);
      setUserDetail(detailRes.data.data);
      const acc = accessRes.data.data;
      setAccessData({ availableRoles: acc.availableRoles, availableBusinessUnits: acc.availableBusinessUnits });
      // If user already has BUs (unlikely for PENDENTE, but handle gracefully)
      if (acc.businessUnits && acc.businessUnits.length > 0) {
        const configs: BuConfig[] = [];
        for (const bu of acc.businessUnits) {
          const perms = await fetchRolePerms(bu.roleId);
          configs.push({
            businessUnitId: bu.businessUnitId,
            businessUnitName: bu.businessUnitName,
            roleId: bu.roleId,
            accessMode: bu.accessMode,
            projectIds: bu.projectIds,
            projects: bu.projects,
            permissionsSummary: perms,
            showCrud: false, projectSearch: '', projectResults: [], loadingProjects: false,
          });
        }
        setBuConfigs(configs);
      }
    } catch (err: any) {
      setError(err.response?.data?.error || 'Erro ao carregar dados do cadastro.');
    } finally {
      setLoading(false);
    }
  }, [userId, fetchRolePerms]);

  useEffect(() => { if (userId) load(); }, [userId, load]);

  // ── BU config mutations ────────────────────────────────────────────────────

  const update = (idx: number, patch: Partial<BuConfig>) =>
    setBuConfigs(prev => prev.map((c, i) => i === idx ? { ...c, ...patch } : c));

  const handleRoleChange = async (idx: number, roleId: number) => {
    const perms = await fetchRolePerms(roleId);
    update(idx, { roleId, permissionsSummary: perms });
  };

  const handleAddBu = async () => {
    if (!addBuId || !addRoleId) return;
    const buIdNum = parseInt(addBuId, 10);
    const roleIdNum = parseInt(addRoleId, 10);
    if (buConfigs.some(c => c.businessUnitId === buIdNum)) return;
    const bu = accessData?.availableBusinessUnits.find(b => b.id === buIdNum);
    const perms = await fetchRolePerms(roleIdNum);
    setBuConfigs(prev => [...prev, {
      businessUnitId: buIdNum, businessUnitName: bu?.name || String(buIdNum),
      roleId: roleIdNum, accessMode: addMode,
      projectIds: [], projects: [], permissionsSummary: perms,
      showCrud: false, projectSearch: '', projectResults: [], loadingProjects: false,
    }]);
    setAddBuId(''); setAddRoleId(''); setAddMode('GLOBAL_BU'); setShowAddBu(false);
  };

  const handleSearchProjects = async (idx: number) => {
    const config = buConfigs[idx];
    update(idx, { loadingProjects: true, projectResults: [] });
    try {
      const res = await api.get(`/v1/admin/projects-by-bu/${config.businessUnitId}`, { params: { search: config.projectSearch || undefined } });
      update(idx, { projectResults: res.data.data || [], loadingProjects: false });
    } catch { update(idx, { loadingProjects: false }); }
  };

  // ── Approve ───────────────────────────────────────────────────────────────

  const handleApprove = async () => {
    if (!userId || buConfigs.length === 0) return;
    for (const c of buConfigs) {
      if (c.accessMode === 'PROJECT_RESTRICTED' && c.projectIds.length === 0) return;
    }
    setSaving(true);
    try {
      await api.post(`/v1/admin/approval/${userId}/approve-full`, {
        businessUnits: buConfigs.map(c => ({
          businessUnitId: c.businessUnitId, roleId: c.roleId,
          accessMode: c.accessMode, projectIds: c.projectIds,
        })),
      });
      onApproved();
    } catch (err: any) {
      setError(err.response?.data?.error || 'Erro ao aprovar usuário.');
    } finally { setSaving(false); }
  };

  // ── Reject ────────────────────────────────────────────────────────────────

  const handleReject = async () => {
    if (!userId || !rejectReason.trim()) return;
    setRejectSaving(true);
    try {
      await api.post(`/v1/admin/approval/${userId}/reject`, { reason: rejectReason });
      onRejected();
    } catch (err: any) {
      setError(err.response?.data?.error || 'Erro ao rejeitar usuário.');
    } finally { setRejectSaving(false); }
  };

  const availableBusToAdd = accessData?.availableBusinessUnits.filter(b => !buConfigs.some(c => c.businessUnitId === b.id)) || [];
  const canApprove = buConfigs.length > 0 && buConfigs.every(c => c.accessMode === 'GLOBAL_BU' || c.projectIds.length > 0);

  return (
    <AppDrawer
      open={userId !== null}
      onClose={onClose}
      title={userDetail ? `Analisar: ${userDetail.name}` : 'Analisar Cadastro'}
      description="Configurar acesso operacional antes de aprovar"
      size="xl"
      footer={
        canUpdate ? (
          <div className="flex items-center justify-between w-full">
            <button type="button" onClick={() => setShowReject(true)}
              className="flex items-center gap-1.5 text-xs font-semibold text-danger hover:text-danger/80 px-3 py-2 rounded-lg hover:bg-red-50 transition-colors">
              <XCircle className="w-4 h-4" /> Rejeitar
            </button>
            <div className="flex items-center gap-2">
              <button type="button" onClick={onClose}
                className="px-4 py-2 text-xs font-semibold border border-border rounded-lg hover:bg-slate-50">
                Fechar
              </button>
              <button type="button" onClick={handleApprove}
                disabled={saving || !canApprove}
                className="flex items-center gap-1.5 px-4 py-2 text-xs font-bold text-white bg-green-600 hover:bg-green-700 rounded-lg shadow-sm disabled:opacity-40 transition-colors">
                {saving && <div className="w-3.5 h-3.5 border-2 border-white border-t-transparent rounded-full animate-spin" />}
                <Check className="w-3.5 h-3.5" />
                Aprovar
              </button>
            </div>
          </div>
        ) : (
          <button type="button" onClick={onClose}
            className="px-4 py-2 text-xs font-semibold border border-border rounded-lg hover:bg-slate-50">
            Fechar
          </button>
        )
      }
    >
      {loading ? (
        <SkeletonUserAccessCard />
      ) : error ? (
        <div className="flex flex-col items-center py-8 space-y-2">
          <AlertTriangle className="w-8 h-8 text-danger/50" />
          <p className="text-sm text-danger">{error}</p>
        </div>
      ) : !userDetail ? null : (
        <div className="space-y-5">
          {/* Reject form */}
          {showReject && (
            <div className="p-4 bg-red-50 border border-red-200 rounded-xl space-y-3">
              <p className="text-sm font-bold text-danger">Rejeitar cadastro</p>
              <textarea
                value={rejectReason}
                onChange={e => setRejectReason(e.target.value)}
                placeholder="Motivo da rejeição (obrigatório)..."
                rows={2}
                className="w-full text-sm border border-red-300 rounded-lg px-3 py-2 bg-white focus:ring-1 focus:ring-red-400 focus:outline-none resize-none"
              />
              <div className="flex gap-2 justify-end">
                <button onClick={() => setShowReject(false)}
                  className="px-3 py-1.5 text-xs font-semibold border border-border rounded-lg">Cancelar</button>
                <button onClick={handleReject} disabled={rejectSaving || !rejectReason.trim()}
                  className="px-3 py-1.5 text-xs font-bold text-white bg-danger rounded-lg disabled:opacity-40 flex items-center gap-1">
                  {rejectSaving && <div className="w-3 h-3 border-2 border-white border-t-transparent rounded-full animate-spin" />}
                  Confirmar Rejeição
                </button>
              </div>
            </div>
          )}

          {/* User info */}
          <div className="p-4 bg-[#f8fafc] rounded-xl border border-slate-100 space-y-3">
            <h3 className="text-xs font-bold text-muted-foreground uppercase tracking-wider">Dados do Solicitante</h3>
            <div className="grid grid-cols-1 md:grid-cols-2 gap-2">
              {[
                { icon: <User className="w-4 h-4 text-muted-foreground" />, label: 'Nome', value: userDetail.name },
                { icon: <Mail className="w-4 h-4 text-muted-foreground" />, label: 'E-mail', value: userDetail.email },
                { icon: <User className="w-4 h-4 text-muted-foreground" />, label: 'Login', value: userDetail.login },
                { icon: <ShieldCheck className="w-4 h-4 text-muted-foreground" />, label: 'Tipo', value: userDetail.auth_type === 'ad' ? 'AD / LDAP' : 'Senha Local' },
              ].map(({ icon, label, value }) => (
                <div key={label} className="flex items-start gap-2 bg-white p-2.5 rounded-lg border border-slate-100">
                  <div className="mt-0.5 flex-shrink-0">{icon}</div>
                  <div className="min-w-0">
                    <p className="text-[9px] font-bold text-muted-foreground uppercase tracking-wide">{label}</p>
                    <p className="text-xs font-medium text-foreground truncate">{value}</p>
                  </div>
                </div>
              ))}
            </div>
            <div className="text-[10px] text-muted-foreground">
              Solicitação em: <strong>{fmtDate(userDetail.created_at)}</strong>
            </div>
          </div>

          {/* Acesso operacional */}
          <section className="space-y-3">
            <div className="flex items-center justify-between border-b border-border pb-2">
              <h3 className="text-xs font-bold text-muted-foreground uppercase tracking-wider">
                Acesso Operacional
                {buConfigs.length > 0 && (
                  <span className="ml-2 text-primary font-bold">({buConfigs.length} BU{buConfigs.length > 1 ? 's' : ''})</span>
                )}
              </h3>
              {availableBusToAdd.length > 0 && !showAddBu && (
                <button type="button" onClick={() => setShowAddBu(true)}
                  className="text-[10px] font-bold text-primary hover:text-primary/80 flex items-center gap-1">
                  <Plus className="w-3 h-3" /> Adicionar BU
                </button>
              )}
            </div>

            {!canUpdate && (
              <div className="p-3 bg-amber-50 border border-amber-200 rounded-lg text-[10px] text-amber-700 font-medium">
                Você tem apenas permissão de visualização. Não é possível aprovar/rejeitar.
              </div>
            )}

            {/* Add BU form */}
            {showAddBu && (
              <div className="border border-primary/20 bg-primary/5 rounded-lg p-3 space-y-3">
                <p className="text-[10px] font-bold text-primary">Vincular Business Unit</p>
                <div className="grid grid-cols-1 md:grid-cols-2 gap-2">
                  <div className="space-y-1">
                    <label className="text-[10px] font-bold text-foreground block">Business Unit</label>
                    <SearchableSelect
                      value={addBuId} onChange={setAddBuId}
                      options={availableBusToAdd.map(b => ({ value: String(b.id), label: b.name }))}
                      placeholder="Selecione..."
                    />
                  </div>
                  <div className="space-y-1">
                    <label className="text-[10px] font-bold text-foreground block">Papel Funcional</label>
                    <SearchableSelect
                      value={addRoleId} onChange={setAddRoleId}
                      options={(accessData?.availableRoles ?? []).map(r => ({ value: String(r.id), label: r.name }))}
                      placeholder="Selecione..."
                    />
                  </div>
                </div>
                <div className="flex items-center gap-4">
                  <label className="flex items-center gap-1.5 cursor-pointer text-xs">
                    <input type="radio" name="addMode" value="GLOBAL_BU" checked={addMode === 'GLOBAL_BU'} onChange={() => setAddMode('GLOBAL_BU')} className="accent-primary" />
                    <Globe className="w-3 h-3 text-green-600" /> Todos os projetos
                  </label>
                  <label className="flex items-center gap-1.5 cursor-pointer text-xs">
                    <input type="radio" name="addMode" value="PROJECT_RESTRICTED" checked={addMode === 'PROJECT_RESTRICTED'} onChange={() => setAddMode('PROJECT_RESTRICTED')} className="accent-primary" />
                    <Lock className="w-3 h-3 text-blue-600" /> Projetos específicos
                  </label>
                </div>
                <div className="flex justify-end gap-2">
                  <button onClick={() => setShowAddBu(false)} className="text-xs font-semibold text-muted-foreground">Cancelar</button>
                  <button onClick={handleAddBu} disabled={!addBuId || !addRoleId}
                    className="text-xs font-bold text-white bg-primary px-3 py-1.5 rounded-lg disabled:opacity-40">
                    Confirmar
                  </button>
                </div>
              </div>
            )}

            {/* Empty state */}
            {buConfigs.length === 0 && !showAddBu && canUpdate && (
              <div className="text-center py-8 bg-[#f8fafc] rounded-lg border border-dashed border-border">
                <Building className="w-8 h-8 text-muted-foreground/30 mx-auto mb-2" />
                <p className="text-xs font-semibold text-foreground">Nenhuma BU configurada</p>
                <p className="text-[10px] text-muted-foreground mt-1">Configure pelo menos uma BU para aprovar o acesso.</p>
                <button onClick={() => setShowAddBu(true)}
                  className="mt-3 text-xs font-bold text-primary hover:underline flex items-center gap-1 mx-auto">
                  <Plus className="w-3.5 h-3.5" /> Adicionar Business Unit
                </button>
              </div>
            )}

            {/* BU cards */}
            <div className="space-y-3">
              {buConfigs.map((config, idx) => {
                const roleName = accessData?.availableRoles.find(r => r.id === config.roleId)?.name || `Papel ${config.roleId}`;
                return (
                  <div key={config.businessUnitId} className="border border-border rounded-lg overflow-hidden">
                    <div className="flex items-center justify-between px-4 py-3 bg-[#f9fafb] border-b border-border">
                      <div className="flex items-center gap-2">
                        <div className={`w-2 h-2 rounded-full ${config.accessMode === 'GLOBAL_BU' ? 'bg-green-500' : 'bg-blue-500'}`} />
                        <span className="text-xs font-bold text-foreground">{config.businessUnitName}</span>
                        <span className="text-[10px] border border-border px-1.5 py-0.5 rounded bg-white text-muted-foreground font-semibold">{roleName}</span>
                      </div>
                      {canUpdate && (
                        <button onClick={() => setBuConfigs(prev => prev.filter((_, i) => i !== idx))}
                          className="text-muted-foreground hover:text-danger p-1 rounded transition-colors">
                          <X className="w-3.5 h-3.5" />
                        </button>
                      )}
                    </div>

                    <div className="p-4 space-y-4">
                      {/* Role + scope */}
                      <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                        <div className="space-y-1">
                          <label className="text-[10px] font-bold text-foreground block">Papel Funcional</label>
                          <SearchableSelect
                            value={String(config.roleId)}
                            onChange={v => { if (v) handleRoleChange(idx, parseInt(v, 10)); }}
                            disabled={!canUpdate}
                            options={(accessData?.availableRoles ?? []).map(r => ({ value: String(r.id), label: r.name }))}
                          />
                        </div>
                        <div className="space-y-1">
                          <label className="text-[10px] font-bold text-foreground block">Escopo de Acesso</label>
                          <div className="flex items-center gap-4 pt-1.5">
                            <label className="flex items-center gap-1.5 cursor-pointer">
                              <input type="radio" name={`scope-${config.businessUnitId}`} value="GLOBAL_BU"
                                checked={config.accessMode === 'GLOBAL_BU'}
                                onChange={() => update(idx, { accessMode: 'GLOBAL_BU', projectIds: [], projects: [] })}
                                disabled={!canUpdate} className="accent-primary" />
                              <Globe className="w-3 h-3 text-green-600" />
                              <span className="text-xs">Todos os projetos</span>
                            </label>
                            <label className="flex items-center gap-1.5 cursor-pointer">
                              <input type="radio" name={`scope-${config.businessUnitId}`} value="PROJECT_RESTRICTED"
                                checked={config.accessMode === 'PROJECT_RESTRICTED'}
                                onChange={() => update(idx, { accessMode: 'PROJECT_RESTRICTED' })}
                                disabled={!canUpdate} className="accent-primary" />
                              <Lock className="w-3 h-3 text-blue-600" />
                              <span className="text-xs">Projetos específicos</span>
                            </label>
                          </div>
                        </div>
                      </div>

                      {/* Project selector */}
                      {config.accessMode === 'PROJECT_RESTRICTED' && (
                        <div className="border border-border rounded-lg p-3 bg-blue-50/30 space-y-2">
                          <p className="text-[10px] font-bold text-foreground">Projetos autorizados — {config.businessUnitName}</p>
                          {canUpdate && (
                            <div className="flex gap-2">
                              <div className="relative flex-1">
                                <Search className="w-3.5 h-3.5 text-muted-foreground absolute left-2.5 top-1/2 -translate-y-1/2" />
                                <input type="text" value={config.projectSearch}
                                  onChange={e => update(idx, { projectSearch: e.target.value })}
                                  onKeyDown={e => e.key === 'Enter' && handleSearchProjects(idx)}
                                  placeholder="Buscar projetos..." className="w-full text-xs border border-border rounded-lg pl-8 pr-3 py-2 bg-white focus:ring-1 focus:ring-primary" />
                              </div>
                              <button onClick={() => handleSearchProjects(idx)} disabled={config.loadingProjects}
                                className="bg-primary text-white text-xs font-bold px-3 py-2 rounded-lg shadow-sm disabled:opacity-50">
                                {config.loadingProjects ? <div className="w-3.5 h-3.5 border-2 border-white border-t-transparent rounded-full animate-spin" /> : <Search className="w-3.5 h-3.5" />}
                              </button>
                            </div>
                          )}
                          {config.projectResults.length > 0 && (
                            <div className="border border-border rounded-lg bg-white max-h-28 overflow-y-auto divide-y">
                              {config.projectResults.map(p => {
                                const added = config.projectIds.includes(p.id);
                                return (
                                  <button key={p.id} type="button"
                                    onClick={() => !added && update(idx, { projectIds: [...config.projectIds, p.id], projects: [...config.projects, p], projectResults: [] })}
                                    disabled={added}
                                    className={`w-full text-left px-3 py-2 text-xs flex justify-between hover:bg-slate-50 ${added ? 'opacity-40 cursor-not-allowed' : ''}`}>
                                    <span className="font-medium">{p.nome_projeto}</span>
                                    <span className="text-muted-foreground">{p.codigo_projeto}</span>
                                  </button>
                                );
                              })}
                            </div>
                          )}
                          {config.projects.length === 0 && (
                            <p className="text-[10px] text-amber-700 bg-amber-50 border border-amber-200 rounded px-2.5 py-1.5">
                              <AlertTriangle className="w-3 h-3 inline mr-1" />Pelo menos 1 projeto é obrigatório.
                            </p>
                          )}
                          <div className="space-y-1.5">
                            {config.projects.map(p => (
                              <div key={p.id} className="flex items-center justify-between bg-white border border-border rounded px-2.5 py-1.5 text-xs">
                                <div className="flex items-center gap-2">
                                  <Check className="w-3 h-3 text-blue-600" />
                                  <span className="font-medium">{p.nome_projeto}</span>
                                  <span className="text-muted-foreground">{p.codigo_projeto}</span>
                                </div>
                                {canUpdate && (
                                  <button onClick={() => update(idx, { projectIds: config.projectIds.filter(id => id !== p.id), projects: config.projects.filter(pr => pr.id !== p.id) })}
                                    className="text-danger hover:text-danger/80">
                                    <X className="w-3.5 h-3.5" />
                                  </button>
                                )}
                              </div>
                            ))}
                          </div>
                        </div>
                      )}

                      {/* CRUD summary */}
                      <div className="border-t border-border pt-3">
                        <button type="button" onClick={() => update(idx, { showCrud: !config.showCrud })}
                          className="flex items-center gap-1.5 text-[10px] font-bold text-muted-foreground hover:text-foreground">
                          {config.showCrud ? <ChevronDown className="w-3.5 h-3.5" /> : <ChevronRight className="w-3.5 h-3.5" />}
                          Permissões herdadas ({roleName})
                        </button>
                        {config.showCrud && config.permissionsSummary.length > 0 && (
                          <div className="mt-2 overflow-x-auto">
                            <table className="w-full text-[10px] border-collapse min-w-[260px]">
                              <thead>
                                <tr className="bg-[#f9fafb]">
                                  <th className="px-2 py-1 text-left font-bold text-muted-foreground border border-border">Módulo</th>
                                  {['C','R','U','D'].map(l => <th key={l} className="px-2 py-1 text-center font-bold text-muted-foreground border border-border w-7">{l}</th>)}
                                </tr>
                              </thead>
                              <tbody>
                                {config.permissionsSummary.map(p => (
                                  <tr key={p.module_name} className={[p.can_create, p.can_read, p.can_update, p.can_delete].some(Boolean) ? '' : 'opacity-40'}>
                                    <td className="px-2 py-1 border border-border text-foreground font-medium truncate max-w-[120px]" title={MODULE_LABELS[p.module_name] || p.module_name}>
                                      {MODULE_LABELS[p.module_name] || p.module_name}
                                    </td>
                                    {[p.can_create, p.can_read, p.can_update, p.can_delete].map((flag, i) => (
                                      <td key={i} className="px-2 py-1 text-center border border-border">
                                        {flag ? <Check className="w-3 h-3 text-green-600 mx-auto" /> : <span className="text-muted-foreground">–</span>}
                                      </td>
                                    ))}
                                  </tr>
                                ))}
                              </tbody>
                            </table>
                          </div>
                        )}
                      </div>
                    </div>
                  </div>
                );
              })}
            </div>
          </section>
        </div>
      )}
    </AppDrawer>
  );
};

// Suppress unused import warning
void maskBRL;
