import React, { useState, useEffect, useCallback, useId, useMemo } from 'react';
import { AppDrawer } from './AppDrawer';
import { ConfirmDialog } from './ConfirmDialog';
import api from '../services/api';
import { adminGlobalService } from '../services/adminGlobalService';
import { SkeletonUserAccessCard } from './ui/SkeletonForm';
import { SearchableSelect } from './SearchableSelect';
import {
  Badge,
  Button,
  DialogCancelButton,
  ErrorState,
  ErrorSummary,
  Field,
  FormAlert,
  IconButton,
  Input,
  Select,
  notify,
  type ErrorSummaryItem,
} from './ui';
import { authTypeLabel } from '../utils/enumLabels';
import { statusOptions } from '../utils/statusRegistry';
import { Check, ChevronDown, ChevronRight, Globe, Lock, Plus, Search, Trash2, X } from 'lucide-react';
import { ABRANGENCIA_TEXTS, type AccessMode } from './abrangenciaTexts';

// ─── Tipos compartilhados (também usados pelo ApprovalUserDrawer) ────────────

export interface ProjectInfo {
  id: number;
  codigo_projeto: string;
  nome_projeto: string;
}

export interface PermissionSummaryRow {
  module_name: string;
  description: string | null;
  can_create: boolean;
  can_read: boolean;
  can_update: boolean;
  can_delete: boolean;
}

export { ABRANGENCIA_TEXTS, type AccessMode };

/** Vínculo com uma empresa em edição (estado local até salvar). */
export interface BuAccessConfig {
  businessUnitId: number;
  businessUnitName: string;
  roleId: number;
  /** null = vínculo atual sem abrangência (não dá acesso a nenhum Projeto; o administrador precisa escolher). */
  accessMode: AccessMode | null;
  projectIds: number[];
  projects: ProjectInfo[];
  permissionsSummary: PermissionSummaryRow[];
  showCrud: boolean;
  projectSearch: string;
  projectResults: ProjectInfo[];
  loadingProjects: boolean;
  /** Já houve uma busca de projetos com o texto atual. */
  searchedProjects?: boolean;
}

export interface RoleOption { id: number; name: string }
export interface BusinessUnitOption { id: number; name: string; code?: string }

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
    accessMode: AccessMode | null;
    projectIds: number[];
    projects: ProjectInfo[];
    permissionsSummary: PermissionSummaryRow[];
  }>;
  availableRoles: RoleOption[];
  availableBusinessUnits: BusinessUnitOption[];
}

export const MODULE_LABELS: Record<string, string> = {
  dashboard: 'Dashboard', base_instalada: 'Base Instalada', ativos: 'Ativos',
  projetos: 'Projetos', contratos: 'Contratos', clientes: 'Clientes', vinculos_clientes: 'Vínculos de Clientes', ativos_reversao_baixa: 'Reversão da baixa de Ativos', solicitacoes_oe: 'Solicitações do OE',
  fabricantes: 'Fabricantes', tecnologias: 'Tecnologias', tipos_ativo: 'Tipos de Ativo',
  modelos_ativo: 'Modelos de Ativo', usuarios: 'Usuários', papeis_permissoes: 'Perfis e Permissões',
  smtp: 'E-mail/SMTP', auditoria: 'Auditoria',
  seguranca: 'Segurança/Sessão', configuracoes_ldap: 'Autenticação de rede (AD)', aprovacao_usuarios: 'Aprovação de Usuários',
};

export function newBuAccessConfig(partial: Pick<BuAccessConfig, 'businessUnitId' | 'businessUnitName' | 'roleId' | 'accessMode'> & Partial<BuAccessConfig>): BuAccessConfig {
  return {
    projectIds: [],
    projects: [],
    permissionsSummary: [],
    showCrud: false,
    projectSearch: '',
    projectResults: [],
    loadingProjects: false,
    searchedProjects: false,
    ...partial,
  };
}

/** Representação estável dos vínculos (para saber se houve alteração). */
export function serializeBuAccess(configs: BuAccessConfig[]): string {
  return JSON.stringify(
    configs
      .map(c => ({
        bu: c.businessUnitId,
        role: c.roleId,
        mode: c.accessMode,
        projects: [...c.projectIds].sort((a, b) => a - b),
      }))
      .sort((a, b) => a.bu - b.bu),
  );
}

// ─── Resumo de permissões herdadas ───────────────────────────────────────────

const CRUD_COLUMNS = ['Criar', 'Ler', 'Editar', 'Excluir'] as const;

