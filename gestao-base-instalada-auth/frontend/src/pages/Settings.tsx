import React, { useState, useEffect } from 'react';
import { useParams } from 'react-router-dom';
import api from '../services/api';
import { 
  Building, 
  Search, 
  Plus,
  Edit2,
  AlertTriangle,
  MailCheck,
  Eye,
  X,
  ChevronDown,
  ChevronRight,
  Trash2
} from 'lucide-react';
import { Toast } from '../components/ui/Toast';
import type { ToastType } from '../components/ui/Toast';
import { SearchableSelect } from '../components/SearchableSelect';
import { UserAccessDrawer } from '../components/UserAccessDrawer';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import { sanitizeDisplayData } from '../utils/security';

const DEPARTAMENTOS_LISTA = ['Operações', 'Comercial', 'TI', 'Backoffice', 'Financeiro', 'Compras', 'RH', 'Administração', 'Auditoria', 'Outro'];
const CARGOS_LISTA = ['Estagiário', 'Assistente', 'Analista', 'Especialista', 'Coordenador', 'Supervisor', 'Gestor', 'Gerente', 'Diretor', 'Administrador', 'Outro'];

export const Settings: React.FC = () => {
  const { tab = 'users' } = useParams<{ tab: string }>();

  // Floating notifications
  const [toasts, setToasts] = useState<ToastType[]>([]);
  const showToast = (type: 'success' | 'error' | 'info', message: string) => {
    const id = Date.now().toString();
    setToasts((prev) => [...prev, { id, type, message }]);
  };

  const removeToast = (id: string) => {
    setToasts((prev) => prev.filter(t => t.id !== id));
  };

  // Global loading states for circular spinners with messages
  const [globalLoading, setGlobalLoading] = useState(false);
  const [globalLoadingMessage, setGlobalLoadingMessage] = useState('');

  const triggerGlobalLoading = (msg: string) => {
    setGlobalLoadingMessage(msg);
    setGlobalLoading(true);
  };

  const stopGlobalLoading = () => {
    setGlobalLoading(false);
    setGlobalLoadingMessage('');
  };

  // ==========================================
  // TAB 1: USERS MANAGEMENT STATE & ACTIONS
  // ==========================================
  const [usersList, setUsersList] = useState<any[]>([]);
  const [usersTotal, setUsersTotal] = useState(0);
  const [usersPage, setUsersPage] = useState(1);
  const [userQuery, setUserQuery] = useState('');
  const [userStatusFilter, setUserStatusFilter] = useState('');
  const [usersLoading, setUsersLoading] = useState(false);
  
  // Dialog State: User Editing (drawer)
  const [editingUser, setEditingUser] = useState<any>(null);
  
  // Dialog State: New User Creation
  const [newUserModalOpen, setNewUserModalOpen] = useState(false);
  const [newUserName, setNewUserName] = useState('');
  const [newUserEmail, setNewUserEmail] = useState('');
  const [newUserLogin, setNewUserLogin] = useState('');
  const [newUserAuthType, setNewUserAuthType] = useState<'local' | 'ad'>('local');
  const [newUserPassword, setNewUserPassword] = useState('');
  const [newUserPosition, setNewUserPosition] = useState('');
  const [newUserDepartment, setNewUserDepartment] = useState('');
  const [newUserBUs, setNewUserBUs] = useState<{ business_unit_id: number; role_id: number; business_unit_name: string; role_name: string }[]>([]);
  
  // Selection within New User Dialog
  const [newBuSelected, setNewBuSelected] = useState('');
  const [newRoleSelected, setNewRoleSelected] = useState('');
  const [newUserStep, setNewUserStep] = useState<'check' | 'form'>('check');
  const [newUserExistsInAd, setNewUserExistsInAd] = useState(false);
  const [newUserError, setNewUserError] = useState('');

  const handleOpenNewUserModal = () => {
    setNewUserName('');
    setNewUserEmail('');
    setNewUserLogin('');
    setNewUserAuthType('local');
    setNewUserPassword('');
    setNewUserPosition('');
    setNewUserDepartment('');
    setNewUserBUs([]);
    setNewBuSelected('');
    setNewRoleSelected('');
    setNewUserStep('check');
    setNewUserExistsInAd(false);
    setNewUserError('');
    setNewUserModalOpen(true);
  };

  const handleAddBUToNewUser = () => {
    if (!newBuSelected || !newRoleSelected) {
      showToast('error', 'Selecione uma Business Unit e um Papel para adicionar.');
      return;
    }

    const buId = parseInt(newBuSelected, 10);
    const roleId = parseInt(newRoleSelected, 10);

    // Evitar duplicados no mesmo mapeamento local
    const exists = newUserBUs.some(item => item.business_unit_id === buId);
    if (exists) {
      showToast('error', 'Esta Business Unit já está vinculada.');
      return;
    }

    const buObj = buList.find(b => b.id === buId);
    const roleObj = rolesList.find(r => r.id === roleId);

    if (buObj && roleObj) {
      setNewUserBUs(prev => [...prev, {
        business_unit_id: buId,
        role_id: roleId,
        business_unit_name: buObj.name,
        role_name: roleObj.name
      }]);
      setNewBuSelected('');
      setNewRoleSelected('');
    }
  };

  const handleRemoveBUFromNewUser = (buId: number) => {
    setNewUserBUs(prev => prev.filter(item => item.business_unit_id !== buId));
  };

  const handleConsultADForNewUser = async () => {
    const loginClean = String(newUserLogin).trim();
    if (!loginClean) {
      setNewUserError('Digite o login corporativo para consultar no Active Directory.');
      return;
    }

    setNewUserError('');
    triggerGlobalLoading("Aguarde, buscando dados no AD/LDAP...");
    try {
      const res = await api.post('/auth/check-ad', { login: loginClean });
      if (res.data?.success && res.data.data.existsInAd) {
        const normalized = res.data.data || {};
        setNewUserName(normalized.fullName || normalized.name || '');
        setNewUserEmail(normalized.email || '');
        setNewUserLogin(normalized.username || normalized.login || loginClean);
        setNewUserDepartment(normalized.department || '');
        setNewUserPosition(normalized.position || normalized.title || '');
        setNewUserAuthType('ad');
        setNewUserExistsInAd(true);
        setNewUserStep('form');
        showToast('success', 'Usuário localizado no Active Directory.');
      } else {
        setNewUserError('Usuário não localizado no Active Directory. Verifique o login corporativo.');
      }
    } catch (err: any) {
      const errMsg = err.response?.data?.error || err.response?.data?.message || 'Erro ao consultar login no Active Directory.';
      setNewUserError(errMsg);
    } finally {
      stopGlobalLoading();
    }
  };

  const handleCreateNewUser = async (e: React.FormEvent) => {
    e.preventDefault();

    if (!newUserName || !newUserEmail || !newUserLogin) {
      showToast('error', 'Nome, e-mail e login são obrigatórios.');
      return;
    }

    if (newUserAuthType === 'local') {
      if (!newUserPassword) {
        showToast('error', 'A senha é obrigatória para cadastro manual local.');
        return;
      }
      
      // Validação de senha forte no frontend (mínimo de 8 caracteres, contendo pelo menos uma letra maiúscula, uma minúscula, um número e um caractere especial)
      const regex = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[@$!%*?&#])[A-Za-z\d@$!%*?&#]{8,}$/;
      if (!regex.test(newUserPassword)) {
        showToast('error', 'A senha deve possuir pelo menos 8 caracteres, contendo pelo menos uma letra maiúscula, uma minúscula, um número e um caractere especial.');
        return;
      }
    }

    triggerGlobalLoading("Aguarde, cadastrando novo usuário...");
    try {
      const payload = {
        name: String(newUserName).trim(),
        email: String(newUserEmail).trim(),
        login: String(newUserLogin).trim(),
        auth_type: newUserAuthType,
        password: newUserAuthType === 'local' ? newUserPassword : null,
        position: newUserPosition || null,
        department: newUserDepartment || null,
        businessUnits: newUserBUs.map(bu => ({
          business_unit_id: bu.business_unit_id,
          role_id: bu.role_id
        }))
      };

      await api.post('/users', payload);
      showToast('success', 'Usuário cadastrado com sucesso por administração direta!');
      setNewUserModalOpen(false);
      loadUsers();
    } catch (err: any) {
      showToast('error', err.response?.data?.error || 'Erro ao criar usuário.');
    } finally {
      stopGlobalLoading();
    }
  };
  
  const loadUsers = async () => {
    setUsersLoading(true);
    try {
      const res = await api.get('/users', {
        params: {
          status: userStatusFilter || undefined,
          query: userQuery || undefined,
          page: usersPage,
          limit: 10
        }
      });
      if (res.data?.success) {
        setUsersList(res.data.data.data);
        setUsersTotal(res.data.data.total);
      }
    } catch (err: any) {
      showToast('error', 'Falha ao carregar usuários.');
    } finally {
      setUsersLoading(false);
    }
  };

  const handleUserSearch = (e: React.FormEvent) => {
    e.preventDefault();
    setUsersPage(1);
    loadUsers();
  };


  // ==========================================
  // TAB 2: ROLES & PERMISSIONS CRUD MATRIX
  // ==========================================
  type CrudAction = 'create' | 'read' | 'update' | 'delete';
  type PermissionMatrix = { [key: number]: Record<CrudAction, boolean> };

  const [rolesList, setRolesList] = useState<any[]>([]);
  const [systemPerms, setSystemPerms] = useState<any[]>([]);
  const [activeRole, setActiveRole] = useState<any>(null);
  const [permsMatrix, setPermsMatrix] = useState<PermissionMatrix>({});
  const [expandedPermissionGroups, setExpandedPermissionGroups] = useState<{ [key: string]: boolean }>({});
  
  // States for sub-tabs and users list within selected Role
  const [roleTab, setRoleTab] = useState<'permissions' | 'users'>('permissions');
  const [roleUsers, setRoleUsers] = useState<any[]>([]);
  const [roleUsersLoading, setRoleUsersLoading] = useState(false);

  // Dialog State: New Role creation
  const [newRoleOpen, setNewRoleOpen] = useState(false);
  const [newRoleName, setNewRoleName] = useState('');
  const [newRoleDesc, setNewRoleDesc] = useState('');

  const handleSelectRole = async (role: any) => {
    setActiveRole(role);
    setRoleTab('permissions');
    setRoleUsers([]);
    try {
      // 1. Load permissions matrix
      const pRes = await api.get('/permissions', { params: { role_id: role.id } });
      const permissions = pRes.data.data || [];
      const initial: PermissionMatrix = {};
      const expanded: { [key: string]: boolean } = {};
      for (const p of permissions) {
        initial[p.id] = {
          create: !!p.can_create,
          read: !!p.can_read,
          update: !!p.can_update,
          delete: !!p.can_delete
        };
        expanded[p.parent_key || 'outros'] = false;
      }
      setSystemPerms(permissions);
      setPermsMatrix(initial);
      setExpandedPermissionGroups(expanded);

      // 2. Load users associated with this role
      setRoleUsersLoading(true);
      const uRes = await api.get(`/roles/${role.id}/users`);
      setRoleUsers(uRes.data.data || []);
    } catch (err) {
      showToast('error', 'Erro ao carregar permissões ou usuários do perfil.');
    } finally {
      setRoleUsersLoading(false);
    }
  };

  const handleDeleteRole = async () => {
    if (!activeRole) return;
    const confirmed = window.confirm(`Confirma a exclusão do perfil funcional "${activeRole.name}"?`);
    if (!confirmed) return;

    triggerGlobalLoading("Aguarde, excluindo perfil funcional...");
    try {
      await api.delete(`/roles/${activeRole.id}`);
      showToast('success', 'Perfil funcional excluído com sucesso.');
      setActiveRole(null);
      loadRolesAndPerms();
    } catch (err: any) {
      showToast('error', err.response?.data?.error || 'Erro ao excluir perfil.');
    } finally {
      stopGlobalLoading();
    }
  };

  const loadRolesAndPerms = async () => {
    try {
      const rRes = await api.get('/roles');
      setRolesList(rRes.data.data || []);
      
      if (rRes.data.data?.length > 0 && !activeRole) {
        handleSelectRole(rRes.data.data[0]);
      } else if (activeRole) {
        handleSelectRole(activeRole);
      }
    } catch (err) {
      showToast('error', 'Falha ao carregar perfis e permissões.');
    }
  };

  useEffect(() => {
    if (tab === 'roles') {
      loadRolesAndPerms();
    }
  }, [tab]);

  const handleMatrixChange = (permId: number, action: CrudAction, checked: boolean) => {
    setPermsMatrix(prev => ({
      ...prev,
      [permId]: {
        ...prev[permId],
        [action]: checked
      }
    }));
  };

  const groupedPermissions = systemPerms.reduce((acc: any[], permission) => {
    const key = permission.parent_key || 'outros';
    let group = acc.find((item) => item.key === key);
    if (!group) {
      group = { key, label: permission.parent_label || 'Outros', children: [] };
      acc.push(group);
    }
    group.children.push(permission);
    return acc;
  }, []);

  const getGroupActionState = (children: any[], action: CrudAction): 'all' | 'partial' | 'none' => {
    const checkedCount = children.filter((child) => permsMatrix[child.id]?.[action]).length;
    if (checkedCount === 0) return 'none';
    if (checkedCount === children.length) return 'all';
    return 'partial';
  };

  const togglePermissionGroup = (children: any[], action: CrudAction, checked: boolean) => {
    setPermsMatrix((prev) => {
      const next = { ...prev };
      for (const child of children) {
        next[child.id] = {
          create: next[child.id]?.create || false,
          read: next[child.id]?.read || false,
          update: next[child.id]?.update || false,
          delete: next[child.id]?.delete || false,
          [action]: checked
        };
      }
      return next;
    });
  };

  const saveRolePermissions = async () => {
    if (!activeRole) return;
    triggerGlobalLoading("Aguarde, salvando matriz de permissões...");
    try {
      const payload = Object.keys(permsMatrix).map(pId => ({
        permission_id: parseInt(pId, 10),
        can_create: permsMatrix[parseInt(pId, 10)].create,
        can_read: permsMatrix[parseInt(pId, 10)].read,
        can_update: permsMatrix[parseInt(pId, 10)].update,
        can_delete: permsMatrix[parseInt(pId, 10)].delete
      }));

      await api.put(`/roles/${activeRole.id}/permissions`, payload);
      showToast('success', 'Matriz de permissões salva com sucesso.');
    } catch (err) {
      showToast('error', 'Erro ao salvar permissões.');
    } finally {
      stopGlobalLoading();
    }
  };

  const createNewRole = async () => {
    if (!newRoleName) return;
    triggerGlobalLoading("Aguarde, criando novo perfil funcional...");
    try {
      await api.post('/roles', { name: newRoleName, description: newRoleDesc });
      showToast('success', 'Perfil criado com sucesso.');
      setNewRoleOpen(false);
      setNewRoleName('');
      setNewRoleDesc('');
      loadRolesAndPerms();
    } catch (err: any) {
      showToast('error', err.response?.data?.error || 'Erro ao criar perfil.');
    } finally {
      stopGlobalLoading();
    }
  };

  // ==========================================
  // TAB 3: BUSINESS UNITS
  // ==========================================
  const [buList, setBuList] = useState<any[]>([]);
  const [newBuOpen, setNewBuOpen] = useState(false);
  const [newBuName, setNewBuName] = useState('');
  const [newBuCode, setNewBuCode] = useState('');

  const loadBUs = async () => {
    try {
      const res = await api.get('/business-units');
      setBuList(res.data.data || []);
    } catch (err) {
      showToast('error', 'Erro ao carregar Business Units.');
    }
  };

  useEffect(() => {
    if (tab === 'users') {
      loadUsers();
      loadBUs();
      loadRolesAndPerms();
    }
  }, [tab, usersPage, userStatusFilter]);

  useEffect(() => {
    if (tab === 'bus') {
      loadBUs();
    }
  }, [tab]);

  const createBU = async () => {
    if (!newBuName || !newBuCode) return;
    triggerGlobalLoading("Aguarde, cadastrando nova Business Unit...");
    try {
      await api.post('/business-units', { name: newBuName, code: newBuCode.toUpperCase() });
      showToast('success', 'Business Unit cadastrada com sucesso.');
      setNewBuOpen(false);
      setNewBuName('');
      setNewBuCode('');
      loadBUs();
    } catch (err: any) {
      showToast('error', err.response?.data?.error || 'Erro ao cadastrar BU.');
    } finally {
      stopGlobalLoading();
    }
  };

  // ==========================================
  // TAB 4: SMTP CONFIGURATION & CONNECTION TEST
  // ==========================================
  const [smtpHost, setSmtpHost] = useState('');
  const [smtpPort, setSmtpPort] = useState('');
  const [smtpUser, setSmtpUser] = useState('');
  const [smtpPassword, setSmtpPassword] = useState('');
  const [smtpFromEmail, setSmtpFromEmail] = useState('');
  const [smtpFromName, setSmtpFromName] = useState('');
  const [smtpLoading, setSmtpLoading] = useState(false);
  
  const [testEmailTarget, setTestEmailTarget] = useState('');
  const [testingSmtp, setTestingSmtp] = useState(false);

  const loadSMTP = async () => {
    setSmtpLoading(true);
    try {
      const res = await api.get('/settings/smtp');
      if (res.data?.success) {
        const d = res.data.data;
        setSmtpHost(d.smtp_host || '');
        setSmtpPort(d.smtp_port || '');
        setSmtpUser(d.smtp_user || '');
        setSmtpPassword(d.smtp_password || '');
        setSmtpFromEmail(d.smtp_from_email || '');
        setSmtpFromName(d.smtp_from_name || '');
      }
    } catch (err) {
      showToast('error', 'Falha ao carregar SMTP.');
    } finally {
      setSmtpLoading(false);
    }
  };

  useEffect(() => {
    if (tab === 'smtp') {
      loadSMTP();
    }
  }, [tab]);

  const saveSMTP = async (e: React.FormEvent) => {
    e.preventDefault();
    setSmtpLoading(true);
    triggerGlobalLoading("Aguarde, salvando parametrização SMTP...");
    try {
      await api.put('/settings/smtp', {
        smtp_host: smtpHost,
        smtp_port: parseInt(smtpPort, 10),
        smtp_user: smtpUser,
        smtp_password: smtpPassword,
        smtp_from_email: smtpFromEmail,
        smtp_from_name: smtpFromName
      });
      showToast('success', 'Configurações de SMTP atualizadas com sucesso.');
    } catch (err) {
      showToast('error', 'Erro ao salvar SMTP.');
    } finally {
      setSmtpLoading(false);
      stopGlobalLoading();
    }
  };

  const testSMTP = async () => {
    if (!testEmailTarget) {
      showToast('error', 'Informe o e-mail de destino para o teste.');
      return;
    }
    setTestingSmtp(true);
    triggerGlobalLoading("Aguarde, executando teste de e-mail...");
    try {
      await api.post('/settings/smtp/test', {
        smtp_host: smtpHost,
        smtp_port: parseInt(smtpPort, 10),
        smtp_user: smtpUser,
        smtp_password: smtpPassword,
        smtp_from_email: smtpFromEmail,
        target_email: testEmailTarget
      });
      showToast('success', `E-mail de teste disparado com sucesso para ${testEmailTarget}`);
    } catch (err) {
      showToast('error', 'Erro ao testar envio SMTP.');
    } finally {
      setTestingSmtp(false);
      stopGlobalLoading();
    }
  };

  // ==========================================
  // TAB 5: AUDIT LOGS SEARCH
  // ==========================================
  const [auditList, setAuditList] = useState<any[]>([]);
  const [auditTotal, setAuditTotal] = useState(0);
  const [auditPage, setAuditPage] = useState(1);
  const [auditQuery, setAuditQuery] = useState('');
  const [auditLoading, setAuditLoading] = useState(false);
  const [selectedLog, setSelectedLog] = useState<any | null>(null);

  const formatIp = (ip: string | null | undefined): string => {
    if (!ip) return '127.0.0.1';
    let clean = ip.trim();
    if (clean.startsWith('::ffff:')) {
      clean = clean.substring(7);
    }
    const lower = clean.toLowerCase();
    if (lower === '::1' || lower === '1' || lower === 'localhost' || lower === 'na' || lower === '') {
      return '127.0.0.1';
    }
    return clean;
  };

  const loadAuditLogs = async () => {
    setAuditLoading(true);
    try {
      const res = await api.get('/audit-logs', {
        params: {
          action: auditQuery || undefined,
          page: auditPage,
          limit: 15
        }
      });
      if (res.data?.success) {
        setAuditList(res.data.data.data);
        setAuditTotal(res.data.data.total);
      }
    } catch (err) {
      showToast('error', 'Erro ao carregar auditoria.');
    } finally {
      setAuditLoading(false);
    }
  };

  useEffect(() => {
    if (tab === 'audit') {
      loadAuditLogs();
    }
  }, [tab, auditPage]);

  // ==========================================
  // TAB 6: SECURITY & SESSION CONFIGS
  // ==========================================
  const [jwtExp, setJwtExp] = useState(15);
  const [sessionInactivity, setSessionInactivity] = useState(30);
  const [strongPassword, setStrongPassword] = useState(true);
  const [securityLoading, setSecurityLoading] = useState(false);

  const loadSecurity = async () => {
    setSecurityLoading(true);
    try {
      const res = await api.get('/settings/security');
      if (res.data?.success) {
        setJwtExp(res.data.data.jwt_expiration_minutes);
        setSessionInactivity(res.data.data.session_inactivity_minutes);
        setStrongPassword(res.data.data.enforce_strong_password);
      }
    } catch (err) {
      showToast('error', 'Erro ao carregar segurança.');
    } finally {
      setSecurityLoading(false);
    }
  };

  useEffect(() => {
    if (tab === 'security') {
      loadSecurity();
    }
  }, [tab]);

  const saveSecurity = async (e: React.FormEvent) => {
    e.preventDefault();
    setSecurityLoading(true);
    triggerGlobalLoading("Aguarde, atualizando regras de segurança...");
    try {
      await api.put('/settings/security', {
        jwt_expiration_minutes: jwtExp,
        session_inactivity_minutes: sessionInactivity,
        enforce_strong_password: strongPassword
      });
      showToast('success', 'Configurações de segurança atualizadas com sucesso.');
    } catch (err) {
      showToast('error', 'Erro ao salvar segurança.');
    } finally {
      setSecurityLoading(false);
      stopGlobalLoading();
    }
  };

  // ==========================================
  // TAB: LDAP/AD AUTHENTICATION CONFIG
  // ==========================================
  const [ldapUrl, setLdapUrl] = useState('');
  const [ldapBaseDn, setLdapBaseDn] = useState('');
  const [ldapBindDn, setLdapBindDn] = useState('');
  const [ldapBindPassword, setLdapBindPassword] = useState('');
  const [ldapAuthUsername, setLdapAuthUsername] = useState('');
  const [ldapAuthPassword, setLdapAuthPassword] = useState('');
  const [ldapTimeoutMs, setLdapTimeoutMs] = useState(5000);
  const [ldapTlsRejectUnauthorized, setLdapTlsRejectUnauthorized] = useState(true);
  const [ldapTlsUseSystemCa, setLdapTlsUseSystemCa] = useState(false);
  const [ldapTlsCaPem, setLdapTlsCaPem] = useState('');
  const [ldapTlsServerName, setLdapTlsServerName] = useState('');
  const [ldapTlsSkipHostnameCheck, setLdapTlsSkipHostnameCheck] = useState(false);
  const [ldapEnforcePrecheck, setLdapEnforcePrecheck] = useState(true);
  const [ldapAttrDisplayName, setLdapAttrDisplayName] = useState('displayName');
  const [ldapAttrSamAccountName, setLdapAttrSamAccountName] = useState('sAMAccountName');
  const [ldapAttrMail, setLdapAttrMail] = useState('mail');
  const [ldapAttrEnabled, setLdapAttrEnabled] = useState('userAccountControl');
  const [ldapAttrDepartment, setLdapAttrDepartment] = useState('department');
  const [ldapAttrTitle, setLdapAttrTitle] = useState('title');
  const [ldapAttrManager, setLdapAttrManager] = useState('manager');
  const [ldapAttrLastLogonDate, setLdapAttrLastLogonDate] = useState('lastLogonTimestamp');
  const [ldapLoading, setLdapLoading] = useState(false);
  const [ldapTesting, setLdapTesting] = useState(false);
  const [ldapLastTestSignature, setLdapLastTestSignature] = useState('');
  const [ldapTestFeedback, setLdapTestFeedback] = useState<{ type: 'success' | 'error' | 'info'; message: string } | null>(null);

  const buildLdapTestSignature = () => {
    return JSON.stringify({
      ldapUrl: ldapUrl.trim(),
      ldapAuthUsername: ldapAuthUsername.trim(),
      ldapAuthPassword: ldapAuthPassword,
      ldapTimeoutMs,
      ldapTlsRejectUnauthorized,
      ldapTlsUseSystemCa,
      ldapTlsCaPem: ldapTlsCaPem.trim(),
      ldapTlsServerName: ldapTlsServerName.trim(),
      ldapTlsSkipHostnameCheck
    });
  };

  const loadLDAP = async () => {
    setLdapLoading(true);
    try {
      const res = await api.get('/settings/ldap');
      if (res.data?.success) {
        const d = res.data.data;
        setLdapUrl(d.ldap_url || '');
        setLdapBaseDn(d.ldap_base_dn || '');
        setLdapBindDn(d.ldap_bind_dn || '');
        setLdapBindPassword(d.ldap_bind_password || '');
        setLdapAuthUsername(d.ldap_auth_username || d.ldap_bind_dn || '');
        setLdapAuthPassword(d.ldap_auth_password || '');
        setLdapTimeoutMs(Number(d.ldap_timeout_ms) || 5000);
        setLdapTlsRejectUnauthorized(d.ldap_tls_reject_unauthorized !== false);
        setLdapTlsUseSystemCa(d.ldap_tls_use_system_ca === true);
        setLdapTlsCaPem(d.ldap_tls_ca_pem || '');
        setLdapTlsServerName(d.ldap_tls_server_name || '');
        setLdapTlsSkipHostnameCheck(d.ldap_tls_skip_hostname_check === true);
        setLdapEnforcePrecheck(d.ldap_enforce_precheck !== false);
        setLdapAttrDisplayName(d.ldap_attr_display_name || 'displayName');
        setLdapAttrSamAccountName(d.ldap_attr_sam_account_name || 'sAMAccountName');
        setLdapAttrMail(d.ldap_attr_mail || 'mail');
        setLdapAttrEnabled(d.ldap_attr_enabled || 'userAccountControl');
        setLdapAttrDepartment(d.ldap_attr_department || 'department');
        setLdapAttrTitle(d.ldap_attr_title || 'title');
        setLdapAttrManager(d.ldap_attr_manager || 'manager');
        setLdapAttrLastLogonDate(d.ldap_attr_last_logon_date || 'lastLogonTimestamp');
        setLdapLastTestSignature('');
        setLdapTestFeedback(null);
      }
    } catch (err) {
      showToast('error', 'Falha ao carregar configurações do AD/LDAP.');
    } finally {
      setLdapLoading(false);
    }
  };

  const testLDAPConnection = async () => {
    if (!ldapUrl || !ldapAuthUsername || !ldapAuthPassword || ldapAuthPassword === '********') {
      const msg = 'Informe URL, usuário e senha LDAP válidos para testar a autenticação.';
      setLdapTestFeedback({ type: 'error', message: msg });
      showToast('error', msg);
      return;
    }
    if (!Number.isFinite(ldapTimeoutMs) || ldapTimeoutMs < 1000) {
      const msg = 'Informe timeout LDAP válido (mínimo 1000 ms).';
      setLdapTestFeedback({ type: 'error', message: msg });
      showToast('error', msg);
      return;
    }
    if (ldapTlsCaPem.trim() && !ldapTlsCaPem.includes('BEGIN CERTIFICATE')) {
      const msg = 'O campo CA PEM não parece válido. Cole o certificado no formato PEM (BEGIN CERTIFICATE).';
      setLdapTestFeedback({ type: 'error', message: msg });
      showToast('error', msg);
      return;
    }
    const ldapHost = (() => {
      try {
        return new URL(ldapUrl).hostname;
      } catch {
        return '';
      }
    })();
    const isIpHost = /^(\d{1,3}\.){3}\d{1,3}$/.test(ldapHost) || ldapHost.includes(':');
    if (ldapTlsRejectUnauthorized && !ldapTlsSkipHostnameCheck && isIpHost && !ldapTlsServerName.trim()) {
      const msg = 'A URL LDAP está com IP. Para validar TLS, preencha o campo "Server Name TLS (SNI)" com o nome DNS presente no certificado.';
      setLdapTestFeedback({ type: 'error', message: msg });
      showToast('error', msg);
      return;
    }

    setLdapTesting(true);
    triggerGlobalLoading("Aguarde, testando autenticação/comunicação com o LDAP...");
    try {
      const res = await api.post('/settings/ldap/test', {
        ldap_url: ldapUrl,
        ldap_auth_username: ldapAuthUsername,
        ldap_auth_password: ldapAuthPassword,
        ldap_timeout_ms: ldapTimeoutMs,
        ldap_tls_reject_unauthorized: ldapTlsRejectUnauthorized,
        ldap_tls_use_system_ca: ldapTlsUseSystemCa,
        ldap_tls_ca_pem: ldapTlsCaPem,
        ldap_tls_server_name: ldapTlsServerName,
        ldap_tls_skip_hostname_check: ldapTlsSkipHostnameCheck
      });
      setLdapLastTestSignature(buildLdapTestSignature());
      const msg = res.data?.message || 'Teste LDAP executado com sucesso. Agora você pode salvar a configuração.';
      setLdapTestFeedback({ type: 'success', message: msg });
      showToast('success', msg);
    } catch (err: any) {
      setLdapLastTestSignature('');
      const msg = err.response?.data?.error || 'Falha no teste LDAP.';
      setLdapTestFeedback({ type: 'error', message: msg });
      showToast('error', msg);
    } finally {
      setLdapTesting(false);
      stopGlobalLoading();
    }
  };

  const saveLDAP = async (e: React.FormEvent) => {
    e.preventDefault();
    if (ldapTlsCaPem.trim() && !ldapTlsCaPem.includes('BEGIN CERTIFICATE')) {
      const msg = 'O campo CA PEM não parece válido. Corrija antes de salvar.';
      setLdapTestFeedback({ type: 'error', message: msg });
      showToast('error', msg);
      return;
    }
    if (!Number.isFinite(ldapTimeoutMs) || ldapTimeoutMs < 1000) {
      const msg = 'Informe timeout LDAP válido (mínimo 1000 ms).';
      setLdapTestFeedback({ type: 'error', message: msg });
      showToast('error', msg);
      return;
    }
    const ldapHost = (() => {
      try {
        return new URL(ldapUrl).hostname;
      } catch {
        return '';
      }
    })();
    const isIpHost = /^(\d{1,3}\.){3}\d{1,3}$/.test(ldapHost) || ldapHost.includes(':');
    if (ldapTlsRejectUnauthorized && !ldapTlsSkipHostnameCheck && isIpHost && !ldapTlsServerName.trim()) {
      const msg = 'Com URL LDAP por IP e TLS validado, informe o "Server Name TLS (SNI)" antes de salvar.';
      setLdapTestFeedback({ type: 'error', message: msg });
      showToast('error', msg);
      return;
    }

    const currentSignature = buildLdapTestSignature();
    if (currentSignature !== ldapLastTestSignature) {
      const msg = 'Execute o teste LDAP com sucesso antes de salvar (e repita o teste após qualquer alteração).';
      setLdapTestFeedback({ type: 'error', message: msg });
      showToast('error', msg);
      return;
    }

    setLdapLoading(true);
    triggerGlobalLoading("Aguarde, atualizando configurações de autenticação AD/LDAP...");
    try {
      await api.put('/settings/ldap', {
        ldap_url: ldapUrl,
        ldap_base_dn: ldapBaseDn,
        ldap_bind_dn: ldapBindDn,
        ldap_bind_password: ldapBindPassword,
        ldap_auth_username: ldapAuthUsername,
        ldap_auth_password: ldapAuthPassword,
        ldap_timeout_ms: ldapTimeoutMs,
        ldap_tls_reject_unauthorized: ldapTlsRejectUnauthorized,
        ldap_tls_use_system_ca: ldapTlsUseSystemCa,
        ldap_tls_ca_pem: ldapTlsCaPem,
        ldap_tls_server_name: ldapTlsServerName,
        ldap_tls_skip_hostname_check: ldapTlsSkipHostnameCheck,
        ldap_enforce_precheck: ldapEnforcePrecheck,
        ldap_attr_display_name: ldapAttrDisplayName,
        ldap_attr_sam_account_name: ldapAttrSamAccountName,
        ldap_attr_mail: ldapAttrMail,
        ldap_attr_enabled: ldapAttrEnabled,
        ldap_attr_department: ldapAttrDepartment,
        ldap_attr_title: ldapAttrTitle,
        ldap_attr_manager: ldapAttrManager,
        ldap_attr_last_logon_date: ldapAttrLastLogonDate
      });
      const saveMsg = 'Configurações de AD/LDAP atualizadas com sucesso.';
      showToast('success', saveMsg);
      setLdapLastTestSignature(currentSignature);
      setLdapTestFeedback({ type: 'success', message: saveMsg });
    } catch (err: any) {
      const msg = err.response?.data?.error || 'Erro ao salvar configurações de AD/LDAP.';
      setLdapTestFeedback({ type: 'error', message: msg });
      showToast('error', msg);
    } finally {
      setLdapLoading(false);
      stopGlobalLoading();
    }
  };

  useEffect(() => {
    if (tab === 'auth') {
      loadLDAP();
    }
  }, [tab]);

  return (
    <div className="space-y-6">
      {/* Global Premium Loading Overlay */}
      {globalLoading && (
        <div className="fixed inset-0 bg-white/80 backdrop-blur-sm flex flex-col items-center justify-center z-50 space-y-4" data-testid="global-spinner">
          <div className="w-12 h-12 border-4 border-primary border-t-transparent rounded-full animate-spin"></div>
          <p className="text-xs font-bold text-foreground animate-pulse">{globalLoadingMessage}</p>
        </div>
      )}

      {/* Toast Notification Container */}
      <div className="fixed top-4 right-4 z-50 w-80">
        {toasts.map(toast => (
          <Toast key={toast.id} toast={toast} onClose={removeToast} />
        ))}
      </div>

      <div className="bg-white rounded-lg border border-border shadow-sm overflow-hidden">
        {/* Tab Panel Body */}
        <div className="p-6 bg-white">

          {/* ========================================== */}
          {/* TAB: USERS */}
          {/* ========================================== */}
          {tab === 'users' && (
            <div className="space-y-6">
              {/* Search Bar / Filter Panel */}
              <form onSubmit={handleUserSearch} className="flex flex-col md:flex-row md:items-center justify-between gap-4 border-b border-border pb-4">
                <div className="relative flex-1 max-w-md">
                  <Search className="w-4 h-4 text-muted-foreground absolute left-3 top-1/2 -translate-y-1/2" />
                  <input 
                    type="text"
                    value={userQuery}
                    onChange={(e) => setUserQuery(e.target.value)}
                    placeholder="Buscar usuários por nome, login ou e-mail..."
                    className="w-full text-xs font-medium border border-border rounded-lg pl-9 pr-4 py-2 bg-white text-foreground focus:outline-none focus:ring-1 focus:ring-primary focus:border-primary"
                  />
                </div>
                <div className="flex items-center space-x-3">
                  <select
                    value={userStatusFilter}
                    onChange={(e) => setUserStatusFilter(e.target.value)}
                    className="text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:outline-none focus:ring-1 focus:ring-primary focus:border-primary"
                  >
                    <option value="">Todos os status</option>
                    <option value="PENDENTE">Pendente</option>
                    <option value="ATIVO">Ativo</option>
                    <option value="BLOQUEADO">Bloqueado</option>
                    <option value="INATIVO">Inativo</option>
                  </select>
                  <button type="submit" className="bg-primary hover:bg-primary/95 text-white text-xs font-semibold px-4 py-2 rounded-lg transition-colors">
                    Filtrar
                  </button>
                  <button
                    type="button"
                    onClick={handleOpenNewUserModal}
                    className="bg-green-600 hover:bg-green-700 text-white text-xs font-bold px-4 py-2 rounded-lg transition-colors shadow-sm flex items-center"
                  >
                    <Plus className="w-4 h-4 mr-1.5" /> Novo Usuário
                  </button>
                </div>
              </form>

              {/* Users Table */}
              <div className="overflow-x-auto border border-border rounded-lg">
                <table className="w-full text-left border-collapse">
                  <thead>
                    <tr className="bg-[#f9fafb] border-b border-border">
                      <th className="px-6 py-3 text-[10px] font-bold text-muted-foreground uppercase tracking-wider">Nome / E-mail</th>
                      <th className="px-6 py-3 text-[10px] font-bold text-muted-foreground uppercase tracking-wider">Login / Tipo</th>
                      <th className="px-6 py-3 text-[10px] font-bold text-muted-foreground uppercase tracking-wider">Status</th>
                      <th className="px-6 py-3 text-[10px] font-bold text-muted-foreground uppercase tracking-wider text-right">Ações</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border">
                    {usersLoading ? (
                      <tr>
                        <td colSpan={4} className="p-0">
                          <SkeletonTable rows={4} columns={4} showHeader={false} className="border-0 rounded-none shadow-none" />
                        </td>
                      </tr>
                    ) : usersList.length === 0 ? (
                      <tr>
                        <td colSpan={4} className="text-center py-8 text-xs text-muted-foreground">Nenhum usuário localizado.</td>
                      </tr>
                    ) : (
                      usersList.map(u => (
                        <tr key={u.id} className="hover:bg-[#f9fafb] transition-colors duration-150">
                          <td className="px-6 py-4">
                            <div className="text-xs font-semibold text-foreground">{u.name}</div>
                            <div className="text-[10px] text-muted-foreground mt-0.5">{u.email}</div>
                          </td>
                          <td className="px-6 py-4">
                            <div className="text-xs font-medium text-foreground">{u.login}</div>
                            <div className="text-[10px] text-muted-foreground mt-0.5">{u.auth_type === 'ad' ? 'AD / LDAP' : 'Local'}</div>
                          </td>
                          <td className="px-6 py-4">
                            <span className={`inline-flex items-center px-2 py-0.5 rounded-full text-[10px] font-bold ${
                              u.status === 'ATIVO' ? 'bg-green-50 text-success border border-green-200' :
                              u.status === 'PENDENTE' ? 'bg-yellow-50 text-yellow-600 border border-yellow-200' :
                              'bg-red-50 text-danger border border-red-200'
                            }`}>
                              {u.status}
                            </span>
                          </td>
                          <td className="px-6 py-4 text-right">
                            <button
                              onClick={() => setEditingUser(u)}
                              className="text-primary hover:text-primary/80 inline-flex items-center text-xs font-semibold"
                            >
                              <Edit2 className="w-3.5 h-3.5 mr-1" />
                              Gerenciar
                            </button>
                          </td>
                        </tr>
                      ))
                    )}
                  </tbody>
                </table>
              </div>

              {/* Paginação */}
              {usersTotal > 10 && (
                <div className="flex items-center justify-between border-t border-border pt-4">
                  <span className="text-[10px] font-semibold text-muted-foreground">Total: {usersTotal} registros</span>
                  <div className="flex space-x-2">
                    <button 
                      disabled={usersPage === 1}
                      onClick={() => setUsersPage(usersPage - 1)}
                      className="text-xs font-bold border border-border px-3 py-1.5 rounded bg-white text-foreground hover:bg-[#f9fafb] disabled:opacity-50"
                    >
                      Anterior
                    </button>
                    <button 
                      disabled={usersPage * 10 >= usersTotal}
                      onClick={() => setUsersPage(usersPage + 1)}
                      className="text-xs font-bold border border-border px-3 py-1.5 rounded bg-white text-foreground hover:bg-[#f9fafb] disabled:opacity-50"
                    >
                      Próxima
                    </button>
                  </div>
                </div>
              )}

              {/* User management drawer (portal-based) */}
              <UserAccessDrawer
                userId={editingUser?.id ?? null}
                onClose={() => setEditingUser(null)}
                onSaved={loadUsers}
                showToast={showToast}
              />

              {/* Novo Usuário Modal Dialog */}
              {newUserModalOpen && (
                <div className="fixed inset-0 bg-[#111827]/40 backdrop-blur-sm flex items-center justify-center z-40 p-4">
                  <div className="bg-white rounded-lg border border-border shadow-lg max-w-3xl w-full p-6 space-y-4 animate-fade-in relative max-h-[90vh] overflow-y-auto">
                    <h3 className="text-sm font-bold text-foreground">Cadastrar Novo Usuário (Direto)</h3>
                    <p className="text-[10px] text-muted-foreground">
                      Administração direta: o usuário será criado com status ativo e sem fluxo de aprovação externa.
                    </p>

                    {newUserStep === 'check' ? (
                      <div className="space-y-4">
                        <form onSubmit={(e) => { e.preventDefault(); handleConsultADForNewUser(); }} className="space-y-4">
                          <div className="space-y-1">
                            <label className="text-xs font-bold text-foreground block">Login Corporativo / Rede</label>
                            <input
                              type="text"
                              required
                              value={newUserLogin}
                              onChange={(e) => setNewUserLogin(e.target.value)}
                              placeholder="Ex: felipe.goncalves"
                              className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                            />
                            <p className="text-[10px] text-muted-foreground">A consulta usa a conta de serviço LDAP configurada no sistema.</p>
                          </div>
                          
                          {newUserError && (
                            <div className="p-3 bg-red-50 border border-red-200 rounded-lg text-xs font-medium text-danger flex items-start">
                              <span>{newUserError}</span>
                            </div>
                          )}

                          <div className="flex justify-end space-x-3 border-t border-border pt-3">
                            <button
                              type="button"
                              onClick={() => setNewUserModalOpen(false)}
                              className="bg-white border border-border text-foreground hover:bg-[#f9fafb] px-4 py-2 rounded-lg text-xs font-semibold"
                            >
                              Cancelar
                            </button>
                            <button
                              type="submit"
                              disabled={!newUserLogin}
                              className="bg-primary hover:bg-primary/95 text-white px-4 py-2 rounded-lg text-xs font-bold shadow-sm"
                            >
                              Consultar Dados no AD
                            </button>
                          </div>
                        </form>

                        {newUserError && (
                          <div className="pt-4 border-t border-border mt-2 flex flex-col items-center">
                            <p className="text-[11px] text-muted-foreground mb-2 text-center leading-normal">
                              Não possui conta de rede corporativa (AD) ou deseja cadastrar manualmente?
                            </p>
                            <button
                              type="button"
                              onClick={() => {
                                setNewUserAuthType('local');
                                setNewUserExistsInAd(false);
                                setNewUserStep('form');
                                setNewUserError('');
                                setNewUserName('');
                                setNewUserEmail('');
                                setNewUserDepartment('');
                                setNewUserPosition('');
                                setNewUserPassword('');
                              }}
                              className="w-full bg-white border border-primary text-primary hover:bg-primary/5 py-2 px-4 rounded-lg text-xs font-bold transition-all flex items-center justify-center"
                            >
                              Cadastrar Usuário Manualmente
                            </button>
                          </div>
                        )}
                      </div>
                    ) : (
                      <form onSubmit={handleCreateNewUser} className="space-y-4">
                        {/* Tipo de Autenticação */}
                        <div className="space-y-1">
                          <label className="text-xs font-bold text-foreground block">Tipo de Cadastro / Autenticação</label>
                          <select
                            disabled
                            value={newUserAuthType}
                            className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-[#f9fafb] text-muted-foreground cursor-not-allowed"
                          >
                            <option value="local">Senha Local (Manual)</option>
                            <option value="ad">Conta AD (Corporativo)</option>
                          </select>
                        </div>

                        {/* Campos do Formulário */}
                        <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
                          <div className="space-y-1">
                            <label className="text-[10px] font-bold text-foreground block">Nome Completo</label>
                            <input
                              type="text"
                              required
                              disabled={newUserExistsInAd && !!newUserName}
                              value={newUserName}
                              onChange={(e) => setNewUserName(e.target.value)}
                              placeholder="Ex: Felipe Gonçalves"
                              className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary disabled:bg-[#f9fafb] disabled:text-muted-foreground"
                            />
                          </div>

                          <div className="space-y-1">
                            <label className="text-[10px] font-bold text-foreground block">E-mail Corporativo / Acesso</label>
                            <input
                              type="email"
                              required
                              disabled={newUserExistsInAd && !!newUserEmail}
                              value={newUserEmail}
                              onChange={(e) => setNewUserEmail(e.target.value)}
                              placeholder="Ex: felipe@tecnoset.com.br"
                              className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary disabled:bg-[#f9fafb] disabled:text-muted-foreground"
                            />
                          </div>

                          <div className="space-y-1">
                            <label className="text-[10px] font-bold text-foreground block">Login</label>
                            <input
                              type="text"
                              required
                              disabled={newUserExistsInAd && !!newUserLogin}
                              value={newUserLogin}
                              onChange={(e) => setNewUserLogin(e.target.value)}
                              placeholder="Ex: felipe.goncalves"
                              className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary disabled:bg-[#f9fafb] disabled:text-muted-foreground"
                            />
                          </div>

                          <div className="space-y-1">
                            <label className="text-[10px] font-bold text-foreground block">Departamento / Setor</label>
                            <select
                              value={newUserDepartment}
                              onChange={(e) => setNewUserDepartment(e.target.value)}
                              className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                            >
                              <option value="">Selecione...</option>
                              {DEPARTAMENTOS_LISTA.map(d => <option key={d} value={d}>{d}</option>)}
                            </select>
                          </div>

                          <div className="space-y-1 md:col-span-2">
                            <label className="text-[10px] font-bold text-foreground block">Cargo / Função</label>
                            <select
                              value={newUserPosition}
                              onChange={(e) => setNewUserPosition(e.target.value)}
                              className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                            >
                              <option value="">Selecione...</option>
                              {CARGOS_LISTA.map(c => <option key={c} value={c}>{c}</option>)}
                            </select>
                          </div>
                        </div>

                        {/* Senha (apenas manual) */}
                        {newUserAuthType === 'local' && (
                          <div className="space-y-1 border border-border rounded-lg p-3 bg-[#f9fafb]">
                            <label className="text-xs font-bold text-foreground block">Senha de Acesso</label>
                            <input
                              type="password"
                              required
                              value={newUserPassword}
                              onChange={(e) => setNewUserPassword(e.target.value)}
                              placeholder="Defina uma senha forte"
                              className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                            />

                            {/* Indicadores de requisitos de senha forte */}
                            <div className="mt-2 space-y-1 p-2.5 bg-white border border-border rounded-lg text-[9px] leading-tight">
                              <span className="font-bold text-slate-500 block mb-1">Requisitos da Senha:</span>
                              <div className="grid grid-cols-1 gap-1">
                                <div className={`flex items-center font-semibold transition-colors duration-150 ${newUserPassword.length >= 8 ? 'text-green-600' : 'text-slate-400'}`}>
                                  <span className={`w-1.5 h-1.5 rounded-full mr-1.5 flex-shrink-0 ${newUserPassword.length >= 8 ? 'bg-green-500' : 'bg-slate-300'}`}></span>
                                  <span>Mínimo de 8 caracteres</span>
                                </div>
                                <div className={`flex items-center font-semibold transition-colors duration-150 ${/[A-Z]/.test(newUserPassword) ? 'text-green-600' : 'text-slate-400'}`}>
                                  <span className={`w-1.5 h-1.5 rounded-full mr-1.5 flex-shrink-0 ${/[A-Z]/.test(newUserPassword) ? 'bg-green-500' : 'bg-slate-300'}`}></span>
                                  <span>Pelo menos uma letra maiúscula</span>
                                </div>
                                <div className={`flex items-center font-semibold transition-colors duration-150 ${/[a-z]/.test(newUserPassword) ? 'text-green-600' : 'text-slate-400'}`}>
                                  <span className={`w-1.5 h-1.5 rounded-full mr-1.5 flex-shrink-0 ${/[a-z]/.test(newUserPassword) ? 'bg-green-500' : 'bg-slate-300'}`}></span>
                                  <span>Pelo menos uma letra minúscula</span>
                                </div>
                                <div className={`flex items-center font-semibold transition-colors duration-150 ${/[0-9]/.test(newUserPassword) ? 'text-green-600' : 'text-slate-400'}`}>
                                  <span className={`w-1.5 h-1.5 rounded-full mr-1.5 flex-shrink-0 ${/[0-9]/.test(newUserPassword) ? 'bg-green-500' : 'bg-slate-300'}`}></span>
                                  <span>Pelo menos um número</span>
                                </div>
                                <div className={`flex items-center font-semibold transition-colors duration-150 ${/[@$!%*?&#]/.test(newUserPassword) ? 'text-green-600' : 'text-slate-400'}`}>
                                  <span className={`w-1.5 h-1.5 rounded-full mr-1.5 flex-shrink-0 ${/[@$!%*?&#]/.test(newUserPassword) ? 'bg-green-500' : 'bg-slate-300'}`}></span>
                                  <span>Pelo menos um caractere especial (ex: !, @, #, $, %)</span>
                                </div>
                              </div>
                            </div>
                          </div>
                        )}

                        {/* Mapear Projetos e Clientes (Business Units) */}
                        <div className="space-y-3 border-t border-border pt-3">
                          <h4 className="text-xs font-bold text-foreground">Permitir Projetos e Clientes (Business Units)</h4>
                          
                          <div className="grid grid-cols-1 md:grid-cols-3 gap-3 items-end bg-[#f9fafb] border border-border p-3 rounded-lg">
                            <div className="space-y-1">
                              <label className="text-[10px] font-bold text-foreground block">Business Unit (Projeto/Cliente)</label>
                              <SearchableSelect
                                options={buList.map(b => ({ value: String(b.id), label: b.name }))}
                                value={newBuSelected}
                                onChange={setNewBuSelected}
                                placeholder="Selecione..."
                                emptyLabel="Nenhuma BU encontrada"
                              />
                            </div>

                            <div className="space-y-1">
                              <label className="text-[10px] font-bold text-foreground block">Papel de Acesso</label>
                              <SearchableSelect
                                options={rolesList.map(r => ({ value: String(r.id), label: r.name }))}
                                value={newRoleSelected}
                                onChange={setNewRoleSelected}
                                placeholder="Selecione..."
                                emptyLabel="Nenhum papel encontrado"
                              />
                            </div>

                            <button
                              type="button"
                              onClick={handleAddBUToNewUser}
                              className="bg-primary hover:bg-primary/95 text-white text-xs font-bold px-4 py-2 rounded-lg transition-colors shadow-sm flex items-center justify-center h-9"
                            >
                              <Plus className="w-4 h-4 mr-1.5" /> Adicionar BU
                            </button>
                          </div>

                          {/* Lista de BUs mapeadas */}
                          {newUserBUs.length > 0 ? (
                            <div className="space-y-2 max-h-40 overflow-y-auto">
                              {newUserBUs.map(item => (
                                <div key={item.business_unit_id} className="flex items-center justify-between p-2.5 bg-secondary rounded-lg text-xs font-medium border border-border">
                                  <div className="truncate max-w-[250px]">
                                    <span className="text-foreground font-semibold">{item.business_unit_name}</span>
                                  </div>
                                  <div className="flex items-center space-x-3">
                                    <span className="text-[10px] border border-border px-2 py-0.5 rounded bg-white text-muted-foreground font-semibold uppercase">
                                      {item.role_name}
                                    </span>
                                    <button
                                      type="button"
                                      onClick={() => handleRemoveBUFromNewUser(item.business_unit_id)}
                                      className="text-danger hover:text-danger/80"
                                    >
                                      <X className="w-4 h-4" />
                                    </button>
                                  </div>
                                </div>
                              ))}
                            </div>
                          ) : (
                            <p className="text-xs text-muted-foreground text-center py-4 bg-secondary rounded-lg">Nenhum projeto ou cliente associado ainda.</p>
                          )}
                        </div>

                        {/* Lista de Ações do Modal */}
                        <div className="flex justify-end space-x-3 pt-3 border-t border-border">
                          <button
                            type="button"
                            onClick={() => {
                              setNewUserStep('check');
                              setNewUserError('');
                            }}
                            className="bg-white border border-border text-foreground hover:bg-[#f9fafb] px-4 py-2 rounded-lg text-xs font-semibold"
                          >
                            Voltar
                          </button>
                          <button
                            type="submit"
                            className="bg-green-600 hover:bg-green-700 text-white px-4 py-2 rounded-lg text-xs font-bold shadow-sm"
                          >
                            Confirmar Cadastro
                          </button>
                        </div>
                      </form>
                    )}
                  </div>
                </div>
              )}
            </div>
          )}

          {/* ========================================== */}
          {/* TAB: ROLES */}
          {/* ========================================== */}
          {tab === 'roles' && (
            <div className="space-y-6">
              <div className="flex justify-between items-center border-b border-border pb-4">
                <h3 className="text-sm font-bold text-foreground">Definição de Papéis Funcionais</h3>
                <button 
                  onClick={() => setNewRoleOpen(true)}
                  className="bg-primary hover:bg-primary/95 text-white text-xs font-bold px-4 py-2 rounded-lg shadow-sm flex items-center transition-colors"
                >
                  <Plus className="w-4 h-4 mr-1.5" /> Novo Perfil
                </button>
              </div>

              <div className="grid grid-cols-1 md:grid-cols-4 gap-6">
                {/* Profiles side selector */}
                <div className="md:col-span-1 border border-border rounded-lg p-2.5 space-y-1 bg-[#f9fafb] self-start">
                  {rolesList.map(r => (
                    <button
                      key={r.id}
                      onClick={() => handleSelectRole(r)}
                      className={`w-full text-left px-3.5 py-2.5 rounded-lg text-xs font-bold transition-all duration-150 ${
                        activeRole?.id === r.id 
                          ? 'bg-primary/10 text-primary border border-primary/20' 
                          : 'text-[#374151] hover:bg-[#f3f4f6]'
                      }`}
                    >
                      {r.name}
                    </button>
                  ))}
                </div>

                {/* Matrix CRUD Panel */}
                <div className="md:col-span-3 space-y-4">
                  {activeRole && (
                    <div className="border border-border rounded-lg p-6 space-y-6 bg-white">
                      <div className="flex flex-col sm:flex-row justify-between items-start gap-4">
                        <div>
                          <h4 className="text-sm font-bold text-foreground">{activeRole.name}</h4>
                          <p className="text-xs text-muted-foreground mt-0.5">{activeRole.description || 'Configurações de privilégios CRUD modulares.'}</p>
                        </div>
                        {activeRole.name !== 'Administrador' && activeRole.id !== 1 && (
                          <button
                            type="button"
                            onClick={handleDeleteRole}
                            className="bg-white border border-red-200 text-danger hover:bg-red-50 text-xs font-semibold px-3 py-1.5 rounded-lg flex items-center transition-colors shadow-sm"
                          >
                            <Trash2 className="w-3.5 h-3.5 mr-1.5" />
                            Excluir Perfil
                          </button>
                        )}
                      </div>

                      {/* Abas Internas do Perfil */}
                      <div className="flex border-b border-border">
                        <button
                          type="button"
                          onClick={() => setRoleTab('permissions')}
                          className={`px-4 py-2 text-xs font-bold border-b-2 transition-all duration-150 -mb-px ${
                            roleTab === 'permissions'
                              ? 'border-primary text-primary'
                              : 'border-transparent text-muted-foreground hover:text-foreground'
                          }`}
                        >
                          Matriz de Permissões
                        </button>
                        <button
                          type="button"
                          onClick={() => setRoleTab('users')}
                          className={`px-4 py-2 text-xs font-bold border-b-2 transition-all duration-150 -mb-px ${
                            roleTab === 'users'
                              ? 'border-primary text-primary'
                              : 'border-transparent text-muted-foreground hover:text-foreground'
                          }`}
                        >
                          Usuários Associados ({roleUsers.length})
                        </button>
                      </div>

                      {roleTab === 'permissions' ? (
                        <>
                          <div className="border border-border rounded-lg overflow-hidden text-xs">
                            <div className="grid grid-cols-[minmax(220px,1fr)_repeat(4,84px)] bg-[#f9fafb] border-b border-border min-w-[680px]">
                              <div className="px-4 py-3 text-[10px] font-bold text-muted-foreground uppercase tracking-wider">Modulo / Funcao</div>
                              {(['create', 'read', 'update', 'delete'] as CrudAction[]).map(action => (
                                <div key={action} className="px-2 py-3 text-[10px] font-bold text-muted-foreground uppercase tracking-wider text-center">
                                  {action === 'create' ? 'Criar' : action === 'read' ? 'Ler' : action === 'update' ? 'Editar' : 'Excluir'}
                                </div>
                              ))}
                            </div>

                            <div className="divide-y divide-border overflow-x-auto">
                              {groupedPermissions.map((group) => {
                                const isExpanded = expandedPermissionGroups[group.key] === true;
                                const isCustomized = (['create', 'read', 'update', 'delete'] as CrudAction[])
                                  .some(action => getGroupActionState(group.children, action) === 'partial');

                                return (
                                  <div key={group.key} className="min-w-[680px]">
                                    <div className={`grid grid-cols-[minmax(220px,1fr)_repeat(4,84px)] items-center ${isCustomized ? 'bg-amber-50' : 'bg-white'}`}>
                                      <button
                                        type="button"
                                        onClick={() => setExpandedPermissionGroups(prev => ({ ...prev, [group.key]: !isExpanded }))}
                                        className="px-4 py-3 flex items-center text-left font-bold text-foreground hover:bg-[#f9fafb]"
                                      >
                                        {isExpanded ? <ChevronDown className="w-4 h-4 mr-2" /> : <ChevronRight className="w-4 h-4 mr-2" />}
                                        <span>{group.label}</span>
                                        {isCustomized && (
                                          <span className="ml-2 text-[10px] px-2 py-0.5 rounded-full bg-amber-100 text-amber-700 border border-amber-200">
                                            Personalizado
                                          </span>
                                        )}
                                      </button>

                                      {(['create', 'read', 'update', 'delete'] as CrudAction[]).map(action => {
                                        const state = getGroupActionState(group.children, action);
                                        return (
                                          <div key={action} className="px-2 py-3 text-center">
                                            <input
                                              type="checkbox"
                                              disabled={activeRole.name === 'Administrador'}
                                              checked={state === 'all'}
                                              ref={(input) => { if (input) input.indeterminate = state === 'partial'; }}
                                              onChange={(e) => togglePermissionGroup(group.children, action, e.target.checked)}
                                              className={`w-4 h-4 rounded focus:ring-primary ${state === 'partial' ? 'accent-amber-500' : 'accent-primary'}`}
                                            />
                                          </div>
                                        );
                                      })}
                                    </div>

                                    {isExpanded && group.children.map((p: any) => (
                                      <div key={p.id} className="grid grid-cols-[minmax(220px,1fr)_repeat(4,84px)] items-center bg-white hover:bg-[#f9fafb] border-t border-border/60">
                                        <div className="px-4 py-3 pl-10">
                                          <div className="font-semibold text-foreground">{p.display_name || p.module_name}</div>
                                          <div className="text-[10px] text-muted-foreground mt-0.5">{p.module_name}</div>
                                        </div>
                                        {(['create', 'read', 'update', 'delete'] as CrudAction[]).map(action => (
                                          <div key={action} className="px-2 py-3 text-center">
                                            <input
                                              type="checkbox"
                                              disabled={activeRole.name === 'Administrador'}
                                              checked={permsMatrix[p.id]?.[action] || false}
                                              onChange={(e) => handleMatrixChange(p.id, action, e.target.checked)}
                                              className="accent-primary w-4 h-4 rounded focus:ring-primary"
                                            />
                                          </div>
                                        ))}
                                      </div>
                                    ))}
                                  </div>
                                );
                              })}
                            </div>
                          </div>

                          {activeRole.name !== 'Administrador' ? (
                            <div className="flex justify-end">
                              <button
                                onClick={saveRolePermissions}
                                className="bg-primary hover:bg-primary/95 text-white text-xs font-bold px-6 py-2.5 rounded-lg shadow-sm transition-colors"
                              >
                                Salvar Alterações da Matriz
                              </button>
                            </div>
                          ) : (
                            <div className="p-3.5 bg-yellow-50 border border-yellow-200 rounded-lg text-[10px] text-yellow-700 flex items-start">
                              <AlertTriangle className="w-4 h-4 mr-2 flex-shrink-0" />
                              <span>O perfil padrão <strong>Administrador</strong> possui privilégios totais de leitura/escrita blindados que não podem ser editados.</span>
                            </div>
                          )}
                        </>
                      ) : (
                        <div className="space-y-4">
                          <h5 className="text-xs font-bold text-foreground">
                            Usuários vinculados a este perfil funcional
                          </h5>
                          {roleUsersLoading ? (
                            <SkeletonTable rows={3} columns={3} compact />
                          ) : roleUsers.length === 0 ? (
                            <div className="text-center py-10 text-xs text-muted-foreground border border-dashed border-border rounded-lg bg-[#f9fafb]">
                              Nenhum usuário associado a este perfil funcional nas Business Units.
                            </div>
                          ) : (
                            <div className="overflow-x-auto border border-border rounded-lg">
                              <table className="w-full text-left border-collapse text-xs">
                                <thead>
                                  <tr className="bg-[#f9fafb] border-b border-border">
                                    <th className="px-5 py-3 font-bold text-muted-foreground uppercase tracking-wider">Nome</th>
                                    <th className="px-5 py-3 font-bold text-muted-foreground uppercase tracking-wider">Login / E-mail</th>
                                    <th className="px-5 py-3 font-bold text-muted-foreground uppercase tracking-wider">Business Unit (BU)</th>
                                  </tr>
                                </thead>
                                <tbody className="divide-y divide-border">
                                  {roleUsers.map(ru => (
                                    <tr key={`${ru.user_id}-${ru.bu_id}`} className="hover:bg-[#f9fafb] transition-colors duration-150">
                                      <td className="px-5 py-3.5 font-semibold text-foreground">{ru.user_name}</td>
                                      <td className="px-5 py-3.5">
                                        <div className="text-foreground font-medium">{ru.user_login}</div>
                                        <div className="text-[10px] text-muted-foreground mt-0.5">{ru.user_email}</div>
                                      </td>
                                      <td className="px-5 py-3.5 text-foreground">
                                        <span className="inline-flex items-center px-2 py-0.5 rounded bg-secondary text-[10px] border border-border text-muted-foreground font-semibold uppercase mr-2">
                                          {ru.bu_code}
                                        </span>
                                        <span className="font-medium">{ru.bu_name}</span>
                                      </td>
                                    </tr>
                                  ))}
                                </tbody>
                              </table>
                            </div>
                          )}
                        </div>
                      )}
                    </div>
                  )}
                </div>
              </div>

              {/* Dialog for creating a new role */}
              {newRoleOpen && (
                <div className="fixed inset-0 bg-[#111827]/40 backdrop-blur-sm flex items-center justify-center z-40 p-4">
                  <div className="bg-white rounded-lg border border-border shadow-lg max-w-md w-full p-6 space-y-4 animate-fade-in">
                    <h3 className="text-sm font-bold text-foreground">Cadastrar Novo Perfil Funcional</h3>
                    <div className="space-y-3">
                      <div className="space-y-1">
                        <label className="text-xs font-bold text-foreground block">Nome do Perfil</label>
                        <input 
                          type="text" 
                          value={newRoleName}
                          onChange={(e) => setNewRoleName(e.target.value)}
                          placeholder="Ex: Supervisor Geral"
                          className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                        />
                      </div>
                      <div className="space-y-1">
                        <label className="text-xs font-bold text-foreground block">Descrição</label>
                        <textarea 
                          rows={2}
                          value={newRoleDesc}
                          onChange={(e) => setNewRoleDesc(e.target.value)}
                          placeholder="Breve resumo sobre as atribuições do perfil..."
                          className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                        />
                      </div>
                    </div>
                    <div className="flex justify-end space-x-3 pt-3 border-t border-border">
                      <button 
                        type="button" 
                        onClick={() => setNewRoleOpen(false)}
                        className="bg-white border border-border text-foreground hover:bg-[#f9fafb] px-4 py-2 rounded-lg text-xs font-semibold"
                      >
                        Cancelar
                      </button>
                      <button 
                        type="button"
                        onClick={createNewRole}
                        className="bg-primary hover:bg-primary/95 text-white px-4 py-2 rounded-lg text-xs font-semibold shadow-sm"
                      >
                        Criar Perfil
                      </button>
                    </div>
                  </div>
                </div>
              )}
            </div>
          )}

          {/* ========================================== */}
          {/* TAB: BUSINESS UNITS */}
          {/* ========================================== */}
          {tab === 'bus' && (
            <div className="space-y-6">
              <div className="flex justify-between items-center border-b border-border pb-4">
                <h3 className="text-sm font-bold text-foreground">Gestão de Unidades de Negócio (Business Units)</h3>
                <button 
                  onClick={() => setNewBuOpen(true)}
                  className="bg-primary hover:bg-primary/95 text-white text-xs font-bold px-4 py-2 rounded-lg shadow-sm flex items-center transition-colors"
                >
                  <Plus className="w-4 h-4 mr-1.5" /> Nova Unidade
                </button>
              </div>

              {/* BU List Grid */}
              <div className="grid grid-cols-1 md:grid-cols-3 gap-6">
                {buList.map(bu => (
                  <div key={bu.id} className="bg-white p-5 rounded-lg border border-border shadow-sm flex items-start justify-between">
                    <div>
                      <h4 className="text-xs font-bold text-foreground leading-tight">{bu.name}</h4>
                      <span className="inline-flex items-center px-2 py-0.5 rounded text-[10px] font-bold bg-secondary text-muted-foreground border border-border mt-2">
                        {bu.code}
                      </span>
                    </div>
                    <Building className="w-5 h-5 text-muted-foreground" />
                  </div>
                ))}
              </div>

              {buList.length === 0 && (
                <p className="text-xs text-muted-foreground text-center py-8">Nenhuma Business Unit cadastrada no sistema.</p>
              )}

              {/* Dialog for creating a new BU */}
              {newBuOpen && (
                <div className="fixed inset-0 bg-[#111827]/40 backdrop-blur-sm flex items-center justify-center z-40 p-4">
                  <div className="bg-white rounded-lg border border-border shadow-lg max-w-md w-full p-6 space-y-4 animate-fade-in">
                    <h3 className="text-sm font-bold text-foreground">Adicionar Business Unit</h3>
                    <div className="space-y-3">
                      <div className="space-y-1">
                        <label className="text-xs font-bold text-foreground block">Nome da Unidade</label>
                        <input 
                          type="text" 
                          value={newBuName}
                          onChange={(e) => setNewBuName(e.target.value)}
                          placeholder="Ex: Regional São Paulo"
                          className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                        />
                      </div>
                      <div className="space-y-1">
                        <label className="text-xs font-bold text-foreground block">Código / Sigla</label>
                        <input 
                          type="text" 
                          value={newBuCode}
                          onChange={(e) => setNewBuCode(e.target.value)}
                          placeholder="Ex: REG_SP"
                          className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                        />
                      </div>
                    </div>
                    <div className="flex justify-end space-x-3 pt-3 border-t border-border">
                      <button 
                        type="button" 
                        onClick={() => setNewBuOpen(false)}
                        className="bg-white border border-border text-foreground hover:bg-[#f9fafb] px-4 py-2 rounded-lg text-xs font-semibold"
                      >
                        Cancelar
                      </button>
                      <button 
                        type="button"
                        onClick={createBU}
                        className="bg-primary hover:bg-primary/95 text-white px-4 py-2 rounded-lg text-xs font-semibold shadow-sm"
                      >
                        Cadastrar BU
                      </button>
                    </div>
                  </div>
                </div>
              )}
            </div>
          )}

          {/* ========================================== */}
          {/* TAB: SMTP EMAIL */}
          {/* ========================================== */}
          {tab === 'smtp' && (
            <div className="space-y-6">
              <h3 className="text-sm font-bold text-foreground border-b border-border pb-3">Servidor de E-mail (SMTP)</h3>
              
              <div className="grid grid-cols-1 md:grid-cols-3 gap-8">
                {/* SMTP Form config */}
                <form onSubmit={saveSMTP} className="md:col-span-2 space-y-4">
                  <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                    <div className="space-y-1">
                      <label className="text-xs font-bold text-foreground block">SMTP Host</label>
                      <input 
                        type="text" 
                        required
                        value={smtpHost}
                        onChange={(e) => setSmtpHost(e.target.value)}
                        placeholder="Ex: smtp.mailtrap.io"
                        className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                      />
                    </div>
                    <div className="space-y-1">
                      <label className="text-xs font-bold text-foreground block">Porta</label>
                      <input 
                        type="number" 
                        required
                        value={smtpPort}
                        onChange={(e) => setSmtpPort(e.target.value)}
                        placeholder="Ex: 587 ou 2525"
                        className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                      />
                    </div>
                  </div>

                  <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                    <div className="space-y-1">
                      <label className="text-xs font-bold text-foreground block">Usuário SMTP</label>
                      <input 
                        type="text" 
                        required
                        value={smtpUser}
                        onChange={(e) => setSmtpUser(e.target.value)}
                        placeholder="ex: user_th123"
                        className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                      />
                    </div>
                    <div className="space-y-1">
                      <label className="text-xs font-bold text-foreground block">Senha SMTP</label>
                      <input 
                        type="password" 
                        value={smtpPassword}
                        onChange={(e) => setSmtpPassword(e.target.value)}
                        placeholder="••••••••"
                        className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                      />
                    </div>
                  </div>

                  <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                    <div className="space-y-1">
                      <label className="text-xs font-bold text-foreground block">E-mail Remetente</label>
                      <input 
                        type="email" 
                        required
                        value={smtpFromEmail}
                        onChange={(e) => setSmtpFromEmail(e.target.value)}
                        placeholder="ex: no-reply@tecnoset.com.br"
                        className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                      />
                    </div>
                    <div className="space-y-1">
                      <label className="text-xs font-bold text-foreground block">Nome do Remetente</label>
                      <input 
                        type="text" 
                        value={smtpFromName}
                        onChange={(e) => setSmtpFromName(e.target.value)}
                        placeholder="Ex: Techub Base Instalada"
                        className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                      />
                    </div>
                  </div>

                  <div className="flex justify-end pt-3">
                    <button
                      type="submit"
                      disabled={smtpLoading}
                      className="bg-primary hover:bg-primary/95 text-white text-xs font-bold px-6 py-2.5 rounded-lg shadow-sm flex items-center transition-colors"
                    >
                      {smtpLoading ? 'Salvando...' : 'Salvar Configurações'}
                    </button>
                  </div>
                </form>

                {/* Send Test Email Side Panel */}
                <div className="border border-border rounded-lg p-5 bg-[#f9fafb] self-start space-y-4">
                  <div className="flex items-center">
                    <MailCheck className="w-5 h-5 text-primary mr-2" />
                    <h4 className="text-xs font-bold text-foreground">Enviar E-mail de Teste</h4>
                  </div>
                  <p className="text-[10px] text-muted-foreground leading-normal">
                    Valide a conexão com o servidor de e-mail disparando um e-mail de teste para um destinatário real.
                  </p>

                  <div className="space-y-3">
                    <div className="space-y-1">
                      <label className="text-[10px] font-bold text-foreground block">E-mail de Destino</label>
                      <input 
                        type="email"
                        value={testEmailTarget}
                        onChange={(e) => setTestEmailTarget(e.target.value)}
                        placeholder="Ex: felipe@tecnoset.com.br"
                        className="w-full text-xs border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                      />
                    </div>
                    <button
                      type="button"
                      disabled={testingSmtp}
                      onClick={testSMTP}
                      className="w-full bg-white hover:bg-primary/10 text-primary border border-primary/20 py-2 rounded-lg text-xs font-bold transition-all flex items-center justify-center"
                    >
                      {testingSmtp ? 'Testando conexão...' : 'Disparar E-mail Teste'}
                    </button>
                  </div>
                </div>
              </div>
            </div>
          )}

          {/* ========================================== */}
          {/* TAB: AUDIT LOGS */}
          {/* ========================================== */}
          {tab === 'audit' && (
            <div className="space-y-6">
              <h3 className="text-sm font-bold text-foreground border-b border-border pb-3">Histórico de Auditoria do Sistema</h3>

              {/* Logs Search */}
              <div className="relative max-w-md">
                <Search className="w-4 h-4 text-muted-foreground absolute left-3 top-1/2 -translate-y-1/2" />
                <input 
                  type="text"
                  value={auditQuery}
                  onChange={(e) => {
                    setAuditQuery(e.target.value);
                    setAuditPage(1);
                    loadAuditLogs();
                  }}
                  placeholder="Filtrar logs por ação (ex: login, aprovacao)..."
                  className="w-full text-xs font-medium border border-border rounded-lg pl-9 pr-4 py-2 bg-white text-foreground focus:outline-none focus:ring-1 focus:ring-primary focus:border-primary"
                />
              </div>

              {/* Audit Table */}
              <div className="overflow-x-auto border border-border rounded-lg">
                <table className="w-full text-left border-collapse text-xs font-medium">
                  <thead>
                    <tr className="bg-[#f9fafb] border-b border-border">
                      <th className="px-6 py-3 text-[10px] font-bold text-muted-foreground uppercase tracking-wider">Ação / Entidade</th>
                      <th className="px-6 py-3 text-[10px] font-bold text-muted-foreground uppercase tracking-wider">Executante / IP</th>
                      <th className="px-6 py-3 text-[10px] font-bold text-muted-foreground uppercase tracking-wider">Resultado</th>
                      <th className="px-6 py-3 text-[10px] font-bold text-muted-foreground uppercase tracking-wider">Data / Hora</th>
                      <th className="px-6 py-3 text-[10px] font-bold text-muted-foreground uppercase tracking-wider text-right">Ações</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border">
                    {auditLoading ? (
                      <tr>
                        <td colSpan={5} className="text-center py-8 text-xs text-muted-foreground">Buscando histórico de logs...</td>
                      </tr>
                    ) : auditList.length === 0 ? (
                      <tr>
                        <td colSpan={5} className="text-center py-8 text-xs text-muted-foreground">Nenhum evento registrado.</td>
                      </tr>
                    ) : (
                      auditList.map(a => (
                        <tr key={a.id} className="hover:bg-[#f9fafb]">
                          <td className="px-6 py-4">
                            <div className="text-xs font-bold text-foreground uppercase tracking-wide">{a.action}</div>
                            <div className="text-[10px] text-muted-foreground mt-0.5">Entidade: <span className="font-semibold text-foreground">{a.entity}</span> (ID: {a.record_id || 'N/A'})</div>
                          </td>
                          <td className="px-6 py-4">
                            <div className="text-xs font-medium text-foreground">{a.actor_name}</div>
                            <div className="text-[10px] text-muted-foreground mt-0.5">IP: {formatIp(a.ip_address)}</div>
                          </td>
                          <td className="px-6 py-4">
                            <span className={`inline-flex items-center px-2 py-0.5 rounded-full text-[10px] font-bold ${
                              a.result === 'SUCCESS' ? 'bg-green-50 text-success border border-green-200' : 'bg-red-50 text-danger border border-red-200'
                            }`}>
                              {a.result}
                            </span>
                          </td>
                          <td className="px-6 py-4 text-muted-foreground text-xs font-semibold">
                            {new Date(a.created_at).toLocaleString()}
                          </td>
                          <td className="px-6 py-4 text-right">
                            <button
                              type="button"
                              onClick={() => setSelectedLog(a)}
                              className="p-1.5 hover:bg-primary/10 text-primary rounded-lg transition-colors inline-flex items-center justify-center"
                              title="Visualizar Detalhes"
                            >
                              <Eye className="w-4 h-4" />
                            </button>
                          </td>
                        </tr>
                      ))
                    )}
                  </tbody>
                </table>
              </div>

              {/* Paginação */}
              {auditTotal > 15 && (
                <div className="flex items-center justify-between border-t border-border pt-4">
                  <span className="text-[10px] font-semibold text-muted-foreground">Total: {auditTotal} registros</span>
                  <div className="flex space-x-2">
                    <button 
                      disabled={auditPage === 1}
                      onClick={() => setAuditPage(auditPage - 1)}
                      className="text-xs font-bold border border-border px-3 py-1.5 rounded bg-white text-foreground hover:bg-[#f9fafb] disabled:opacity-50"
                    >
                      Anterior
                    </button>
                    <button 
                      disabled={auditPage * 15 >= auditTotal}
                      onClick={() => setAuditPage(auditPage + 1)}
                      className="text-xs font-bold border border-border px-3 py-1.5 rounded bg-white text-foreground hover:bg-[#f9fafb] disabled:opacity-50"
                    >
                      Próxima
                    </button>
                  </div>
                </div>
              )}

              {/* AUDIT DETAIL MODAL */}
              {selectedLog && (
                <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/40 backdrop-blur-sm">
                  <div 
                    className="bg-white rounded-2xl shadow-xl max-w-2xl w-full border border-border overflow-hidden flex flex-col max-h-[85vh]"
                    onClick={(e) => e.stopPropagation()}
                  >
                    {/* Modal Header */}
                    <div className="px-6 py-4 border-b border-border flex items-center justify-between bg-gray-50/50">
                      <div>
                        <span className="text-[10px] font-bold uppercase tracking-wider text-muted-foreground">Detalhes do Log</span>
                        <h4 className="text-sm font-bold text-foreground mt-0.5 flex items-center gap-2">
                          <span className="uppercase">{selectedLog.action}</span>
                          <span className={`inline-flex items-center px-2 py-0.5 rounded-full text-[9px] font-bold ${
                            selectedLog.result === 'SUCCESS' ? 'bg-green-50 text-success border border-green-200' : 'bg-red-50 text-danger border border-red-200'
                          }`}>
                            {selectedLog.result}
                          </span>
                        </h4>
                      </div>
                      <button 
                        onClick={() => setSelectedLog(null)}
                        className="p-1.5 hover:bg-gray-100 rounded-lg text-muted-foreground hover:text-foreground transition-colors"
                      >
                        <X className="w-4 h-4" />
                      </button>
                    </div>

                    {/* Modal Body */}
                    <div className="p-6 space-y-6 overflow-y-auto">
                      {/* Grid of basic info */}
                      <div className="grid grid-cols-2 gap-4 bg-gray-50/30 p-4 rounded-xl border border-border/50 text-[11px]">
                        <div>
                          <div className="text-muted-foreground font-semibold">Tabela / Entidade</div>
                          <div className="text-foreground font-bold mt-0.5 uppercase">{selectedLog.entity}</div>
                        </div>
                        <div>
                          <div className="text-muted-foreground font-semibold">ID do Registro</div>
                          <div className="text-foreground font-bold mt-0.5">{selectedLog.record_id || 'N/A'}</div>
                        </div>
                        <div>
                          <div className="text-muted-foreground font-semibold">Executante</div>
                          <div className="text-foreground font-bold mt-0.5">{selectedLog.actor_name || 'Sistema'}</div>
                        </div>
                        <div>
                          <div className="text-muted-foreground font-semibold">Endereço IP</div>
                          <div className="text-foreground font-bold mt-0.5">{formatIp(selectedLog.ip_address)}</div>
                        </div>
                        <div className="col-span-2">
                          <div className="text-muted-foreground font-semibold">Data e Hora</div>
                          <div className="text-foreground font-bold mt-0.5">{new Date(selectedLog.created_at).toLocaleString()}</div>
                        </div>
                        <div className="col-span-2">
                          <div className="text-muted-foreground font-semibold">User Agent</div>
                          <div className="text-foreground font-medium mt-0.5 break-all text-[10px] text-muted-foreground">{selectedLog.user_agent || 'N/A'}</div>
                        </div>
                      </div>

                      {/* Error Box if applicable */}
                      {selectedLog.result === 'ERROR' && (
                        <div className="p-4 bg-red-50/50 border border-red-200/60 rounded-xl flex items-start gap-3">
                          <AlertTriangle className="w-5 h-5 text-danger shrink-0 mt-0.5" />
                          <div>
                            <h5 className="text-[11px] font-bold text-danger uppercase tracking-wider">Detalhes do Erro / Falha</h5>
                            <p className="text-xs font-semibold text-danger mt-1">
                              {selectedLog.old_values?.error || 
                               selectedLog.new_values?.error || 
                               selectedLog.old_values?.reason || 
                               selectedLog.new_values?.reason || 
                               "Ação interrompida ou credenciais incorretas."}
                            </p>
                          </div>
                        </div>
                      )}

                      {/* Comparative changes table */}
                      {((selectedLog.old_values && Object.keys(selectedLog.old_values).length > 0) || 
                        (selectedLog.new_values && Object.keys(selectedLog.new_values).length > 0)) && (
                        <div className="space-y-3">
                          <h5 className="text-xs font-bold text-foreground">Comparação de Alterações de Dados</h5>
                          <div className="border border-border rounded-xl overflow-hidden">
                            <table className="w-full text-left border-collapse text-xs">
                              <thead>
                                <tr className="bg-gray-50 border-b border-border text-[10px] font-bold text-muted-foreground uppercase">
                                  <th className="px-4 py-2">Campo</th>
                                  <th className="px-4 py-2">Antes (Valor Antigo)</th>
                                  <th className="px-4 py-2">Depois (Valor Novo)</th>
                                </tr>
                              </thead>
                              <tbody className="divide-y divide-border font-medium text-[11px]">
                                {Array.from(new Set([
                                  ...Object.keys(selectedLog.old_values || {}),
                                  ...Object.keys(selectedLog.new_values || {})
                                ]))
                                .filter(key => key !== 'error' && key !== 'reason') // Skip error fields displayed above
                                .map(key => {
                                  const oldVal = selectedLog.old_values?.[key];
                                  const newVal = selectedLog.new_values?.[key];

                                  // Format display values
                                  const formatVal = (v: any) => {
                                    if (v === null || v === undefined) return <span className="text-muted-foreground/40 italic">nulo</span>;
                                    if (typeof v === 'object') return <pre className="bg-gray-50 p-1 rounded font-mono text-[9px] max-w-[200px] overflow-auto whitespace-pre">{JSON.stringify(sanitizeDisplayData(v), null, 2)}</pre>;
                                    if (v === true) return <span className="text-green-600 font-bold">Verdadeiro</span>;
                                    if (v === false) return <span className="text-red-600 font-bold">Falso</span>;
                                    return String(sanitizeDisplayData(v));
                                  };

                                  const hasChanges = JSON.stringify(oldVal) !== JSON.stringify(newVal);

                                  return (
                                    <tr key={key} className={`hover:bg-gray-50/50 ${hasChanges ? 'bg-amber-50/10' : ''}`}>
                                      <td className="px-4 py-2.5 font-bold text-foreground uppercase tracking-wider text-[9px]">{key.replace(/_/g, ' ')}</td>
                                      <td className="px-4 py-2.5 text-danger line-through bg-red-50/10 max-w-[200px] break-all">{formatVal(oldVal)}</td>
                                      <td className="px-4 py-2.5 text-success bg-green-50/10 max-w-[200px] break-all">{formatVal(newVal)}</td>
                                    </tr>
                                  );
                                })}
                              </tbody>
                            </table>
                          </div>
                        </div>
                      )}

                      {/* Fallback if no changes at all */}
                      {!(selectedLog.old_values && Object.keys(selectedLog.old_values).length > 0) && 
                       !(selectedLog.new_values && Object.keys(selectedLog.new_values).length > 0) && (
                        <div className="text-center py-6 border border-dashed border-border rounded-xl text-muted-foreground text-xs font-medium">
                          Nenhum dado estruturado foi modificado nesta operação.
                        </div>
                      )}
                    </div>

                    {/* Modal Footer */}
                    <div className="px-6 py-4 border-t border-border bg-gray-50/50 flex justify-end">
                      <button 
                        type="button"
                        onClick={() => setSelectedLog(null)}
                        className="px-4 py-2 bg-white hover:bg-gray-100 text-foreground border border-border rounded-xl text-xs font-bold transition-all"
                      >
                        Fechar Detalhes
                      </button>
                    </div>
                  </div>
                </div>
              )}
            </div>
          )}

          {/* ========================================== */}
          {/* TAB: SECURITY / SESSION SETTINGS */}
          {/* ========================================== */}
          {tab === 'security' && (
            <div className="space-y-6">
              <h3 className="text-sm font-bold text-foreground border-b border-border pb-3">Regras de Segurança e Expiração de Sessão</h3>

              <form onSubmit={saveSecurity} className="space-y-4 max-w-xl">
                <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                  <div className="space-y-1">
                    <label className="text-xs font-bold text-foreground block">Tempo de Expiração do Token JWT (Minutos)</label>
                    <input 
                      type="number" 
                      required
                      value={jwtExp}
                      onChange={(e) => setJwtExp(parseInt(e.target.value, 10))}
                      placeholder="Padrão: 15 minutos"
                      className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                    />
                  </div>

                  <div className="space-y-1">
                    <label className="text-xs font-bold text-foreground block">Timeout de Inatividade da Sessão (Minutos)</label>
                    <input 
                      type="number" 
                      required
                      value={sessionInactivity}
                      onChange={(e) => setSessionInactivity(parseInt(e.target.value, 10))}
                      placeholder="Padrão: 30 minutos"
                      className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary"
                    />
                  </div>
                </div>

                {/* Password Strength toggle Switch */}
                <div className="flex items-center justify-between p-4 bg-secondary border border-border rounded-lg">
                  <div className="space-y-0.5 max-w-[80%]">
                    <span className="text-xs font-bold text-foreground block">Forçar Política de Senha Forte</span>
                    <span className="text-[10px] text-muted-foreground leading-normal">
                      Exige que usuários de cadastros locais manuais criem senhas contendo pelo menos 8 caracteres, incluindo letras maiúsculas, minúsculas, números e símbolos especiais.
                    </span>
                  </div>
                  <input 
                    type="checkbox"
                    checked={strongPassword}
                    onChange={(e) => setStrongPassword(e.target.checked)}
                    className="accent-primary w-5 h-5 rounded cursor-pointer"
                  />
                </div>

                <div className="flex justify-end pt-3">
                  <button
                    type="submit"
                    disabled={securityLoading}
                    className="bg-primary hover:bg-primary/95 text-white text-xs font-bold px-6 py-2.5 rounded-lg shadow-sm flex items-center transition-colors"
                  >
                    {securityLoading ? 'Salvando...' : 'Salvar Alterações de Segurança'}
                  </button>
                </div>
              </form>
            </div>
          )}

          {/* ========================================== */}
          {/* TAB: AD / LDAP AUTHENTICATION */}
          {/* ========================================== */}
          {tab === 'auth' && (
            <div className="space-y-6">
              <h3 className="text-sm font-bold text-foreground border-b border-border pb-3">Configuração de Autenticação AD / LDAP</h3>

              <div className="p-3 bg-secondary border border-border rounded-lg text-[10px] text-muted-foreground flex items-start">
                <AlertTriangle className="w-4 h-4 mr-2 text-amber-500 flex-shrink-0" />
                <span>Atenção: as configurações abaixo definem o domínio corporativo utilizado para autenticação Active Directory. Certifique-se de que os dados estejam corretos antes de salvar.</span>
              </div>

              {ldapLoading && !globalLoading ? (
                <div className="flex flex-col items-center justify-center py-16 space-y-3">
                  <div className="w-10 h-10 border-4 border-primary border-t-transparent rounded-full animate-spin"></div>
                  <p className="text-xs font-bold text-muted-foreground animate-pulse">Carregando configurações do AD/LDAP...</p>
                </div>
              ) : (
                <form onSubmit={saveLDAP} className="space-y-4 max-w-4xl">
                  <div className="space-y-1">
                    <label className="text-xs font-bold text-foreground block">URL do Servidor LDAP</label>
                    <input
                      type="text"
                      required
                      value={ldapUrl}
                      onChange={(e) => setLdapUrl(e.target.value)}
                      placeholder="Ex: ldap://ad.tecnoset.com.br:389"
                      className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary focus:border-primary"
                    />
                    <p className="text-[10px] text-muted-foreground mt-0.5">Endereço completo do servidor AD/LDAP incluindo porta. Utilize ldaps:// para conexão segura.</p>
                  </div>

                  <div className="space-y-1">
                    <label className="text-xs font-bold text-foreground block">Timeout LDAP (ms)</label>
                    <input
                      type="number"
                      min={1000}
                      step={500}
                      value={ldapTimeoutMs}
                      onChange={(e) => setLdapTimeoutMs(Number(e.target.value) || 5000)}
                      className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary focus:border-primary"
                    />
                    <p className="text-[10px] text-muted-foreground mt-0.5">Tempo máximo para conexão/bind LDAP em milissegundos.</p>
                  </div>

                  <div className="space-y-1">
                    <label className="text-xs font-bold text-foreground block">Base DN (Distinguished Name)</label>
                    <input
                      type="text"
                      required
                      value={ldapBaseDn}
                      onChange={(e) => setLdapBaseDn(e.target.value)}
                      placeholder="Ex: DC=tecnoset,DC=com,DC=br"
                      className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary focus:border-primary"
                    />
                    <p className="text-[10px] text-muted-foreground mt-0.5">Raiz da árvore de diretórios onde a busca de usuários será realizada.</p>
                  </div>

                  <div className="space-y-1">
                    <label className="text-xs font-bold text-foreground block">Bind DN (Legado / Opcional)</label>
                    <input
                      type="text"
                      value={ldapBindDn}
                      onChange={(e) => setLdapBindDn(e.target.value)}
                      placeholder="Ex: CN=svc_ldap,OU=Service Accounts,DC=tecnoset,DC=com,DC=br"
                      className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary focus:border-primary"
                    />
                    <p className="text-[10px] text-muted-foreground mt-0.5">Campo mantido para compatibilidade. O teste/salvamento agora validam usuário e senha LDAP de autenticação.</p>
                  </div>

                  <div className="space-y-1">
                    <label className="text-xs font-bold text-foreground block">Senha do Bind DN (Legado / Opcional)</label>
                    <input
                      type="password"
                      value={ldapBindPassword}
                      onChange={(e) => setLdapBindPassword(e.target.value)}
                      placeholder="••••••••"
                      className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary focus:border-primary"
                    />
                    <p className="text-[10px] text-muted-foreground mt-0.5">Campo mantido para compatibilidade.</p>
                  </div>

                  <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                    <div className="space-y-1">
                      <label className="text-xs font-bold text-foreground block">Usuário de Autenticação LDAP</label>
                      <input
                        type="text"
                        required
                        value={ldapAuthUsername}
                        onChange={(e) => setLdapAuthUsername(e.target.value)}
                        placeholder="Ex: svc_ldap@techub.local ou CN=svc_ldap,OU=Users,DC=TECHUB,DC=LOCAL"
                        className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary focus:border-primary"
                      />
                    </div>

                    <div className="space-y-1">
                      <label className="text-xs font-bold text-foreground block">Senha de Autenticação LDAP</label>
                      <input
                        type="password"
                        required
                        value={ldapAuthPassword}
                        onChange={(e) => setLdapAuthPassword(e.target.value)}
                        placeholder="••••••••"
                        className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary focus:border-primary"
                      />
                    </div>
                  </div>

                  <div className="flex items-center justify-between p-4 bg-secondary border border-border rounded-lg">
                    <div className="space-y-0.5 max-w-[80%]">
                      <span className="text-xs font-bold text-foreground block">Validar certificado TLS do servidor LDAP</span>
                      <span className="text-[10px] text-muted-foreground leading-normal">
                        Recomendado manter ativo em produção. Se desativado, o sistema aceitará certificado LDAPS não confiável para permitir comunicação.
                      </span>
                    </div>
                    <input
                      type="checkbox"
                      checked={ldapTlsRejectUnauthorized}
                      onChange={(e) => setLdapTlsRejectUnauthorized(e.target.checked)}
                      className="accent-primary w-5 h-5 rounded cursor-pointer"
                    />
                  </div>

                  <div className="flex items-center justify-between p-4 bg-secondary border border-border rounded-lg">
                    <div className="space-y-0.5 max-w-[80%]">
                      <span className="text-xs font-bold text-foreground block">Usar CAs do sistema operacional</span>
                      <span className="text-[10px] text-muted-foreground leading-normal">
                        Quando ativo, o backend tenta usar certificados raiz do sistema para validar o LDAPS.
                      </span>
                    </div>
                    <input
                      type="checkbox"
                      checked={ldapTlsUseSystemCa}
                      onChange={(e) => setLdapTlsUseSystemCa(e.target.checked)}
                      className="accent-primary w-5 h-5 rounded cursor-pointer"
                    />
                  </div>

                  <div className="space-y-1">
                    <label className="text-xs font-bold text-foreground block">CA PEM (opcional)</label>
                    <textarea
                      value={ldapTlsCaPem}
                      onChange={(e) => setLdapTlsCaPem(e.target.value)}
                      placeholder={'Cole aqui o certificado da CA em PEM (-----BEGIN CERTIFICATE----- ...).'}
                      rows={6}
                      className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary focus:border-primary"
                    />
                    <p className="text-[10px] text-muted-foreground mt-0.5">
                      Pode incluir um ou mais certificados PEM da cadeia de confiança do LDAP.
                    </p>
                  </div>

                  <div className="space-y-1">
                    <label className="text-xs font-bold text-foreground block">Server Name TLS (SNI) (opcional)</label>
                    <input
                      type="text"
                      value={ldapTlsServerName}
                      onChange={(e) => setLdapTlsServerName(e.target.value)}
                      placeholder="Ex: ad.techub.local"
                      className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground focus:ring-1 focus:ring-primary focus:border-primary"
                    />
                    <p className="text-[10px] text-muted-foreground mt-0.5">
                      Use quando a URL LDAP está com IP, mas o certificado foi emitido para nome DNS.
                    </p>
                  </div>

                  <div className="flex items-center justify-between p-4 bg-secondary border border-border rounded-lg">
                    <div className="space-y-0.5 max-w-[80%]">
                      <span className="text-xs font-bold text-foreground block">Ignorar validação de nome do host no certificado</span>
                      <span className="text-[10px] text-muted-foreground leading-normal">
                        Mantenha desativado em produção. Ative somente em contingência quando houver mismatch de SAN (hostname/IP).
                      </span>
                    </div>
                    <input
                      type="checkbox"
                      checked={ldapTlsSkipHostnameCheck}
                      onChange={(e) => setLdapTlsSkipHostnameCheck(e.target.checked)}
                      className="accent-primary w-5 h-5 rounded cursor-pointer"
                    />
                  </div>

                  <div className="p-3 border border-border rounded-lg bg-secondary/40 space-y-2">
                    <p className="text-[10px] text-muted-foreground">
                      O salvamento só será permitido após teste LDAP com sucesso usando o usuário e a senha de autenticação.
                    </p>
                    <div className="flex items-center gap-3">
                      <button
                        type="button"
                        onClick={testLDAPConnection}
                        disabled={ldapTesting || ldapLoading}
                        className="bg-white border border-primary/20 text-primary hover:bg-primary/10 text-xs font-bold px-4 py-2 rounded-lg transition-colors disabled:opacity-50"
                      >
                        {ldapTesting ? 'Testando LDAP...' : 'Testar Autenticação/Comunicação LDAP'}
                      </button>
                      <span className={`text-[10px] font-semibold ${buildLdapTestSignature() === ldapLastTestSignature ? 'text-success' : 'text-muted-foreground'}`}>
                        {buildLdapTestSignature() === ldapLastTestSignature ? 'Teste válido para esta configuração.' : 'Necessário testar novamente após alterações.'}
                      </span>
                    </div>
                    {ldapTestFeedback && (
                      <div className={`text-[11px] font-medium rounded-md px-3 py-2 border ${
                        ldapTestFeedback.type === 'success'
                          ? 'bg-green-50 text-success border-green-200'
                          : ldapTestFeedback.type === 'error'
                          ? 'bg-red-50 text-danger border-red-200'
                          : 'bg-blue-50 text-blue-700 border-blue-200'
                      }`}>
                        {ldapTestFeedback.message}
                      </div>
                    )}
                  </div>

                  <div className="flex items-center justify-between p-4 bg-secondary border border-border rounded-lg">
                    <div className="space-y-0.5 max-w-[80%]">
                      <span className="text-xs font-bold text-foreground block">Exigir pré-consulta no AD antes da liberação</span>
                      <span className="text-[10px] text-muted-foreground leading-normal">
                        Quando ativo, o sistema consulta o AD para validar existência do login antes de seguir certos fluxos de entrada.
                        Quando desativado, o fluxo segue sem dependência dessa validação prévia.
                      </span>
                    </div>
                    <input
                      type="checkbox"
                      checked={ldapEnforcePrecheck}
                      onChange={(e) => setLdapEnforcePrecheck(e.target.checked)}
                      className="accent-primary w-5 h-5 rounded cursor-pointer"
                    />
                  </div>

                  <div className="space-y-2 pt-1">
                    <h4 className="text-xs font-bold text-foreground border-b border-border pb-2">Mapeamento de Atributos AD</h4>
                    <p className="text-[10px] text-muted-foreground">
                      Informe o atributo do Active Directory usado para preencher cada campo cadastral do sistema.
                    </p>
                  </div>

                  <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                    <div className="space-y-1">
                      <label className="text-xs font-bold text-foreground block">Nome Completo</label>
                      <p className="text-[10px] text-muted-foreground">Atributo AD esperado: DisplayName</p>
                      <input type="text" value={ldapAttrDisplayName} onChange={(e) => setLdapAttrDisplayName(e.target.value)} placeholder="displayName" className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground placeholder:text-slate-300 focus:ring-1 focus:ring-primary focus:border-primary" />
                    </div>
                    <div className="space-y-1">
                      <label className="text-xs font-bold text-foreground block">Usuário de Rede</label>
                      <p className="text-[10px] text-muted-foreground">Atributo AD esperado: SamAccountName</p>
                      <input type="text" value={ldapAttrSamAccountName} onChange={(e) => setLdapAttrSamAccountName(e.target.value)} placeholder="sAMAccountName" className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground placeholder:text-slate-300 focus:ring-1 focus:ring-primary focus:border-primary" />
                    </div>
                    <div className="space-y-1">
                      <label className="text-xs font-bold text-foreground block">E-mail Corporativo</label>
                      <p className="text-[10px] text-muted-foreground">Atributo AD esperado: Mail</p>
                      <input type="text" value={ldapAttrMail} onChange={(e) => setLdapAttrMail(e.target.value)} placeholder="mail" className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground placeholder:text-slate-300 focus:ring-1 focus:ring-primary focus:border-primary" />
                    </div>
                    <div className="space-y-1">
                      <label className="text-xs font-bold text-foreground block">Status da Conta</label>
                      <p className="text-[10px] text-muted-foreground">Atributo AD esperado: Enabled ou userAccountControl</p>
                      <input type="text" value={ldapAttrEnabled} onChange={(e) => setLdapAttrEnabled(e.target.value)} placeholder="userAccountControl" className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground placeholder:text-slate-300 focus:ring-1 focus:ring-primary focus:border-primary" />
                    </div>
                    <div className="space-y-1">
                      <label className="text-xs font-bold text-foreground block">Departamento / Setor</label>
                      <p className="text-[10px] text-muted-foreground">Atributo AD esperado: Department</p>
                      <input type="text" value={ldapAttrDepartment} onChange={(e) => setLdapAttrDepartment(e.target.value)} placeholder="department" className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground placeholder:text-slate-300 focus:ring-1 focus:ring-primary focus:border-primary" />
                    </div>
                    <div className="space-y-1">
                      <label className="text-xs font-bold text-foreground block">Cargo / Função</label>
                      <p className="text-[10px] text-muted-foreground">Atributo AD esperado: Title</p>
                      <input type="text" value={ldapAttrTitle} onChange={(e) => setLdapAttrTitle(e.target.value)} placeholder="title" className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground placeholder:text-slate-300 focus:ring-1 focus:ring-primary focus:border-primary" />
                    </div>
                    <div className="space-y-1">
                      <label className="text-xs font-bold text-foreground block">Gestor</label>
                      <p className="text-[10px] text-muted-foreground">Atributo AD esperado: Manager</p>
                      <input type="text" value={ldapAttrManager} onChange={(e) => setLdapAttrManager(e.target.value)} placeholder="manager" className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground placeholder:text-slate-300 focus:ring-1 focus:ring-primary focus:border-primary" />
                    </div>
                    <div className="space-y-1">
                      <label className="text-xs font-bold text-foreground block">Último Login</label>
                      <p className="text-[10px] text-muted-foreground">Atributo AD esperado: LastLogonDate ou lastLogonTimestamp</p>
                      <input type="text" value={ldapAttrLastLogonDate} onChange={(e) => setLdapAttrLastLogonDate(e.target.value)} placeholder="lastLogonTimestamp" className="w-full text-xs font-medium border border-border rounded-lg px-3 py-2 bg-white text-foreground placeholder:text-slate-300 focus:ring-1 focus:ring-primary focus:border-primary" />
                    </div>
                  </div>

                  <div className="flex justify-end pt-3">
                    <button
                      type="submit"
                      disabled={ldapLoading}
                      className="bg-primary hover:bg-primary/95 text-white text-xs font-bold px-6 py-2.5 rounded-lg shadow-sm flex items-center transition-colors"
                    >
                      {ldapLoading ? 'Salvando...' : 'Salvar Configurações AD/LDAP'}
                    </button>
                  </div>
                </form>
              )}
            </div>
          )}

        </div>
      </div>
    </div>
  );
};



