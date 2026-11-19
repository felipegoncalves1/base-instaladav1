import React, { useState, useEffect, useCallback } from 'react';
import { AppDrawer } from './AppDrawer';
import api from '../services/api';
import { SkeletonUserAccessCard } from './ui/SkeletonForm';
import { SearchableSelect } from './SearchableSelect';
import {
  Plus, X, ChevronDown, ChevronRight, Search, Globe, Lock, AlertTriangle, Check
} from 'lucide-react';

// ─── Types ───────────────────────────────────────────────────────────────────

interface ProjectInfo {
  id: number;
  codigo_projeto: string;
  nome_projeto: string;
}

interface PermissionSummaryRow {
  module_name: string;
  description: string | null;
  can_create: boolean;
  can_read: boolean;
  can_update: boolean;
  can_delete: boolean;
}

type AccessMode = 'GLOBAL_BU' | 'PROJECT_RESTRICTED';

interface LocalBuConfig {
  businessUnitId: number;
  businessUnitName: string;
  roleId: number;
  accessMode: AccessMode;
  projectIds: number[];
  projects: ProjectInfo[];
  permissionsSummary: PermissionSummaryRow[];
  showCrud: boolean;
  projectSearch: string;
  projectResults: ProjectInfo[];
  loadingProjects: boolean;
}

interface AccessPayload {
  user: {
    id: number;
    name: string;
    email: string;
    login: string;
    status: string;
    auth_type: string;
  };
  businessUnits: Array<{
    businessUnitId: number;
    businessUnitName: string;
    roleId: number;
    roleName: string;
    accessMode: AccessMode;
    projectIds: number[];
    projects: ProjectInfo[];
    permissionsSummary: PermissionSummaryRow[];
  }>;
  availableRoles: Array<{ id: number; name: string }>;
  availableBusinessUnits: Array<{ id: number; name: string; code: string }>;
}

interface Props {
  userId: number | null;
  onClose: () => void;
  onSaved: () => void;
  showToast: (type: 'success' | 'error' | 'info', message: string) => void;
}

// ─── Permission CRUD Summary ──────────────────────────────────────────────────

const CRUD_LABELS = ['C', 'R', 'U', 'D'] as const;
const MODULE_LABELS: Record<string, string> = {
  dashboard: 'Dashboard', base_instalada: 'Base Instalada', ativos: 'Ativos',
  projetos: 'Projetos', contratos: 'Contratos', clientes: 'Clientes',
  fabricantes: 'Fabricantes', tecnologias: 'Tecnologias', tipos_ativo: 'Tipos de Ativo',
  modelos_ativo: 'Modelos de Ativo', usuarios: 'Usuários', papeis_permissoes: 'Papéis e Permissões',
  business_units: 'Business Units', smtp: 'E-mail/SMTP', auditoria: 'Auditoria',
  seguranca: 'Segurança', configuracoes_ldap: 'Autenticação AD', aprovacao_usuarios: 'Aprovação Usuários',
};

