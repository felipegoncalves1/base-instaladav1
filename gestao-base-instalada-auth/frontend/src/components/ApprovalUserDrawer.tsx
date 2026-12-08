import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { AppDrawer } from './AppDrawer';
import { ConfirmDialog } from './ConfirmDialog';
import { SkeletonUserAccessCard } from './ui/SkeletonForm';
import api from '../services/api';
import { Building, Check, Plus, XCircle } from 'lucide-react';
import {
  Button,
  DialogCancelButton,
  ErrorState,
  Field,
  FormAlert,
  Textarea,
} from './ui';
import {
  AddBuForm,
  BuAccessCard,
  newBuAccessConfig,
  serializeBuAccess,
  type AccessMode,
  type BuAccessConfig,
  type BusinessUnitOption,
  type PermissionSummaryRow,
  type RoleOption,
} from './UserAccessDrawer';
import { authTypeLabel } from '../utils/enumLabels';
import { formatDateTime } from '../utils/format';
import { notifyApprovalsChanged } from '../hooks/usePendingApprovalsCount';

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
  availableRoles: RoleOption[];
  availableBusinessUnits: BusinessUnitOption[];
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
  const [saving, setSaving] = useState(false);
  const [userDetail, setUserDetail] = useState<PendingUserDetail | null>(null);
  const [accessData, setAccessData] = useState<AccessData | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const [buConfigs, setBuConfigs] = useState<BuAccessConfig[]>([]);
  const [initialAccessKey, setInitialAccessKey] = useState('[]');
  const [showAddBu, setShowAddBu] = useState(false);

  // Rejeição (confirmação com motivo obrigatório)
  const [rejectOpen, setRejectOpen] = useState(false);
  const [rejectReason, setRejectReason] = useState('');
  const [rejectError, setRejectError] = useState('');

  // Cache de permissões por perfil
  const [rolePermsCache, setRolePermsCache] = useState<Record<number, PermissionSummaryRow[]>>({});

  const fetchRolePerms = useCallback(async (roleId: number): Promise<PermissionSummaryRow[]> => {
    if (rolePermsCache[roleId]) return rolePermsCache[roleId];
    try {
      const res = await api.get('/permissions', { params: { role_id: roleId } });
      const perms: PermissionSummaryRow[] = (res.data.data || []).map((p: any) => ({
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
    setLoadError(null);
    setActionError(null);
    setBuConfigs([]);
    setInitialAccessKey('[]');
    setShowAddBu(false);
    setRejectOpen(false);
    setRejectReason('');
    setRejectError('');
    try {
      const [detailRes, accessRes] = await Promise.all([
        api.get(`/v1/admin/approval/pending/${userId}`),
        api.get(`/v1/admin/users/${userId}/access`),
      ]);
      setUserDetail(detailRes.data.data);
      const acc = accessRes.data.data;
      setAccessData({ availableRoles: acc.availableRoles, availableBusinessUnits: acc.availableBusinessUnits });
      // Se o usuário já tiver BUs (raro para PENDENTE), parte delas
      if (acc.businessUnits && acc.businessUnits.length > 0) {
        const configs: BuAccessConfig[] = [];
        for (const bu of acc.businessUnits) {
          const perms = await fetchRolePerms(bu.roleId);
          configs.push(newBuAccessConfig({
            businessUnitId: bu.businessUnitId,
            businessUnitName: bu.businessUnitName,
            roleId: bu.roleId,
            accessMode: bu.accessMode,
            projectIds: bu.projectIds,
            projects: bu.projects,
            permissionsSummary: perms,
          }));
        }
        setBuConfigs(configs);
        setInitialAccessKey(serializeBuAccess(configs));
      }
    } catch (err: any) {
      setLoadError(err.response?.data?.error || 'Erro ao carregar dados do cadastro.');
    } finally {
      setLoading(false);
    }
  // fetchRolePerms muda a cada entrada no cache; o carregamento depende só do usuário
   
  }, [userId]);

  useEffect(() => { if (userId) load(); }, [userId, load]);

  // ── Edição dos vínculos ───────────────────────────────────────────────────

  const patchBu = (businessUnitId: number, patch: Partial<BuAccessConfig>) =>
    setBuConfigs(prev => prev.map(c => (c.businessUnitId === businessUnitId ? { ...c, ...patch } : c)));

  const handleRoleChange = async (businessUnitId: number, roleId: number) => {
    patchBu(businessUnitId, { roleId });
    const perms = await fetchRolePerms(roleId);
    patchBu(businessUnitId, { permissionsSummary: perms });
  };

  const handleAddBu = async (businessUnitId: number, roleId: number, mode: AccessMode) => {
    if (buConfigs.some(c => c.businessUnitId === businessUnitId)) return;
    const bu = accessData?.availableBusinessUnits.find(b => b.id === businessUnitId);
    const perms = await fetchRolePerms(roleId);
    setBuConfigs(prev => [...prev, newBuAccessConfig({
      businessUnitId,
      businessUnitName: bu?.name || String(businessUnitId),
      roleId,
      accessMode: mode,
      permissionsSummary: perms,
    })]);
    setShowAddBu(false);
  };

  const handleSearchProjects = async (businessUnitId: number) => {
    const config = buConfigs.find(c => c.businessUnitId === businessUnitId);
    if (!config) return;
    patchBu(businessUnitId, { loadingProjects: true, projectResults: [] });
    try {
      const res = await api.get(`/v1/admin/projects-by-bu/${businessUnitId}`, { params: { search: config.projectSearch || undefined } });
      patchBu(businessUnitId, { projectResults: res.data.data || [], loadingProjects: false, searchedProjects: true });
    } catch {
      patchBu(businessUnitId, { loadingProjects: false, searchedProjects: true });
    }
  };

  // ── Aprovar ───────────────────────────────────────────────────────────────

  const canApprove = buConfigs.length > 0 && buConfigs.every(c => c.accessMode === 'GLOBAL_BU' || c.projectIds.length > 0);

  const handleApprove = async () => {
    if (!userId || !canApprove) return;
    setSaving(true);
    setActionError(null);
    try {
      await api.post(`/v1/admin/approval/${userId}/approve-full`, {
        businessUnits: buConfigs.map(c => ({
          businessUnitId: c.businessUnitId, roleId: c.roleId,
          accessMode: c.accessMode, projectIds: c.projectIds,
        })),
      });
      notifyApprovalsChanged();
      onApproved();
    } catch (err: any) {
      setActionError(err.response?.data?.error || 'Erro ao aprovar usuário.');
    } finally { setSaving(false); }
  };

  // ── Rejeitar ──────────────────────────────────────────────────────────────

  const handleReject = async () => {
    if (!userId) return;
    if (!rejectReason.trim()) {
      setRejectError('Informe o motivo da rejeição.');
      document.getElementById('rejeicao-motivo')?.focus();
      return;
    }
    setActionError(null);
    try {
      await api.post(`/v1/admin/approval/${userId}/reject`, { reason: rejectReason });
      setRejectOpen(false);
      notifyApprovalsChanged();
      onRejected();
    } catch (err: any) {
      setRejectOpen(false);
      setActionError(err.response?.data?.error || 'Erro ao rejeitar usuário.');
    }
  };

  const availableBusToAdd = accessData?.availableBusinessUnits.filter(b => !buConfigs.some(c => c.businessUnitId === b.id)) || [];
  const isDirty = useMemo(() => serializeBuAccess(buConfigs) !== initialAccessKey, [buConfigs, initialAccessKey]);

  const requesterRows = userDetail ? [
    { label: 'Nome', value: userDetail.name },
    { label: 'E-mail', value: userDetail.email },
    { label: 'Login', value: userDetail.login },
    { label: 'Tipo de login', value: authTypeLabel(userDetail.auth_type) },
    { label: 'Solicitado em', value: formatDateTime(userDetail.created_at) },
  ] : [];

  return (
    <>
      <AppDrawer
        open={userId !== null}
        onClose={onClose}
        isDirty={canUpdate && isDirty}
        title={userDetail ? `Analisar cadastro: ${userDetail.name}` : 'Analisar cadastro'}
        description="Configure o acesso operacional antes de aprovar."
        size="xl"
        footer={
          canUpdate ? (
            <div className="flex w-full flex-wrap items-center justify-between gap-2">
              <Button
                variant="secondary"
                leftIcon={<XCircle className="h-4 w-4" aria-hidden="true" />}
                onClick={() => { setRejectError(''); setRejectOpen(true); }}
                disabled={!userDetail || saving}
              >
                Rejeitar cadastro
              </Button>
              <div className="flex flex-wrap items-center gap-2">
                <DialogCancelButton disabled={saving}>Fechar</DialogCancelButton>
                <Button
                  onClick={handleApprove}
                  disabled={!canApprove}
                  loading={saving}
                  loadingText="Aprovando..."
                  leftIcon={<Check className="h-4 w-4" aria-hidden="true" />}
                >
                  Aprovar acesso
                </Button>
              </div>
            </div>
          ) : (
            <DialogCancelButton>Fechar</DialogCancelButton>
          )
        }
      >
        {loading ? (
          <SkeletonUserAccessCard />
        ) : loadError ? (
          <ErrorState title="Não foi possível carregar o cadastro." description={loadError} onRetry={load} />
        ) : !userDetail ? null : (
          <div className="space-y-5">
            {actionError && <FormAlert>{actionError}</FormAlert>}

            <section aria-labelledby="aprovacao-solicitante" className="space-y-3 rounded-lg border border-slate-200 p-4">
              <h3 id="aprovacao-solicitante" className="text-base font-semibold text-slate-900">Dados do solicitante</h3>
              <dl className="grid grid-cols-1 gap-x-6 gap-y-3 sm:grid-cols-2">
                {requesterRows.map(row => (
                  <div key={row.label} className="min-w-0">
                    <dt className="text-xs font-medium text-slate-600">{row.label}</dt>
                    <dd className="truncate text-sm font-medium text-slate-900" title={row.value}>{row.value}</dd>
                  </div>
                ))}
              </dl>
            </section>

            <section aria-labelledby="aprovacao-acesso" className="space-y-3">
              <div className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-200 pb-2">
                <h3 id="aprovacao-acesso" className="text-base font-semibold text-slate-900">
                  Acesso operacional
                  {buConfigs.length > 0 && (
                    <span className="ml-2 text-sm font-medium text-slate-600">
                      ({buConfigs.length} {buConfigs.length > 1 ? 'empresas' : 'empresa'})
                    </span>
                  )}
                </h3>
                {canUpdate && availableBusToAdd.length > 0 && !showAddBu && buConfigs.length > 0 && (
                  <Button variant="ghost" size="sm" leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={() => setShowAddBu(true)}>
                    Adicionar empresa
                  </Button>
                )}
              </div>

              {!canUpdate && (
                <FormAlert tone="info">
                  Você tem apenas permissão de visualização. Não é possível aprovar nem rejeitar.
                </FormAlert>
              )}

              {showAddBu && (
                <AddBuForm
                  businessUnits={availableBusToAdd}
                  roles={accessData?.availableRoles ?? []}
                  onAdd={handleAddBu}
                  onCancel={() => setShowAddBu(false)}
                />
              )}

              {buConfigs.length === 0 && !showAddBu && canUpdate && (
                <div className="rounded-lg border border-dashed border-slate-300 px-4 py-8 text-center">
                  <Building className="mx-auto mb-2 h-8 w-8 text-slate-500" aria-hidden="true" />
                  <p className="text-sm font-semibold text-slate-800">Nenhuma empresa configurada</p>
                  <p className="mt-1 text-xs text-slate-600">Vincule pelo menos uma empresa, com a abrangência de Projetos, para aprovar o acesso.</p>
                  <Button
                    variant="secondary"
                    size="sm"
                    className="mt-3"
                    leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />}
                    onClick={() => setShowAddBu(true)}
                  >
                    Adicionar empresa
                  </Button>
                </div>
              )}

              <div className="space-y-3">
                {buConfigs.map(config => (
                  <BuAccessCard
                    key={config.businessUnitId}
                    config={config}
                    roles={accessData?.availableRoles ?? []}
                    readOnly={!canUpdate}
                    onPatch={patch => patchBu(config.businessUnitId, patch)}
                    onRoleChange={roleId => handleRoleChange(config.businessUnitId, roleId)}
                    onRemove={() => setBuConfigs(prev => prev.filter(c => c.businessUnitId !== config.businessUnitId))}
                    onSearchProjects={() => handleSearchProjects(config.businessUnitId)}
                  />
                ))}
              </div>
            </section>
          </div>
        )}
      </AppDrawer>

      <ConfirmDialog
        open={rejectOpen}
        variant="destructive"
        title="Rejeitar cadastro"
        confirmLabel="Rejeitar cadastro"
        message={`O cadastro de ${userDetail?.name ?? 'este usuário'} será rejeitado e o acesso não será liberado.`}
        consequence="reversible"
        onConfirm={handleReject}
        onCancel={() => setRejectOpen(false)}
      >
        <Field id="rejeicao-motivo" label="Motivo da rejeição" required error={rejectError}>
          <Textarea
            value={rejectReason}
            onChange={e => { setRejectReason(e.target.value); if (rejectError) setRejectError(''); }}
            rows={3}
            placeholder="Explique o motivo para orientar o solicitante"
          />
        </Field>
      </ConfirmDialog>
    </>
  );
};