export const CrudSummary: React.FC<{ permissions: PermissionSummaryRow[]; roleName: string }> = ({ permissions, roleName }) => {
  const active = permissions.filter(p => p.can_create || p.can_read || p.can_update || p.can_delete);
  if (active.length === 0) {
    return <p className="text-xs text-slate-600">Nenhuma permissão concedida para este perfil.</p>;
  }
  return (
    <div className="overflow-x-auto rounded-lg border border-slate-200">
      <table className="w-full min-w-[22rem] border-collapse text-xs">
        <caption className="sr-only">Permissões herdadas do perfil {roleName}</caption>
        <thead className="bg-slate-50">
          <tr>
            <th scope="col" className="border-b border-slate-200 px-3 py-2 text-left font-semibold text-slate-700">Módulo</th>
            {CRUD_COLUMNS.map(label => (
              <th key={label} scope="col" className="w-16 border-b border-slate-200 px-2 py-2 text-center font-semibold text-slate-700">{label}</th>
            ))}
          </tr>
        </thead>
        <tbody className="divide-y divide-slate-100">
          {permissions.map(p => {
            const flags = [p.can_create, p.can_read, p.can_update, p.can_delete];
            const label = MODULE_LABELS[p.module_name] || p.module_name;
            return (
              <tr key={p.module_name} className={flags.some(Boolean) ? undefined : 'text-slate-600'}>
                <th scope="row" className="max-w-[12rem] truncate px-3 py-1.5 text-left font-medium text-slate-800" title={label}>
                  {label}
                </th>
                {flags.map((flag, i) => (
                  <td key={CRUD_COLUMNS[i]} className="px-2 py-1.5 text-center">
                    {flag ? (
                      <>
                        <Check className="mx-auto h-3.5 w-3.5 text-slate-800" aria-hidden="true" />
                        <span className="sr-only">Sim</span>
                      </>
                    ) : (
                      <>
                        <span aria-hidden="true" className="text-slate-500">–</span>
                        <span className="sr-only">Não</span>
                      </>
                    )}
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

// ─── Cartão de vínculo com uma empresa ───────────────────────────────────────

export interface BuAccessCardProps {
  config: BuAccessConfig;
  roles: RoleOption[];
  /** Só leitura (ex.: aprovador sem permissão de edição). */
  readOnly?: boolean;
  /** Erro de validação do vínculo (ex.: acesso por projetos sem projeto). */
  error?: string;
  /** Id do campo de busca de projetos (para o resumo de erros focar). */
  searchInputId?: string;
  onPatch: (patch: Partial<BuAccessConfig>) => void;
  onRoleChange: (roleId: number) => void;
  onRemove: () => void;
  onSearchProjects: () => void;
}

export const BuAccessCard: React.FC<BuAccessCardProps> = ({
  config,
  roles,
  readOnly = false,
  error,
  searchInputId,
  onPatch,
  onRoleChange,
  onRemove,
  onSearchProjects,
}) => {
  const uid = useId().replace(/[^a-zA-Z0-9_-]/g, '');
  const roleName = roles.find(r => r.id === config.roleId)?.name || `Perfil ${config.roleId}`;
  const crudId = `bu-${uid}-permissoes`;
  const warningId = `bu-${uid}-aviso`;
  const isRestricted = config.accessMode === 'PROJECT_RESTRICTED';

  return (
    <div className="overflow-hidden rounded-lg border border-slate-200">
      <div className="flex items-center justify-between gap-2 border-b border-slate-200 bg-slate-50 px-4 py-2.5">
        <div className="flex min-w-0 items-center gap-2">
          {isRestricted
            ? <Lock className="h-4 w-4 shrink-0 text-slate-500" aria-hidden="true" />
            : <Globe className="h-4 w-4 shrink-0 text-slate-500" aria-hidden="true" />}
          <span className="truncate text-sm font-semibold text-slate-900" title={config.businessUnitName}>
            {config.businessUnitName}
          </span>
          <Badge tone="neutral">{roleName}</Badge>
        </div>
        {!readOnly && (
          <IconButton
            label={`Remover acesso à empresa ${config.businessUnitName}`}
            icon={<X />}
            size="sm"
            onClick={onRemove}
          />
        )}
      </div>

      <div className="space-y-4 p-4">
        <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
          <Field label="Perfil" disabled={readOnly}>
            <SearchableSelect
              portal
              value={String(config.roleId)}
              onChange={v => { if (v) onRoleChange(parseInt(v, 10)); }}
              options={roles.map(r => ({ value: String(r.id), label: r.name }))}
              clearable={false}
              disabled={readOnly}
            />
          </Field>

          <fieldset className="min-w-0">
            <legend className="text-sm font-medium text-slate-700">{ABRANGENCIA_TEXTS.legenda}</legend>
            <div className="mt-2.5 flex flex-wrap gap-x-5 gap-y-2">
              <label className="inline-flex cursor-pointer items-center gap-2 text-sm text-slate-800">
                <input
                  type="radio"
                  name={`escopo-${uid}`}
                  value="GLOBAL_BU"
                  checked={config.accessMode === 'GLOBAL_BU'}
                  onChange={() => onPatch({ accessMode: 'GLOBAL_BU', projectIds: [], projects: [], projectResults: [], searchedProjects: false })}
                  disabled={readOnly}
                  className="h-4 w-4 accent-primary"
                />
                {ABRANGENCIA_TEXTS.todos}
              </label>
              <label className="inline-flex cursor-pointer items-center gap-2 text-sm text-slate-800">
                <input
                  type="radio"
                  name={`escopo-${uid}`}
                  value="PROJECT_RESTRICTED"
                  checked={isRestricted}
                  onChange={() => onPatch({ accessMode: 'PROJECT_RESTRICTED' })}
                  disabled={readOnly}
                  className="h-4 w-4 accent-primary"
                />
                {ABRANGENCIA_TEXTS.selecionados}
              </label>
            </div>
            {config.accessMode === null && (
              <p className="mt-2 text-xs font-medium text-warning-fg">{ABRANGENCIA_TEXTS.indefinida}</p>
            )}
          </fieldset>
        </div>

        {isRestricted && (
          <div className="space-y-3 rounded-lg border border-slate-200 bg-slate-50 p-3">
            <p className="text-sm font-medium text-slate-800">{ABRANGENCIA_TEXTS.selecionados} — {config.businessUnitName}</p>

            {!readOnly && (
              <div className="flex items-start gap-2">
                <Field
                  id={searchInputId}
                  label={`Buscar projetos da empresa ${config.businessUnitName}`}
                  hideLabel
                  className="flex-1"
                >
                  <div className="relative">
                    <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-500" aria-hidden="true" />
                    <Input
                      type="text"
                      value={config.projectSearch}
                      onChange={e => onPatch({ projectSearch: e.target.value, searchedProjects: false })}
                      onKeyDown={e => {
                        if (e.key === 'Enter') {
                          e.preventDefault();
                          onSearchProjects();
                        }
                      }}
                      placeholder="Buscar projetos..."
                      className="pl-9"
                      aria-describedby={config.projects.length === 0 ? warningId : undefined}
                    />
                  </div>
                </Field>
                <Button
                  variant="secondary"
                  leftIcon={<Search className="h-4 w-4" aria-hidden="true" />}
                  loading={config.loadingProjects}
                  onClick={onSearchProjects}
                >
                  Buscar
                </Button>
              </div>
            )}

            {config.projectResults.length > 0 && (
              <ul
                aria-label="Projetos encontrados"
                className="max-h-36 divide-y divide-slate-100 overflow-y-auto rounded-lg border border-slate-200 bg-white"
              >
                {config.projectResults.map(p => {
                  const alreadyAdded = config.projectIds.includes(p.id);
                  return (
                    <li key={p.id}>
                      <button
                        type="button"
                        disabled={alreadyAdded}
                        onClick={() => {
                          if (alreadyAdded) return;
                          onPatch({
                            projectIds: [...config.projectIds, p.id],
                            projects: [...config.projects, p],
                            projectSearch: '',
                            projectResults: [],
                            searchedProjects: false,
                          });
                        }}
                        className="flex w-full items-center justify-between gap-2 px-3 py-2 text-left text-sm hover:bg-slate-50 disabled:cursor-not-allowed disabled:text-slate-500"
                      >
                        <span className="truncate font-medium">{p.nome_projeto}</span>
                        <span className="shrink-0 text-xs text-slate-600">
                          {p.codigo_projeto}{alreadyAdded ? ' · já adicionado' : ''}
                        </span>
                      </button>
                    </li>
                  );
                })}
              </ul>
            )}

            {config.searchedProjects && config.projectResults.length === 0 && !config.loadingProjects && (
              <p className="text-center text-xs text-slate-600">Nenhum projeto encontrado para esta empresa.</p>
            )}

            {config.projects.length === 0 ? (
              <p className="text-center text-xs text-slate-600">
                Nenhum projeto selecionado. Busque e adicione projetos desta empresa.
              </p>
            ) : (
              <ul aria-label={`Projetos selecionados na empresa ${config.businessUnitName}`} className="max-h-44 space-y-1.5 overflow-y-auto">
                {config.projects.map(p => (
                  <li key={p.id} className="flex items-center justify-between gap-2 rounded-md border border-slate-200 bg-white px-2.5 py-1 text-sm">
                    <span className="flex min-w-0 items-center gap-2">
                      <Check className="h-3.5 w-3.5 shrink-0 text-slate-600" aria-hidden="true" />
                      <span className="truncate font-medium text-slate-800">{p.nome_projeto}</span>
                      <span className="shrink-0 text-xs text-slate-600">{p.codigo_projeto}</span>
                    </span>
                    {!readOnly && (
                      <IconButton
                        label={`Remover projeto ${p.nome_projeto}`}
                        icon={<X />}
                        size="sm"
                        onClick={() => onPatch({
                          projectIds: config.projectIds.filter(id => id !== p.id),
                          projects: config.projects.filter(pr => pr.id !== p.id),
                        })}
                      />
                    )}
                  </li>
                ))}
              </ul>
            )}

            {config.projects.length === 0 && (
              <p
                id={warningId}
                className={error ? 'text-xs font-medium text-danger-fg' : 'text-xs font-medium text-warning-fg'}
              >
                {error ?? 'Pelo menos um projeto deve ser selecionado para salvar.'}
              </p>
            )}
          </div>
        )}

        <div className="border-t border-slate-200 pt-3">
          <button
            type="button"
            aria-expanded={config.showCrud}
            aria-controls={crudId}
            onClick={() => onPatch({ showCrud: !config.showCrud })}
            className="inline-flex items-center gap-1.5 rounded text-sm font-medium text-slate-700 hover:text-slate-900"
          >
            {config.showCrud
              ? <ChevronDown className="h-4 w-4" aria-hidden="true" />
              : <ChevronRight className="h-4 w-4" aria-hidden="true" />}
            <span>Permissões herdadas do perfil ({roleName})</span>
          </button>
          {config.showCrud && (
            <div id={crudId} className="mt-2 space-y-2">
              <p className="text-xs text-slate-600">As permissões são configuradas em Perfis e Permissões, não nesta tela.</p>
              <CrudSummary permissions={config.permissionsSummary} roleName={roleName} />
            </div>
          )}
        </div>
      </div>
    </div>
  );
};

// ─── Formulário de novo vínculo ──────────────────────────────────────────────

export interface AddBuFormProps {
  businessUnits: BusinessUnitOption[];
  roles: RoleOption[];
  onAdd: (businessUnitId: number, roleId: number, mode: AccessMode) => void | Promise<void>;
  onCancel: () => void;
}

export const AddBuForm: React.FC<AddBuFormProps> = ({ businessUnits, roles, onAdd, onCancel }) => {
  const uid = useId().replace(/[^a-zA-Z0-9_-]/g, '');
  const [buId, setBuId] = useState('');
  const [roleId, setRoleId] = useState('');
  // AJ-USR-02: a abrangência é sempre uma escolha explícita — nada vem marcado.
  const [mode, setMode] = useState<AccessMode | null>(null);
  const [errors, setErrors] = useState<{ bu?: string; role?: string; mode?: string }>({});
  const [adding, setAdding] = useState(false);

  const submit = async () => {
    const next = {
      bu: buId ? undefined : 'Selecione a empresa.',
      role: roleId ? undefined : 'Selecione o perfil.',
      mode: mode ? undefined : ABRANGENCIA_TEXTS.obrigatoria,
    };
    setErrors(next);
    if (next.bu || next.role || !mode) return;
    setAdding(true);
    try {
      await onAdd(parseInt(buId, 10), parseInt(roleId, 10), mode);
    } finally {
      setAdding(false);
    }
  };

  return (
    <div className="space-y-3 rounded-lg border border-slate-200 bg-slate-50 p-4">
      <p className="text-sm font-semibold text-slate-800">Vincular nova empresa</p>
      <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
        <Field label="Empresa" required error={errors.bu}>
          <SearchableSelect
            portal
            value={buId}
            onChange={v => { setBuId(v); setErrors(e => ({ ...e, bu: undefined })); }}
            options={businessUnits.map(b => ({ value: String(b.id), label: b.name }))}
            placeholder="Selecione a empresa"
            clearable={false}
            noResultsText="Nenhuma empresa disponível"
          />
        </Field>
        <Field label="Perfil" required error={errors.role}>
          <SearchableSelect
            portal
            value={roleId}
            onChange={v => { setRoleId(v); setErrors(e => ({ ...e, role: undefined })); }}
            options={roles.map(r => ({ value: String(r.id), label: r.name }))}
            placeholder="Selecione o perfil"
            clearable={false}
            noResultsText="Nenhum perfil encontrado"
          />
        </Field>
      </div>
      <fieldset aria-describedby={errors.mode ? `novo-escopo-${uid}-erro` : undefined}>
        <legend className="text-sm font-medium text-slate-700">{ABRANGENCIA_TEXTS.legenda} <span className="text-danger-fg" aria-hidden="true">*</span></legend>
        <div className="mt-2 flex flex-wrap gap-x-5 gap-y-2">
          <label className="inline-flex cursor-pointer items-center gap-2 text-sm text-slate-800">
            <input type="radio" name={`novo-escopo-${uid}`} value="GLOBAL_BU" checked={mode === 'GLOBAL_BU'} onChange={() => { setMode('GLOBAL_BU'); setErrors(e => ({ ...e, mode: undefined })); }} className="h-4 w-4 accent-primary" />
            {ABRANGENCIA_TEXTS.todos}
          </label>
          <label className="inline-flex cursor-pointer items-center gap-2 text-sm text-slate-800">
            <input type="radio" name={`novo-escopo-${uid}`} value="PROJECT_RESTRICTED" checked={mode === 'PROJECT_RESTRICTED'} onChange={() => { setMode('PROJECT_RESTRICTED'); setErrors(e => ({ ...e, mode: undefined })); }} className="h-4 w-4 accent-primary" />
            {ABRANGENCIA_TEXTS.selecionados}
          </label>
        </div>
        {errors.mode && <p id={`novo-escopo-${uid}-erro`} role="alert" className="mt-1 text-xs font-medium text-danger-fg">{errors.mode}</p>}
      </fieldset>
      <div className="flex justify-end gap-2">
        <Button variant="ghost" size="sm" onClick={onCancel}>Cancelar</Button>
        <Button variant="secondary" size="sm" loading={adding} onClick={submit}>Vincular empresa</Button>
      </div>
    </div>
  );
};

// ─── Gerenciar conta ─────────────────────────────────────────────────────────

type SectionKey = 'profile' | 'status' | 'access' | 'globalAdmin';

const SECTION_LABELS: Record<SectionKey, string> = {
  profile: 'Dados do usuário',
  status: 'Status de acesso',
  access: 'Acesso por empresa',
  globalAdmin: 'Administrador global',
};

const SECTION_DEFAULT_ERRORS: Record<SectionKey, string> = {
  profile: 'Erro ao salvar dados.',
  status: 'Erro ao salvar status.',
  access: 'Erro ao salvar acessos.',
  globalAdmin: 'Erro ao alterar o privilégio de administrador global.',
};

interface ProfileValues {
  name: string;
  email: string;
  login: string;
  department: string;
  position: string;
}

type ProfileErrors = Partial<Record<keyof ProfileValues, string>>;

const EMPTY_PROFILE: ProfileValues = { name: '', email: '', login: '', department: '', position: '' };

const FIELD_IDS: Record<keyof ProfileValues, string> = {
  name: 'gerenciar-conta-nome',
  email: 'gerenciar-conta-email',
  login: 'gerenciar-conta-login',
  department: 'gerenciar-conta-departamento',
  position: 'gerenciar-conta-cargo',
};

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

const SELF_ACCOUNT_MESSAGE = 'Você não pode excluir ou bloquear a própria conta.';

const projectSearchId = (businessUnitId: number) => `gerenciar-conta-bu-${businessUnitId}-projetos`;

const sameProfile = (a: ProfileValues, b: ProfileValues) =>
  (Object.keys(a) as (keyof ProfileValues)[]).every(k => a[k] === b[k]);

interface Props {
  userId: number | null;
  /** Id do usuário logado: impede excluir ou bloquear a própria conta (D-12). */
  currentUserId?: number | null;
  /**
   * Quem está editando é administrador global (AJ-USR-01): mostra o campo "Administrador global" (concessão e retirada do privilégio,
   * só por ele).
   */
  canManageGlobalAdmin?: boolean;
  onClose: () => void;
  onSaved: () => void;
}

const UnsavedMarker: React.FC<{ show: boolean }> = ({ show }) =>
  show ? <Badge tone="warning">Alterações não salvas</Badge> : null;

export const UserAccessDrawer: React.FC<Props> = ({ userId, currentUserId = null, canManageGlobalAdmin = false, onClose, onSaved }) => {
  const [loading, setLoading] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [accessData, setAccessData] = useState<AccessPayload | null>(null);

  // Valores editados × valores salvos (para saber o que mudou em cada seção)
  const [profile, setProfile] = useState<ProfileValues>(EMPTY_PROFILE);
  const [baseProfile, setBaseProfile] = useState<ProfileValues>(EMPTY_PROFILE);
  const [status, setStatus] = useState('');
  const [baseStatus, setBaseStatus] = useState('');
  const [buConfigs, setBuConfigs] = useState<BuAccessConfig[]>([]);
  const [baseAccessKey, setBaseAccessKey] = useState('[]');
  const [globalAdmin, setGlobalAdmin] = useState(false);
  const [baseGlobalAdmin, setBaseGlobalAdmin] = useState(false);

  const [profileErrors, setProfileErrors] = useState<ProfileErrors>({});
  const [accessErrors, setAccessErrors] = useState<Record<number, string>>({});
  const [sectionErrors, setSectionErrors] = useState<Partial<Record<SectionKey, string>>>({});

  const [showAddBu, setShowAddBu] = useState(false);
  const [confirmDeleteOpen, setConfirmDeleteOpen] = useState(false);

  // Cache de permissões por perfil: roleId → permissões
  const [rolePermsCache, setRolePermsCache] = useState<Record<number, PermissionSummaryRow[]>>({});

  const loadAccess = useCallback(async (silent = false) => {
    if (!userId) return;
    if (!silent) {
      setLoading(true);
      setAccessData(null);
    }
    setLoadError(null);
    try {
      const res = await api.get(`/v1/admin/users/${userId}/access`);
      const data: AccessPayload = res.data.data;

      // Departamento e cargo vêm do detalhe do usuário
      const detailRes = await api.get(`/users/${userId}`);
      const detail = detailRes.data.data || {};

      const configs = data.businessUnits.map(bu => newBuAccessConfig({
        businessUnitId: bu.businessUnitId,
        businessUnitName: bu.businessUnitName,
        roleId: bu.roleId,
        accessMode: bu.accessMode,
        projectIds: bu.projectIds,
        projects: bu.projects,
        permissionsSummary: bu.permissionsSummary,
      }));
      const nextProfile: ProfileValues = {
        name: data.user.name || '',
        email: data.user.email || '',
        login: data.user.login || '',
        department: detail.department || '',
        position: detail.position || '',
      };

      setAccessData(data);
      setBuConfigs(configs);
      setBaseAccessKey(serializeBuAccess(configs));
      setProfile(nextProfile);
      setBaseProfile(nextProfile);
      setStatus(data.user.status);
      setBaseStatus(data.user.status);
      setGlobalAdmin(!!detail.isGlobalAdmin);
      setBaseGlobalAdmin(!!detail.isGlobalAdmin);
      setProfileErrors({});
      setAccessErrors({});
      setSectionErrors({});
    } catch (err: any) {
      // Atualização silenciosa depois de salvar: mantém o que está na tela
      if (!silent) setLoadError(err.response?.data?.error || 'Erro ao carregar dados do usuário.');
    } finally {
      setLoading(false);
    }
  }, [userId]);

  useEffect(() => {
    setShowAddBu(false);
    setConfirmDeleteOpen(false);
    if (userId) loadAccess();
  }, [userId, loadAccess]);

  // ── Permissões do perfil (carregadas sob demanda) ─────────────────────────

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

  // ── Edição ─────────────────────────────────────────────────────────────────

  const setProfileField = (key: keyof ProfileValues, value: string) => {
    setProfile(prev => ({ ...prev, [key]: value }));
    setProfileErrors(prev => (prev[key] ? { ...prev, [key]: undefined } : prev));
  };

  const patchBu = (businessUnitId: number, patch: Partial<BuAccessConfig>) => {
    setBuConfigs(prev => prev.map(c => (c.businessUnitId === businessUnitId ? { ...c, ...patch } : c)));
    if ('accessMode' in patch || 'projectIds' in patch) {
      setAccessErrors(prev => {
        if (!prev[businessUnitId]) return prev;
        const next = { ...prev };
        delete next[businessUnitId];
        return next;
      });
    }
  };

  const handleRoleChange = async (businessUnitId: number, roleId: number) => {
    patchBu(businessUnitId, { roleId });
    const perms = await fetchRolePermissions(roleId);
    patchBu(businessUnitId, { permissionsSummary: perms });
  };

  const handleSearchProjects = async (businessUnitId: number) => {
    const config = buConfigs.find(c => c.businessUnitId === businessUnitId);
    if (!config) return;
    patchBu(businessUnitId, { loadingProjects: true, projectResults: [] });
    try {
      const res = await api.get(`/v1/admin/projects-by-bu/${businessUnitId}`, {
        params: { search: config.projectSearch || undefined },
      });
      patchBu(businessUnitId, { projectResults: res.data.data || [], loadingProjects: false, searchedProjects: true });
    } catch {
      patchBu(businessUnitId, { loadingProjects: false, projectResults: [] });
      notify.error('Erro ao buscar projetos.');
    }
  };

  const handleRemoveBu = (businessUnitId: number) => {
    setBuConfigs(prev => prev.filter(c => c.businessUnitId !== businessUnitId));
    setAccessErrors(prev => {
      const next = { ...prev };
      delete next[businessUnitId];
      return next;
    });
  };

  const handleAddBu = async (businessUnitId: number, roleId: number, mode: AccessMode) => {
    if (buConfigs.some(c => c.businessUnitId === businessUnitId)) return;
    const bu = accessData?.availableBusinessUnits.find(b => b.id === businessUnitId);
    const perms = await fetchRolePermissions(roleId);
    setBuConfigs(prev => [...prev, newBuAccessConfig({
      businessUnitId,
      businessUnitName: bu?.name || String(businessUnitId),
      roleId,
      accessMode: mode,
      permissionsSummary: perms,
    })]);
    setShowAddBu(false);
  };

  // ── O que mudou ───────────────────────────────────────────────────────────

  const accessKey = useMemo(() => serializeBuAccess(buConfigs), [buConfigs]);
  const dirty: Record<SectionKey, boolean> = {
    profile: !!accessData && !sameProfile(profile, baseProfile),
    status: !!accessData && status !== baseStatus,
    access: !!accessData && accessKey !== baseAccessKey,
    globalAdmin: !!accessData && canManageGlobalAdmin && globalAdmin !== baseGlobalAdmin,
  };
  const isDirty = dirty.profile || dirty.status || dirty.access || dirty.globalAdmin;

  const isAd = accessData?.user.auth_type === 'ad';
  const isSelf = currentUserId !== null && userId !== null && Number(currentUserId) === Number(userId);

  const validationSummary: ErrorSummaryItem[] = [
    ...(Object.keys(FIELD_IDS) as (keyof ProfileValues)[])
      .filter(k => profileErrors[k])
      .map(k => ({ fieldId: FIELD_IDS[k], message: profileErrors[k]! })),
    ...buConfigs
      .filter(c => accessErrors[c.businessUnitId])
      .map(c => ({ fieldId: projectSearchId(c.businessUnitId), message: accessErrors[c.businessUnitId] })),
  ];

  const validate = (sections: SectionKey[]): ErrorSummaryItem[] => {
    const nextProfileErrors: ProfileErrors = {};
    if (sections.includes('profile') && !isAd) {
      if (!profile.name.trim()) nextProfileErrors.name = 'Nome é obrigatório.';
      if (!profile.email.trim()) nextProfileErrors.email = 'E-mail é obrigatório.';
      else if (!EMAIL_PATTERN.test(profile.email.trim())) nextProfileErrors.email = 'Informe um e-mail válido.';
      if (!profile.login.trim()) nextProfileErrors.login = 'Login é obrigatório.';
    }
    const nextAccessErrors: Record<number, string> = {};
    if (sections.includes('access')) {
      for (const c of buConfigs) {
        // AJ-USR-02: a abrangência é obrigatória; em "Projetos selecionados", ao menos um Projeto.
        if (c.accessMode === null) nextAccessErrors[c.businessUnitId] = `${ABRANGENCIA_TEXTS.obrigatoria} (${c.businessUnitName})`;
        else if (c.accessMode === 'PROJECT_RESTRICTED' && c.projectIds.length === 0) {
          nextAccessErrors[c.businessUnitId] = `${ABRANGENCIA_TEXTS.semProjeto} (${c.businessUnitName})`;
        }
      }
    }
    setProfileErrors(nextProfileErrors);
    setAccessErrors(nextAccessErrors);
    return [
      ...(Object.keys(FIELD_IDS) as (keyof ProfileValues)[])
        .filter(k => nextProfileErrors[k])
        .map(k => ({ fieldId: FIELD_IDS[k], message: nextProfileErrors[k]! })),
      ...buConfigs
        .filter(c => nextAccessErrors[c.businessUnitId])
        .map(c => ({ fieldId: projectSearchId(c.businessUnitId), message: nextAccessErrors[c.businessUnitId] })),
    ];
  };

  // ── Salvar alterações (UX-016 / D-11) ─────────────────────────────────────
  // Chama, em sequência, os salvamentos existentes apenas das seções alteradas.

  const handleSaveAll = async () => {
    if (!userId || !accessData || saving) return;
    const sections = (['profile', 'status', 'access', 'globalAdmin'] as SectionKey[]).filter(s => dirty[s]);
    if (sections.length === 0) return;

    const problems = validate(sections);
    if (problems.length > 0) {
      const firstId = problems[0].fieldId;
      setTimeout(() => { if (firstId) document.getElementById(firstId)?.focus(); }, 0);
      return;
    }

    const profileSnapshot = profile;
    const statusSnapshot = status;
    const accessSnapshot = accessKey;
    const globalAdminSnapshot = globalAdmin;
    const failed: Partial<Record<SectionKey, string>> = {};
    const saved: SectionKey[] = [];

    setSaving(true);
    setSectionErrors({});
    for (const section of sections) {
      try {
        if (section === 'profile') {
          // Usuário de rede (AD): só departamento e cargo são editáveis
          const payload = isAd
            ? { department: profile.department || null, position: profile.position || null }
            : {
              name: profile.name.trim(),
              email: profile.email.trim(),
              login: profile.login.trim(),
              department: profile.department || null,
              position: profile.position || null,
            };
          await api.patch(`/users/${userId}`, payload);
        } else if (section === 'status') {
          await api.patch(`/users/${userId}/status`, { status });
        } else if (section === 'globalAdmin') {
          await adminGlobalService.definir(userId, globalAdmin);
        } else {
          await api.put(`/v1/admin/users/${userId}/access`, {
            businessUnits: buConfigs.map(c => ({
              businessUnitId: c.businessUnitId,
              roleId: c.roleId,
              accessMode: c.accessMode,
              projectIds: c.projectIds,
            })),
          });
        }
        saved.push(section);
      } catch (err: any) {
        failed[section] = err.response?.data?.error || SECTION_DEFAULT_ERRORS[section];
      }
    }

    if (saved.includes('profile')) setBaseProfile(profileSnapshot);
    if (saved.includes('status')) setBaseStatus(statusSnapshot);
    if (saved.includes('access')) setBaseAccessKey(accessSnapshot);
    if (saved.includes('globalAdmin')) setBaseGlobalAdmin(globalAdminSnapshot);
    setSectionErrors(failed);
    setSaving(false);

    if (saved.length > 0) onSaved();

    const failedSections = sections.filter(s => failed[s]);
    if (failedSections.length === 0) {
      notify.success('Alterações salvas com sucesso.');
      await loadAccess(true);
    } else {
      const names = failedSections.map(s => `"${SECTION_LABELS[s]}"`).join(', ');
      notify.error(
        failedSections.length === 1 ? `Não foi possível salvar a seção ${names}.` : `Não foi possível salvar as seções ${names}.`,
        { description: saved.length > 0 ? 'As demais alterações foram salvas.' : undefined },
      );
    }
  };

  // ── Excluir usuário ───────────────────────────────────────────────────────

  const handleDelete = async () => {
    if (!userId || !accessData || isSelf) return;
    try {
      await api.delete(`/users/${userId}`);
      notify.success('Usuário excluído com sucesso.');
      setConfirmDeleteOpen(false);
      onSaved();
      onClose();
    } catch (err: any) {
      setConfirmDeleteOpen(false);
      notify.error(err.response?.data?.error || 'Erro ao excluir usuário.');
    }
  };

  // ── Render ────────────────────────────────────────────────────────────────

  const availableBusToAdd = accessData?.availableBusinessUnits.filter(
    b => !buConfigs.some(c => c.businessUnitId === b.id),
  ) || [];

  const isOpen = userId !== null;
  const selfNoteId = 'gerenciar-conta-propria';

  const sectionAlert = (section: SectionKey) => sectionErrors[section] ? (
    <FormAlert>
      Não foi possível salvar "{SECTION_LABELS[section]}": {sectionErrors[section]}
    </FormAlert>
  ) : null;

  const profileField = (key: keyof ProfileValues, label: string, type: 'text' | 'email' = 'text', adLocked = false, className?: string) => {
    const locked = adLocked && isAd;
    return (
      <Field
        id={FIELD_IDS[key]}
        label={label}
        required={adLocked && !isAd}
        error={profileErrors[key]}
        description={locked ? 'Gerenciado pelo Active Directory.' : undefined}
        className={className}
      >
        <Input
          type={type}
          value={profile[key]}
          disabled={locked}
          onChange={e => { if (!locked) setProfileField(key, e.target.value); }}
        />
      </Field>
    );
  };

  return (
    <>
      <AppDrawer
        open={isOpen}
        onClose={onClose}
        isDirty={isDirty}
        title={accessData ? `Gerenciar conta: ${accessData.user.name}` : 'Gerenciar conta'}
        description={accessData ? `${authTypeLabel(accessData.user.auth_type)} · ${accessData.user.login}` : undefined}
        size="xl"
        footer={
          <div className="flex w-full flex-wrap items-center justify-between gap-2">
            <Button
              variant="secondary"
              leftIcon={<Trash2 className="h-4 w-4" aria-hidden="true" />}
              onClick={() => setConfirmDeleteOpen(true)}
              disabled={saving || !accessData || isSelf}
              aria-describedby={isSelf ? selfNoteId : undefined}
            >
              Excluir usuário
            </Button>
            <div className="flex flex-wrap items-center gap-2">
              <DialogCancelButton disabled={saving}>Fechar</DialogCancelButton>
              <Button
                onClick={handleSaveAll}
                disabled={!isDirty || loading || !accessData}
                loading={saving}
                loadingText="Salvando..."
              >
                Salvar alterações
              </Button>
            </div>
          </div>
        }
      >
        {loading ? (
          <SkeletonUserAccessCard />
        ) : loadError ? (
          <ErrorState
            title="Não foi possível carregar os dados do usuário."
            description={loadError}
            onRetry={() => loadAccess()}
          />
        ) : !accessData ? null : (
          <div className="space-y-5">
            <ErrorSummary errors={validationSummary} />

            {isSelf && (
              <FormAlert tone="info">
                <span id={selfNoteId}>Esta é a sua conta. {SELF_ACCOUNT_MESSAGE}</span>
              </FormAlert>
            )}

            {isAd && (
              <FormAlert tone="info">
                Usuário de rede (AD). Nome, e-mail e login são gerenciados pelo Active Directory e não podem ser alterados aqui.
                Departamento e cargo podem ser editados normalmente.
              </FormAlert>
            )}

            {/* ── Dados do usuário ── */}
            <section aria-labelledby="gerenciar-conta-dados" className="space-y-4 rounded-lg border border-slate-200 p-4">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <h3 id="gerenciar-conta-dados" className="text-base font-semibold text-slate-900">Dados do usuário</h3>
                <UnsavedMarker show={dirty.profile} />
              </div>
              {sectionAlert('profile')}
              <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
                {profileField('name', 'Nome', 'text', true)}
                {profileField('email', 'E-mail', 'email', true)}
                {profileField('login', 'Login', 'text', true)}
                {profileField('department', 'Departamento')}
                {profileField('position', 'Cargo / Função', 'text', false, 'md:col-span-2')}
              </div>
            </section>

            {/* ── Status de acesso ── */}
            <section aria-labelledby="gerenciar-conta-status" className="space-y-3 rounded-lg border border-slate-200 p-4">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <h3 id="gerenciar-conta-status" className="text-base font-semibold text-slate-900">Status de acesso</h3>
                <UnsavedMarker show={dirty.status} />
              </div>
              {sectionAlert('status')}
              <Field
                label="Status da conta"
                hideLabel
                description={isSelf ? SELF_ACCOUNT_MESSAGE : undefined}
              >
                <Select
                  value={status}
                  onChange={e => setStatus(e.target.value)}
                  disabled={isSelf}
                  options={statusOptions('usuario', ['ATIVO', 'BLOQUEADO', 'INATIVO', 'PENDENTE'])}
                />
              </Field>
            </section>

            {/* ── Administrador global (AJ-USR-01): só quem é administrador global vê e altera ── */}
            {canManageGlobalAdmin && (
              <section aria-labelledby="gerenciar-conta-admin-global" className="space-y-3 rounded-lg border border-slate-200 p-4">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <h3 id="gerenciar-conta-admin-global" className="text-base font-semibold text-slate-900">Privilégio de administrador global</h3>
                  <UnsavedMarker show={dirty.globalAdmin} />
                </div>
                {sectionAlert('globalAdmin')}
                <div className="flex items-start gap-3 rounded-lg border border-slate-200 bg-slate-50 p-4">
                  <input
                    id="gerenciar-conta-admin-global-campo"
                    type="checkbox"
                    checked={globalAdmin}
                    onChange={e => setGlobalAdmin(e.target.checked)}
                    aria-describedby="gerenciar-conta-admin-global-ajuda"
                    className="mt-0.5 h-5 w-5 shrink-0 cursor-pointer accent-primary"
                  />
                  <div className="min-w-0">
                    <label htmlFor="gerenciar-conta-admin-global-campo" className="cursor-pointer text-sm font-medium text-slate-800">
                      Administrador global
                    </label>
                    <p id="gerenciar-conta-admin-global-ajuda" className="mt-0.5 text-xs text-slate-600">
                      Todas as permissões de todos os módulos, em qualquer empresa, sem vínculo, e a manutenção das empresas. Não dispensa as
                      regras de negócio nem a escolha da empresa. O último administrador global ativo não pode perder o privilégio.
                    </p>
                  </div>
                </div>
              </section>
            )}

            {/* ── Acesso por empresa ── */}
            <section aria-labelledby="gerenciar-conta-acessos" className="space-y-3">
              <div className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-200 pb-2">
                <div className="flex flex-wrap items-center gap-2">
                  <h3 id="gerenciar-conta-acessos" className="text-base font-semibold text-slate-900">Acesso por empresa</h3>
                  <UnsavedMarker show={dirty.access} />
                </div>
                {availableBusToAdd.length > 0 && !showAddBu && (
                  <Button
                    variant="ghost"
                    size="sm"
                    leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />}
                    onClick={() => setShowAddBu(true)}
                  >
                    Adicionar empresa
                  </Button>
                )}
              </div>
              {sectionAlert('access')}

              {showAddBu && (
                <AddBuForm
                  businessUnits={availableBusToAdd}
                  roles={accessData.availableRoles}
                  onAdd={handleAddBu}
                  onCancel={() => setShowAddBu(false)}
                />
              )}

              {buConfigs.length === 0 ? (
                <div className="rounded-lg border border-dashed border-slate-300 py-8 text-center">
                  <p className="text-sm text-slate-700">O usuário não tem nenhuma empresa vinculada.</p>
                  <p className="mt-1 text-xs text-slate-600">Use "Adicionar empresa" para vincular.</p>
                </div>
              ) : (
                <div className="space-y-3">
                  {buConfigs.map(config => (
                    <BuAccessCard
                      key={config.businessUnitId}
                      config={config}
                      roles={accessData.availableRoles}
                      error={accessErrors[config.businessUnitId]}
                      searchInputId={projectSearchId(config.businessUnitId)}
                      onPatch={patch => patchBu(config.businessUnitId, patch)}
                      onRoleChange={roleId => handleRoleChange(config.businessUnitId, roleId)}
                      onRemove={() => handleRemoveBu(config.businessUnitId)}
                      onSearchProjects={() => handleSearchProjects(config.businessUnitId)}
                    />
                  ))}
                </div>
              )}
            </section>

            <p className="rounded-lg border border-slate-200 bg-slate-50 px-3 py-2 text-xs text-slate-600">
              As alterações de acesso passam a valer no próximo login do usuário (ou quando a sessão dele for atualizada).
            </p>
          </div>
        )}
      </AppDrawer>

      <ConfirmDialog
        open={confirmDeleteOpen}
        variant="destructive"
        title="Excluir usuário"
        confirmLabel="Excluir usuário"
        message={`A conta de ${accessData?.user.name ?? 'este usuário'} será excluída.`}
        consequence="supportOnly"
        onConfirm={handleDelete}
        onCancel={() => setConfirmDeleteOpen(false)}
      />
    </>
  );
};