const CrudSummary: React.FC<{ permissions: PermissionSummaryRow[] }> = ({ permissions }) => {
  const active = permissions.filter(p => p.can_create || p.can_read || p.can_update || p.can_delete);
  if (active.length === 0) {
    return <p className="text-[10px] text-muted-foreground italic">Nenhuma permissão concedida para este papel.</p>;
  }
  return (
    <div className="overflow-x-auto">
      <table className="w-full text-[10px] border-collapse min-w-[320px]">
        <thead>
          <tr className="bg-[#f9fafb]">
            <th className="px-2 py-1.5 text-left font-bold text-muted-foreground uppercase tracking-wider border border-border">Módulo</th>
            {CRUD_LABELS.map(l => (
              <th key={l} className="px-2 py-1.5 text-center font-bold text-muted-foreground uppercase tracking-wider border border-border w-8">{l}</th>
            ))}
          </tr>
        </thead>
        <tbody>
          {permissions.map(p => {
            const flags = [p.can_create, p.can_read, p.can_update, p.can_delete];
            const hasAny = flags.some(Boolean);
            return (
              <tr key={p.module_name} className={hasAny ? '' : 'opacity-40'}>
                <td className="px-2 py-1 text-foreground font-medium border border-border truncate max-w-[120px]" title={MODULE_LABELS[p.module_name] || p.module_name}>
                  {MODULE_LABELS[p.module_name] || p.module_name}
                </td>
                {flags.map((flag, i) => (
                  <td key={i} className="px-2 py-1 text-center border border-border">
                    {flag
                      ? <Check className="w-3 h-3 text-green-600 mx-auto" />
                      : <span className="text-muted-foreground">–</span>
                    }
                  </td>
                ))}
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
};

// ─── Main Component ───────────────────────────────────────────────────────────

export const UserAccessDrawer: React.FC<Props> = ({ userId, onClose, onSaved, showToast }) => {
  const [loading, setLoading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [savingProfile, setSavingProfile] = useState(false);
  const [savingStatus, setSavingStatus] = useState(false);

  const [accessData, setAccessData] = useState<AccessPayload | null>(null);

  // Local copies for editing
  const [buConfigs, setBuConfigs] = useState<LocalBuConfig[]>([]);
  const [editName, setEditName] = useState('');
  const [editEmail, setEditEmail] = useState('');
  const [editLogin, setEditLogin] = useState('');
  const [editDepartment, setEditDepartment] = useState('');
  const [editPosition, setEditPosition] = useState('');
  const [editStatus, setEditStatus] = useState('');

  // Add-BU form
  const [showAddBu, setShowAddBu] = useState(false);
  const [addBuId, setAddBuId] = useState('');
  const [addRoleId, setAddRoleId] = useState('');
  const [addAccessMode, setAddAccessMode] = useState<AccessMode>('GLOBAL_BU');

  // Role permissions cache: roleId → permissions
  const [rolePermsCache, setRolePermsCache] = useState<Record<number, PermissionSummaryRow[]>>({});

  const loadAccess = useCallback(async () => {
    if (!userId) return;
    setLoading(true);
    try {
      const res = await api.get(`/v1/admin/users/${userId}/access`);
      const data: AccessPayload = res.data.data;
      setAccessData(data);

      // Initialize local BU configs
      setBuConfigs(data.businessUnits.map(bu => ({
        businessUnitId: bu.businessUnitId,
        businessUnitName: bu.businessUnitName,
        roleId: bu.roleId,
        accessMode: bu.accessMode,
        projectIds: bu.projectIds,
        projects: bu.projects,
        permissionsSummary: bu.permissionsSummary,
        showCrud: false,
        projectSearch: '',
        projectResults: [],
        loadingProjects: false,
      })));

      setEditName(data.user.name || '');
      setEditEmail(data.user.email || '');
      setEditLogin(data.user.login || '');
      setEditDepartment('');
      setEditPosition('');
      setEditStatus(data.user.status);

      // Load full user details for department/position
      const detailRes = await api.get(`/users/${userId}`);
      const detail = detailRes.data.data;
      setEditDepartment(detail.department || '');
      setEditPosition(detail.position || '');
    } catch (err: any) {
      showToast('error', err.response?.data?.error || 'Erro ao carregar dados do usuário.');
    } finally {
      setLoading(false);
    }
  }, [userId, showToast]);

  useEffect(() => {
    if (userId) loadAccess();
  }, [userId, loadAccess]);

  // ── Role permissions lazy loading ──────────────────────────────────────────

  const fetchRolePermissions = useCallback(async (roleId: number): Promise<PermissionSummaryRow[]> => {
    if (rolePermsCache[roleId]) return rolePermsCache[roleId];
    try {
      const res = await api.get('/permissions', { params: { role_id: roleId } });
      const perms: PermissionSummaryRow[] = (res.data.data || []).map((p: any) => ({
        module_name: p.module_name,
        description: p.description || null,
        can_create: !!p.can_create,
        can_read: !!p.can_read,
        can_update: !!p.can_update,
        can_delete: !!p.can_delete,
      }));
      setRolePermsCache(prev => ({ ...prev, [roleId]: perms }));
      return perms;
    } catch {
      return [];
    }
  }, [rolePermsCache]);

  // ── BU config mutations ────────────────────────────────────────────────────

  const updateBuConfig = (idx: number, patch: Partial<LocalBuConfig>) => {
    setBuConfigs(prev => prev.map((c, i) => i === idx ? { ...c, ...patch } : c));
  };

  const handleRoleChange = async (idx: number, newRoleId: number) => {
    const perms = await fetchRolePermissions(newRoleId);
    const roleName = accessData?.availableRoles.find(r => r.id === newRoleId)?.name || '';
    updateBuConfig(idx, { roleId: newRoleId, permissionsSummary: perms });
    // Update roleName display if needed — we store it locally
    setBuConfigs(prev => prev.map((c, i) => i === idx ? { ...c, roleId: newRoleId, permissionsSummary: perms, businessUnitName: c.businessUnitName } : c));
    void roleName; // display is derived from accessData.availableRoles
  };

  const handleAccessModeChange = (idx: number, mode: AccessMode) => {
    updateBuConfig(idx, {
      accessMode: mode,
      projectIds: mode === 'GLOBAL_BU' ? [] : buConfigs[idx].projectIds,
      projects: mode === 'GLOBAL_BU' ? [] : buConfigs[idx].projects,
    });
  };

  const handleSearchProjects = async (idx: number) => {
    const config = buConfigs[idx];
    updateBuConfig(idx, { loadingProjects: true, projectResults: [] });
    try {
      const res = await api.get(`/v1/admin/projects-by-bu/${config.businessUnitId}`, {
        params: { search: config.projectSearch || undefined },
      });
      updateBuConfig(idx, { projectResults: res.data.data || [], loadingProjects: false });
    } catch {
      updateBuConfig(idx, { loadingProjects: false, projectResults: [] });
      showToast('error', 'Erro ao buscar projetos.');
    }
  };

  const handleAddProject = (idx: number, project: ProjectInfo) => {
    const config = buConfigs[idx];
    if (config.projectIds.includes(project.id)) return;
    updateBuConfig(idx, {
      projectIds: [...config.projectIds, project.id],
      projects: [...config.projects, project],
      projectSearch: '',
      projectResults: [],
    });
  };

  const handleRemoveProject = (idx: number, projectId: number) => {
    const config = buConfigs[idx];
    updateBuConfig(idx, {
      projectIds: config.projectIds.filter(id => id !== projectId),
      projects: config.projects.filter(p => p.id !== projectId),
    });
  };

  const handleRemoveBu = (idx: number) => {
    setBuConfigs(prev => prev.filter((_, i) => i !== idx));
  };

  const handleAddBu = async () => {
    if (!addBuId || !addRoleId) {
      showToast('error', 'Selecione uma Business Unit e um Papel.');
      return;
    }
    const buIdNum = parseInt(addBuId, 10);
    const roleIdNum = parseInt(addRoleId, 10);

    if (buConfigs.some(c => c.businessUnitId === buIdNum)) {
      showToast('error', 'Esta Business Unit já está vinculada.');
      return;
    }

    const bu = accessData?.availableBusinessUnits.find(b => b.id === buIdNum);
    const perms = await fetchRolePermissions(roleIdNum);

    setBuConfigs(prev => [...prev, {
      businessUnitId: buIdNum,
      businessUnitName: bu?.name || String(buIdNum),
      roleId: roleIdNum,
      accessMode: addAccessMode,
      projectIds: [],
      projects: [],
      permissionsSummary: perms,
      showCrud: false,
      projectSearch: '',
      projectResults: [],
      loadingProjects: false,
    }]);

    setAddBuId('');
    setAddRoleId('');
    setAddAccessMode('GLOBAL_BU');
    setShowAddBu(false);
  };

  // ── Save handlers ──────────────────────────────────────────────────────────

  const handleSaveProfile = async () => {
    if (!userId) return;
    const isAd = accessData?.user.auth_type === 'ad';

    if (!isAd && (!editName || !editEmail || !editLogin)) {
      showToast('error', 'Nome, e-mail e login são obrigatórios.');
      return;
    }

    setSavingProfile(true);
    try {
      // AD users: only department and position are editable
      const payload = isAd
        ? { department: editDepartment || null, position: editPosition || null }
        : { name: editName, email: editEmail, login: editLogin, department: editDepartment || null, position: editPosition || null };

      await api.patch(`/users/${userId}`, payload);
      showToast('success', 'Dados do usuário atualizados.');
      await loadAccess();
    } catch (err: any) {
      showToast('error', err.response?.data?.error || 'Erro ao salvar dados.');
    } finally {
      setSavingProfile(false);
    }
  };

  const handleSaveStatus = async () => {
    if (!userId) return;
    setSavingStatus(true);
    try {
      await api.patch(`/users/${userId}/status`, { status: editStatus });
      showToast('success', 'Status atualizado com sucesso.');
      await loadAccess();
      onSaved();
    } catch (err: any) {
      showToast('error', err.response?.data?.error || 'Erro ao salvar status.');
    } finally {
      setSavingStatus(false);
    }
  };

  const handleSaveAccess = async () => {
    if (!userId) return;

    // Validate PROJECT_RESTRICTED configs have projects
    for (const config of buConfigs) {
      if (config.accessMode === 'PROJECT_RESTRICTED' && config.projectIds.length === 0) {
        showToast('error', `Acesso por projetos requer pelo menos 1 projeto em "${config.businessUnitName}".`);
        return;
      }
    }

    setSaving(true);
    try {
      await api.put(`/v1/admin/users/${userId}/access`, {
        businessUnits: buConfigs.map(c => ({
          businessUnitId: c.businessUnitId,
          roleId: c.roleId,
          accessMode: c.accessMode,
          projectIds: c.projectIds,
        })),
      });
      showToast('success', 'Acessos do usuário atualizados com sucesso.');
      await loadAccess();
      onSaved();

      // Show reminder if user edited their own access
      // (actorId comparison not available on frontend — show generic reminder)
    } catch (err: any) {
      showToast('error', err.response?.data?.error || 'Erro ao salvar acessos.');
    } finally {
      setSaving(false);
    }
  };

  const handleDelete = async () => {
    if (!userId || !accessData) return;
    if (!window.confirm(`Confirma exclusão do usuário "${accessData.user.name}"?`)) return;
    try {
      await api.delete(`/users/${userId}`);
      showToast('success', 'Usuário excluído com sucesso.');
      onSaved();
      onClose();
    } catch (err: any) {
      showToast('error', err.response?.data?.error || 'Erro ao excluir usuário.');
    }
  };

  // ── Derived values ────────────────────────────────────────────────────────

  const availableBusToAdd = accessData?.availableBusinessUnits.filter(
    b => !buConfigs.some(c => c.businessUnitId === b.id)
  ) || [];

  // ── Render ────────────────────────────────────────────────────────────────

  const isOpen = userId !== null;

  return (
    <AppDrawer
      open={isOpen}
      onClose={onClose}
      title={accessData ? `Gerenciar Conta: ${accessData.user.name}` : 'Gerenciar Conta'}
      description={accessData ? `${accessData.user.auth_type === 'ad' ? 'AD / LDAP' : 'Manual'} · ${accessData.user.login}` : undefined}
      size="xl"
      footer={
        <div className="flex items-center justify-between w-full">
          <button
            type="button"
            onClick={handleDelete}
            disabled={saving}
            className="text-danger hover:text-danger/80 text-xs font-semibold transition-colors disabled:opacity-40"
          >
            Excluir usuário
          </button>
          <div className="flex items-center space-x-2">
            <button
              type="button"
              onClick={onClose}
              className="bg-white border border-border text-foreground hover:bg-[#f9fafb] px-4 py-2 rounded-lg text-xs font-semibold"
            >
              Fechar
            </button>
            <button
              type="button"
              onClick={handleSaveAccess}
              disabled={saving || loading}
              className="bg-primary hover:bg-primary/95 text-white px-4 py-2 rounded-lg text-xs font-bold shadow-sm disabled:opacity-50 flex items-center space-x-1.5"
            >
              {saving && <div className="w-3.5 h-3.5 border-2 border-white border-t-transparent rounded-full animate-spin" />}
              <span>Salvar Acessos</span>
            </button>
          </div>
        </div>
      }
    >
      {loading ? (
        <SkeletonUserAccessCard />
      ) : !accessData ? null : (
        <div className="space-y-5">
          {/* ── AD notice ─────────────────────────────────────────────────── */}
          {accessData.user.auth_type === 'ad' && (
            <div className="flex items-start space-x-2 p-3 bg-blue-50 border border-blue-200 rounded-lg">
              <AlertTriangle className="w-4 h-4 text-blue-600 flex-shrink-0 mt-0.5" />
              <p className="text-[10px] text-blue-700 font-medium">
                Usuário autenticado via AD. Nome, e-mail e login são gerenciados pelo Active Directory e não podem ser alterados aqui.
                Departamento e cargo podem ser editados normalmente.
              </p>
            </div>
          )}

          {/* ── Dados do usuário ────────────────────────────────────────────── */}
          <section className="space-y-3 border border-border rounded-lg p-4 bg-[#f9fafb]">
            <div className="flex items-center justify-between">
              <h4 className="text-xs font-bold text-foreground">Dados do Usuário</h4>
              <button
                type="button"
                onClick={handleSaveProfile}
                disabled={savingProfile}
                className="text-xs font-semibold text-primary hover:text-primary/80 flex items-center space-x-1 disabled:opacity-50"
              >
                {savingProfile && <div className="w-3 h-3 border-2 border-primary border-t-transparent rounded-full animate-spin" />}
                <span>Salvar Dados</span>
              </button>
            </div>
            <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
              {/* Nome, e-mail e login: editáveis apenas para usuários locais */}
              {[
                { label: 'Nome', value: editName, setter: setEditName, type: 'text', adLocked: true },
                { label: 'E-mail', value: editEmail, setter: setEditEmail, type: 'email', adLocked: true },
                { label: 'Login', value: editLogin, setter: setEditLogin, type: 'text', adLocked: true },
                { label: 'Departamento', value: editDepartment, setter: setEditDepartment, type: 'text', adLocked: false },
              ].map(({ label, value, setter, type, adLocked }) => {
                const isLocked = adLocked && accessData.user.auth_type === 'ad';
                return (
                  <div key={label} className="space-y-1">
                    <label className="text-[10px] font-bold text-foreground block">{label}</label>
                    <input
                      type={type}
                      value={value}
                      disabled={isLocked}
                      onChange={e => !isLocked && setter(e.target.value)}
                      title={isLocked ? 'Gerenciado pelo Active Directory' : undefined}
                      className={`w-full text-xs font-medium border border-border rounded-lg px-3 py-2 text-foreground focus:ring-1 focus:ring-primary ${isLocked ? 'bg-[#f3f4f6] text-muted-foreground cursor-not-allowed' : 'bg-white'}`}
                    />
                  </div>
                );
              })}
              <div className="space-y-1 md:col-span-2">
                <label className="text-[10px] font-bold text-foreground block">Cargo / Função</label>
                <input
                  type="text"
                  value={editPosition}
                  onChange={e => setEditPosition(e.target.value)}
                  className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                />
              </div>
            </div>
          </section>

          {/* ── Status de Acesso ───────────────────────────────────────────── */}
          <section className="space-y-2 border border-border rounded-lg p-4">
            <div className="flex items-center justify-between">
              <h4 className="text-xs font-bold text-foreground">Status de Acesso</h4>
              <button
                type="button"
                onClick={handleSaveStatus}
                disabled={savingStatus}
                className="text-xs font-semibold text-primary hover:text-primary/80 flex items-center space-x-1 disabled:opacity-50"
              >
                {savingStatus && <div className="w-3 h-3 border-2 border-primary border-t-transparent rounded-full animate-spin" />}
                <span>Salvar Status</span>
              </button>
            </div>
            <select
              value={editStatus}
              onChange={e => setEditStatus(e.target.value)}
              className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
            >
              <option value="ATIVO">Ativo</option>
              <option value="BLOQUEADO">Bloqueado</option>
              <option value="INATIVO">Inativo</option>
              <option value="PENDENTE">Pendente</option>
            </select>
          </section>

          {/* ── Acesso por Business Unit ───────────────────────────────────── */}
          <section className="space-y-3">
            <div className="flex items-center justify-between border-b border-border pb-2">
              <h4 className="text-xs font-bold text-foreground">Acesso por Business Unit</h4>
              {availableBusToAdd.length > 0 && !showAddBu && (
                <button
                  type="button"
                  onClick={() => setShowAddBu(true)}
                  className="text-primary hover:text-primary/80 text-[10px] font-bold flex items-center space-x-1"
                >
                  <Plus className="w-3 h-3" />
                  <span>Adicionar BU</span>
                </button>
              )}
            </div>

            {/* Add BU form */}
            {showAddBu && (
              <div className="border border-primary/20 bg-primary/5 rounded-lg p-3 space-y-3">
                <p className="text-[10px] font-bold text-primary">Nova vinculação de Business Unit</p>
                <div className="grid grid-cols-1 md:grid-cols-2 gap-2">
                  <div className="space-y-1">
                    <label className="text-[10px] font-bold text-foreground block">Business Unit</label>
                    <SearchableSelect
                      value={addBuId}
                      onChange={setAddBuId}
                      options={availableBusToAdd.map(b => ({ value: String(b.id), label: b.name }))}
                      placeholder="Selecione..."
                    />
                  </div>
                  <div className="space-y-1">
                    <label className="text-[10px] font-bold text-foreground block">Papel Funcional</label>
                    <SearchableSelect
                      value={addRoleId}
                      onChange={setAddRoleId}
                      options={accessData.availableRoles.map(r => ({ value: String(r.id), label: r.name }))}
                      placeholder="Selecione..."
                    />
                  </div>
                </div>
                <div className="space-y-1">
                  <label className="text-[10px] font-bold text-foreground block">Escopo de Acesso</label>
                  <div className="flex items-center space-x-4">
                    <label className="flex items-center space-x-1.5 cursor-pointer">
                      <input type="radio" name="addMode" value="GLOBAL_BU" checked={addAccessMode === 'GLOBAL_BU'} onChange={() => setAddAccessMode('GLOBAL_BU')} className="accent-primary" />
                      <span className="text-xs font-medium text-foreground">Todos os projetos da BU</span>
                    </label>
                    <label className="flex items-center space-x-1.5 cursor-pointer">
                      <input type="radio" name="addMode" value="PROJECT_RESTRICTED" checked={addAccessMode === 'PROJECT_RESTRICTED'} onChange={() => setAddAccessMode('PROJECT_RESTRICTED')} className="accent-primary" />
                      <span className="text-xs font-medium text-foreground">Projetos específicos</span>
                    </label>
                  </div>
                </div>
                <div className="flex justify-end space-x-2">
                  <button type="button" onClick={() => setShowAddBu(false)} className="text-xs font-semibold text-muted-foreground hover:text-foreground">Cancelar</button>
                  <button type="button" onClick={handleAddBu} className="bg-primary hover:bg-primary/95 text-white text-xs font-bold px-3 py-1.5 rounded-lg shadow-sm">Confirmar</button>
                </div>
              </div>
            )}

            {/* BU cards */}
            {buConfigs.length === 0 ? (
              <div className="text-center py-8 bg-[#f9fafb] rounded-lg border border-border">
                <p className="text-xs text-muted-foreground">Usuário não possui nenhuma Business Unit vinculada.</p>
                <p className="text-[10px] text-muted-foreground mt-1">Use o botão "Adicionar BU" para vincular.</p>
              </div>
            ) : (
              <div className="space-y-3">
                {buConfigs.map((config, idx) => {
                  const roleName = accessData.availableRoles.find(r => r.id === config.roleId)?.name || `Papel ${config.roleId}`;
                  return (
                    <div key={config.businessUnitId} className="border border-border rounded-lg overflow-hidden">
                      {/* Card header */}
                      <div className="flex items-center justify-between px-4 py-3 bg-[#f9fafb] border-b border-border">
                        <div className="flex items-center space-x-2">
                          <div className={`w-2 h-2 rounded-full flex-shrink-0 ${config.accessMode === 'GLOBAL_BU' ? 'bg-green-500' : 'bg-blue-500'}`} />
                          <span className="text-xs font-bold text-foreground truncate max-w-[180px]" title={config.businessUnitName}>
                            {config.businessUnitName}
                          </span>
                          <span className="text-[10px] border border-border px-1.5 py-0.5 rounded bg-white text-muted-foreground font-semibold">
                            {roleName}
                          </span>
                        </div>
                        <button
                          type="button"
                          onClick={() => handleRemoveBu(idx)}
                          className="text-muted-foreground hover:text-danger transition-colors p-1 rounded"
                          title="Remover BU"
                        >
                          <X className="w-3.5 h-3.5" />
                        </button>
                      </div>

                      <div className="p-4 space-y-4">
                        {/* Role select */}
                        <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                          <div className="space-y-1">
                            <label className="text-[10px] font-bold text-foreground block">Papel Funcional</label>
                            <SearchableSelect
                              value={String(config.roleId)}
                              onChange={v => { if (v) handleRoleChange(idx, parseInt(v, 10)); }}
                              options={accessData.availableRoles.map(r => ({ value: String(r.id), label: r.name }))}
                            />
                          </div>

                          {/* Scope radio */}
                          <div className="space-y-1">
                            <label className="text-[10px] font-bold text-foreground block">Escopo de Acesso</label>
                            <div className="flex items-center space-x-4 pt-1.5">
                              <label className="flex items-center space-x-1.5 cursor-pointer group">
                                <input
                                  type="radio"
                                  name={`scope-${config.businessUnitId}`}
                                  value="GLOBAL_BU"
                                  checked={config.accessMode === 'GLOBAL_BU'}
                                  onChange={() => handleAccessModeChange(idx, 'GLOBAL_BU')}
                                  className="accent-primary"
                                />
                                <Globe className="w-3 h-3 text-green-600" />
                                <span className="text-xs font-medium text-foreground">Todos os projetos</span>
                              </label>
                              <label className="flex items-center space-x-1.5 cursor-pointer group">
                                <input
                                  type="radio"
                                  name={`scope-${config.businessUnitId}`}
                                  value="PROJECT_RESTRICTED"
                                  checked={config.accessMode === 'PROJECT_RESTRICTED'}
                                  onChange={() => handleAccessModeChange(idx, 'PROJECT_RESTRICTED')}
                                  className="accent-primary"
                                />
                                <Lock className="w-3 h-3 text-blue-600" />
                                <span className="text-xs font-medium text-foreground">Projetos específicos</span>
                              </label>
                            </div>
                          </div>
                        </div>

                        {/* Project selector (PROJECT_RESTRICTED only) */}
                        {config.accessMode === 'PROJECT_RESTRICTED' && (
                          <div className="space-y-2 border border-border rounded-lg p-3 bg-blue-50/50">
                            <p className="text-[10px] font-bold text-foreground">Projetos autorizados — {config.businessUnitName}</p>

                            {/* Search */}
                            <div className="flex items-center space-x-2">
                              <div className="relative flex-1">
                                <Search className="w-3.5 h-3.5 text-muted-foreground absolute left-2.5 top-1/2 -translate-y-1/2" />
                                <input
                                  type="text"
                                  value={config.projectSearch}
                                  onChange={e => updateBuConfig(idx, { projectSearch: e.target.value })}
                                  onKeyDown={e => e.key === 'Enter' && handleSearchProjects(idx)}
                                  placeholder="Buscar projetos..."
                                  className="w-full text-xs border border-border rounded-lg pl-8 pr-3 py-2 bg-white focus:ring-1 focus:ring-primary"
                                />
                              </div>
                              <button
                                type="button"
                                onClick={() => handleSearchProjects(idx)}
                                disabled={config.loadingProjects}
                                className="bg-primary hover:bg-primary/95 text-white text-xs font-bold px-3 py-2 rounded-lg shadow-sm disabled:opacity-50"
                              >
                                {config.loadingProjects ? (
                                  <div className="w-3.5 h-3.5 border-2 border-white border-t-transparent rounded-full animate-spin" />
                                ) : (
                                  <Search className="w-3.5 h-3.5" />
                                )}
                              </button>
                            </div>

                            {/* Search results */}
                            {config.projectResults.length > 0 && (
                              <div className="border border-border rounded-lg bg-white max-h-32 overflow-y-auto divide-y divide-border">
                                {config.projectResults.map(p => {
                                  const alreadyAdded = config.projectIds.includes(p.id);
                                  return (
                                    <button
                                      key={p.id}
                                      type="button"
                                      onClick={() => !alreadyAdded && handleAddProject(idx, p)}
                                      disabled={alreadyAdded}
                                      className={`w-full text-left px-3 py-2 text-xs hover:bg-[#f9fafb] flex items-center justify-between transition-colors ${alreadyAdded ? 'opacity-40 cursor-not-allowed' : ''}`}
                                    >
                                      <span className="font-medium text-foreground truncate">{p.nome_projeto}</span>
                                      <span className="text-[10px] text-muted-foreground ml-2 flex-shrink-0">{p.codigo_projeto}</span>
                                    </button>
                                  );
                                })}
                              </div>
                            )}

                            {config.projectResults.length === 0 && config.projectSearch && !config.loadingProjects && (
                              <p className="text-[10px] text-muted-foreground text-center py-2">Nenhum projeto encontrado para esta BU.</p>
                            )}

                            {/* Selected projects */}
                            {config.projects.length === 0 ? (
                              <p className="text-[10px] text-muted-foreground italic text-center py-2">
                                Nenhum projeto selecionado. Busque e adicione projetos desta BU.
                              </p>
                            ) : (
                              <div className="space-y-1.5 max-h-40 overflow-y-auto">
                                {config.projects.map(p => (
                                  <div key={p.id} className="flex items-center justify-between bg-white border border-border rounded px-2.5 py-1.5 text-xs">
                                    <div className="flex items-center space-x-2 min-w-0">
                                      <Check className="w-3 h-3 text-blue-600 flex-shrink-0" />
                                      <span className="font-medium text-foreground truncate">{p.nome_projeto}</span>
                                      <span className="text-[10px] text-muted-foreground flex-shrink-0">{p.codigo_projeto}</span>
                                    </div>
                                    <button
                                      type="button"
                                      onClick={() => handleRemoveProject(idx, p.id)}
                                      className="text-danger hover:text-danger/80 ml-2 flex-shrink-0"
                                    >
                                      <X className="w-3.5 h-3.5" />
                                    </button>
                                  </div>
                                ))}
                              </div>
                            )}

                            {config.accessMode === 'PROJECT_RESTRICTED' && config.projects.length === 0 && (
                              <div className="flex items-center space-x-1.5 text-[10px] text-yellow-700 bg-yellow-50 border border-yellow-200 rounded px-2.5 py-1.5">
                                <AlertTriangle className="w-3 h-3 flex-shrink-0" />
                                <span>Pelo menos um projeto deve ser selecionado para salvar.</span>
                              </div>
                            )}
                          </div>
                        )}

                        {/* CRUD summary (collapsible) */}
                        <div className="border-t border-border pt-3">
                          <button
                            type="button"
                            onClick={() => updateBuConfig(idx, { showCrud: !config.showCrud })}
                            className="flex items-center space-x-1.5 text-[10px] font-bold text-muted-foreground hover:text-foreground transition-colors"
                          >
                            {config.showCrud ? <ChevronDown className="w-3.5 h-3.5" /> : <ChevronRight className="w-3.5 h-3.5" />}
                            <span>Permissões herdadas do papel ({roleName})</span>
                          </button>
                          {config.showCrud && (
                            <div className="mt-2">
                              <p className="text-[10px] text-muted-foreground mb-2 italic">
                                Permissões CRUD são configuradas em Papéis e Permissões, não nesta tela.
                              </p>
                              <CrudSummary permissions={config.permissionsSummary} />
                            </div>
                          )}
                        </div>
                      </div>
                    </div>
                  );
                })}
              </div>
            )}
          </section>

          {/* Self-edit warning */}
          <div className="text-[10px] text-muted-foreground bg-[#f9fafb] border border-border rounded-lg px-3 py-2">
            Alterações nos acessos refletem no próximo login do usuário ou ao recarregar o contexto via <strong>/auth/me</strong>.
          </div>
        </div>
      )}
    </AppDrawer>
  );
};
