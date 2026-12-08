import type { LucideIcon } from 'lucide-react';
import {
  Activity,
  AlertTriangle,
  Box,
  Building,
  Building2,
  Cpu,
  Globe,
  Database,
  FileSearch,
  FileText,
  FolderKanban,
  HardDrive,
  Link2,
  Workflow,
  Home,
  Inbox,
  Key,
  Layers,
  LayoutDashboard,
  Mail,
  MapPin,
  Package,
  Plug,
  RefreshCw,
  Server,
  Settings,
  ShieldAlert,
  UserCheck,
  Users,
  Webhook,
} from 'lucide-react';

// ─── Mapa de navegação (UX-003, UX-004, D-17) ────────────────────────────────
// Fonte única para: menu lateral, menu móvel, paleta de comando, trilha do
// cabeçalho, título padrão da aba e largura do conteúdo por rota.
// Cada item continua visível sob a MESMA permissão de leitura de antes.

export type ContentWidth = 'fluid' | 'narrow';

/** Fontes dos contadores do menu (cada uma vem de um hook em AuthenticatedLayout). */
export type NavBadge = 'approvals' | 'solicitacoes_oe' | 'pendencias_integracao';

export interface NavItem {
  kind: 'item';
  key: string;
  label: string;
  to: string;
  icon: LucideIcon;
  /** Módulo exigido (can_read). Sem módulo: sempre visível. */
  module?: string;
  /** Só para o administrador global (bloco B01): não depende de módulo do catálogo. */
  globalAdminOnly?: boolean;
  /** Bloco B15: visível com o módulo OU para o administrador global (a aba "Integração com o OE": a configuração e o Estado diário). */
  globalAdminAlso?: boolean;
  /** Bloco B15 (ABI-16): visível com a leitura de qualquer um dos módulos (as abas das Pendências de integração). */
  anyOf?: string[];
  /** Regras de rota ativa (padrão: rota igual a `to` ou abaixo dela). */
  match?: (pathname: string) => boolean;
  /** Largura do conteúdo (padrão: fluid). */
  width?: ContentWidth;
  /** Termos extras para a paleta de comando. */
  keywords?: string[];
  /**
   * Contador exibido ao lado do rótulo (bloco B13: as Solicitações do OE Aguardando análise e Em reanálise). No grupo recolhido, o grupo
   * mostra a soma dos contadores dos seus itens; aberto, cada item mostra o seu (ver `groupBadge`).
   */
  badge?: NavBadge;
  /** Seção dentro do grupo (subtítulo no menu e na trilha), ex.: "Catálogo de Equipamentos" (bloco B05). */
  section?: string;
}

export interface NavGroup {
  kind: 'group';
  key: string;
  label: string;
  icon: LucideIcon;
  items: NavItem[];
}

export type NavEntry = NavItem | NavGroup;

const prefix = (...prefixes: string[]) => (p: string) =>
  prefixes.some(pre => p === pre || p.startsWith(`${pre}/`));
const exact = (...paths: string[]) => (p: string) => paths.includes(p);

const CATALOGO = 'Catálogo de Equipamentos';
const GESTAO_CLIENTES = 'Gestão de Clientes';
const CONVERSOES = 'Conversões';

// Organização do menu (pedido do usuário, dez/2026): cada assunto num grupo, nada solto além de Início e Dashboard.
//   Base Instalada  → Ciclos, Ativos e a fila das Solicitações do OE (o que é da operação da Base Instalada).
//   Integrações     → tudo o que é da integração, inclusive a "Integração com o OE" (antes em Configurações).
//   Configurações   → inclui a "Aprovação de Usuários" (antes solta no primeiro nível), logo depois de "Usuários".
//   Administração Global → as conversões na seção "Conversões".
// Rotas e permissões não mudaram; só o lugar no menu (e a trilha do cabeçalho, que segue o grupo). A chave "base-instalada" passou a ser a
// do grupo; o item da tela é "ciclos".
export const NAVIGATION: NavEntry[] = [
  { kind: 'item', key: 'inicio', label: 'Início', to: '/', icon: Home, match: exact('/'), keywords: ['home', 'página inicial'] },
  { kind: 'item', key: 'dashboard', label: 'Dashboard', to: '/dashboard', icon: LayoutDashboard, module: 'dashboard', keywords: ['indicadores', 'painel'] },
  {
    kind: 'group',
    key: 'base-instalada',
    label: 'Base Instalada',
    icon: Database,
    items: [
      // A tela da Base Instalada (Projetos → ciclos; também a Visão geral, o Projeto e as Pendências para o OE, que são subpáginas).
      { kind: 'item', key: 'ciclos', label: 'Ciclos', to: '/base-instalada', icon: RefreshCw, module: 'base_instalada', keywords: ['base instalada', 'equipamentos', 'projetos', 'pendências para o oe'] },
      { kind: 'item', key: 'ativos', label: 'Ativos', to: '/ativos', icon: HardDrive, module: 'ativos', keywords: ['equipamentos', 'serial', 'patrimônio'] },
      // Bloco B13 (ABI-02): a fila das Solicitações de Conciliação do Novo OE (sobre os ciclos), com o contador.
      { kind: 'item', key: 'solicitacoes-oe', label: 'Solicitações do OE', to: '/solicitacoes-oe', icon: Inbox, module: 'solicitacoes_oe', badge: 'solicitacoes_oe', keywords: ['conciliação', 'novo oe', 'fila', 'pendências'] },
    ],
  },
  {
    kind: 'group',
    key: 'integracoes',
    label: 'Integrações',
    icon: Plug,
    items: [
      // Bloco B15 (ABI-16): o que não chegou ao OE e o que a aplicação não conseguiu processar, com o total sem ciência no menu.
      { kind: 'item', key: 'pendencias-integracao', label: 'Pendências de integração', to: '/integracoes/pendencias', icon: AlertTriangle, anyOf: ['webhook_events', 'eventos_dominio', 'integracoes'], badge: 'pendencias_integracao', keywords: ['falhas', 'entregas com falha', 'eventos com erro', 'ciência', 'recusadas'] },
      { kind: 'item', key: 'integracoes-escopo', label: 'Escopo contratado', to: '/integracoes/escopo-contratado', icon: Plug, module: 'integracoes', match: p => prefix('/integracoes')(p) && !prefix('/integracoes/pendencias')(p), keywords: ['importação', 'integrações'] },
      { kind: 'item', key: 'eventos-dominio', label: 'Eventos de Domínio', to: '/eventos-dominio', icon: Activity, module: 'eventos_dominio', keywords: ['eventos'] },
      { kind: 'item', key: 'webhooks', label: 'Webhooks de Eventos', to: '/webhooks/eventos', icon: Webhook, module: 'webhook_events', match: prefix('/webhooks'), keywords: ['entregas', 'webhook'] },
      // Bloco B13 (ABI-01): configuração única da integração com o Novo OE, só do administrador global. Bloco B15 (ABI-15): a aba também mostra o
      // "Estado diário" a quem tem integracoes consultar (a configuração continua só do administrador global). A rota continua em /settings.
      { kind: 'item', key: 'integracao-oe', label: 'Integração com o OE', to: '/settings/integracao-oe', icon: Workflow, module: 'integracoes', globalAdminAlso: true, keywords: ['novo oe', 'chave de acesso', 'segredo', 'estado diário', 'carga inicial', 'configurações'] },
    ],
  },
  {
    kind: 'group',
    key: 'cadastros',
    label: 'Cadastros',
    icon: Package,
    items: [
      { kind: 'item', key: 'projetos', label: 'Projetos', to: '/projetos', icon: FolderKanban, module: 'projetos' },
      { kind: 'item', key: 'contratos', label: 'Contratos', to: '/contratos', icon: FileText, module: 'contratos', keywords: ['aditivos'] },
      { kind: 'item', key: 'filiais', label: 'Filiais', to: '/cadastros/filiais', icon: Building, module: 'filiais' },
      // A tela "Localidades" sai com a conversão (CLI-07, bloco B08): a conversão tira o módulo `localidades` do catálogo de permissões e o item
      // some do menu; até lá fica fora da seção "Gestão de Clientes" (para a correção dos impedimentos do relatório).
      { kind: 'item', key: 'localidades', label: 'Localidades', to: '/localidades', icon: MapPin, module: 'localidades' },
      // Blocos B06/B07 (Épico 4): a seção "Gestão de Clientes" reúne "Clientes" e "Vínculos de Clientes" (CLI-04).
      { kind: 'item', key: 'clientes', label: 'Clientes', to: '/clientes', icon: UserCheck, module: 'clientes', section: GESTAO_CLIENTES, keywords: ['lojas', 'código de terceiros', 'rede'] },
      { kind: 'item', key: 'vinculos-clientes', label: 'Vínculos de Clientes', to: '/vinculos-clientes', icon: Link2, module: 'vinculos_clientes', section: GESTAO_CLIENTES, keywords: ['vínculo', 'vigência', 'lojas do projeto', 'contrato'] },
      // Bloco B05 (Épico 3): a seção "Catálogo de Equipamentos" reúne os quatro cadastros do catálogo.
      { kind: 'item', key: 'fabricantes', label: 'Fabricantes', to: '/cadastros/fabricantes', icon: Box, module: 'fabricantes', section: CATALOGO, match: p => exact('/cadastros', '/cadastros/fabricantes')(p), keywords: ['catálogo', 'réplica'] },
      { kind: 'item', key: 'tecnologias', label: 'Tecnologias de Equipamento', to: '/cadastros/tecnologias', icon: Cpu, module: 'tecnologias', section: CATALOGO, keywords: ['catálogo', 'tecnologias'] },
      { kind: 'item', key: 'tipos-ativo', label: 'Tipos de Ativo', to: '/cadastros/tipos-ativo', icon: Layers, module: 'tipos_ativo', section: CATALOGO, keywords: ['catálogo'] },
      { kind: 'item', key: 'modelos-ativo', label: 'Modelos', to: '/cadastros/modelos-ativo', icon: Server, module: 'modelos_ativo', section: CATALOGO, keywords: ['catálogo', 'modelos de ativo', 'part number', 'código do produto'] },
    ],
  },
  {
    kind: 'group',
    key: 'configuracoes',
    label: 'Configurações',
    icon: Settings,
    items: [
      { kind: 'item', key: 'usuarios', label: 'Usuários', to: '/settings/users', icon: Users, module: 'usuarios' },
      // D-17: a fila dos cadastros pendentes, com o contador (no grupo recolhido, o contador aparece em "Configurações").
      {
        kind: 'item',
        key: 'aprovacoes',
        label: 'Aprovação de Usuários',
        to: '/aprovacoes/usuarios',
        icon: UserCheck,
        module: 'aprovacao_usuarios',
        match: prefix('/aprovacoes', '/settings/approvals'),
        keywords: ['cadastros pendentes', 'acessos', 'aprovações'],
        badge: 'approvals',
      },
      { kind: 'item', key: 'perfis', label: 'Perfis e Permissões', to: '/settings/roles', icon: ShieldAlert, module: 'papeis_permissoes', keywords: ['papéis', 'permissões'] },
      { kind: 'item', key: 'ldap', label: 'Autenticação de rede (AD)', to: '/settings/auth', icon: Server, module: 'configuracoes_ldap', width: 'narrow', keywords: ['ldap', 'active directory'] },
      { kind: 'item', key: 'smtp', label: 'E-mail/SMTP', to: '/settings/smtp', icon: Mail, module: 'smtp', width: 'narrow' },
      { kind: 'item', key: 'auditoria', label: 'Auditoria', to: '/settings/audit', icon: FileSearch, module: 'auditoria', keywords: ['logs'] },
      { kind: 'item', key: 'seguranca', label: 'Segurança/Sessão', to: '/settings/security', icon: Key, module: 'seguranca', width: 'narrow', keywords: ['senha', 'inatividade'] },
    ],
  },
  // Bloco B01: "Empresas" substitui "Unidades de negócio (BU)" de Configurações; só para o administrador global.
  {
    kind: 'group',
    key: 'admin-global',
    label: 'Administração Global',
    icon: Globe,
    items: [
      { kind: 'item', key: 'empresas', label: 'Empresas', to: '/admin-global/empresas', icon: Building2, globalAdminOnly: true, keywords: ['business units', 'tenant', 'cnpj'] },
      { kind: 'item', key: 'administradores', label: 'Relatório de administradores', to: '/admin-global/administradores', icon: ShieldAlert, globalAdminOnly: true, keywords: ['administrador global', 'privilégio'] },
      // A seção "Conversões" reúne as telas de conversão dos dados atuais (todas as empresas), na ordem dos blocos.
      // Bloco B02 (FIL-01): relatório e execução da conversão das filiais atuais (todas as empresas).
      { kind: 'item', key: 'conversao-filiais', label: 'Conversão das filiais', to: '/admin-global/conversao-filiais', icon: Building, globalAdminOnly: true, section: CONVERSOES, keywords: ['filial', 'conversão', 'relatório'] },
      // Bloco B03 (PRJ-01 e PRJ-03): relatórios e execução das conversões dos projetos atuais (todas as empresas).
      { kind: 'item', key: 'conversao-projetos', label: 'Conversão dos projetos', to: '/admin-global/conversao-projetos', icon: FolderKanban, globalAdminOnly: true, section: CONVERSOES, keywords: ['projeto', 'conversão', 'segmento', 'situação'] },
      // Bloco B05 (CAT-05): relatório de verificação e execução da conversão do catálogo atual (todas as empresas).
      { kind: 'item', key: 'conversao-catalogo', label: 'Conversão do catálogo', to: '/admin-global/conversao-catalogo', icon: Server, globalAdminOnly: true, section: CONVERSOES, keywords: ['catálogo', 'modelo', 'part number', 'conversão'] },
      { kind: 'item', key: 'conversao-contratos-ativos', label: 'Conversão de Contratos e Ativos', to: '/admin-global/conversao-contratos-ativos', icon: Server, globalAdminOnly: true, section: CONVERSOES, keywords: ['contrato', 'ativo', 'número de série', 'baixado', 'conversão'] },
      // Bloco B08 (CLI-07): relatório de verificação e execução da conversão das Localidades e dos vínculos atuais (todas as empresas).
      { kind: 'item', key: 'conversao-localidades', label: 'Conversão das Localidades', to: '/admin-global/conversao-localidades', icon: MapPin, globalAdminOnly: true, section: CONVERSOES, keywords: ['localidade', 'loja', 'vínculo', 'conversão'] },
    ],
  },
];

// ─── Permissões ───────────────────────────────────────────────────────────────

/** Remove itens sem permissão de leitura (e os só do administrador global, para os demais) e grupos vazios. */
export function filterNavigation(entries: NavEntry[], canRead: (module: string) => boolean, isGlobalAdmin = false): NavEntry[] {
  const visible = (item: NavItem) => {
    if (item.globalAdminOnly) return isGlobalAdmin;
    if (item.globalAdminAlso && isGlobalAdmin) return true;
    if (item.anyOf) return item.anyOf.some(canRead);
    return !item.module || canRead(item.module);
  };
  return entries.flatMap<NavEntry>(entry => {
    if (entry.kind === 'item') return visible(entry) ? [entry] : [];
    const items = entry.items.filter(visible);
    return items.length > 0 ? [{ ...entry, items }] : [];
  });
}

/**
 * Administrador global sem empresa no contexto (CTX-01: nenhuma empresa disponível, ou ainda sem escolha): o menu mostra só a
 * "Administração Global" — nenhum menu de dados antes de existir a empresa ativa.
 */
export function onlyGlobalAdministration(entries: NavEntry[]): NavEntry[] {
  return entries.flatMap<NavEntry>(entry => {
    if (entry.kind === 'item') return entry.globalAdminOnly || entry.globalAdminAlso ? [entry] : [];
    const items = entry.items.filter(item => item.globalAdminOnly || item.globalAdminAlso);
    return items.length > 0 ? [{ ...entry, items }] : [];
  });
}

// ─── Contadores (itens e grupos) ─────────────────────────────────────────────

/** Valor atual de cada contador (null enquanto desconhecido ou sem permissão). */
export type NavBadgeCounts = Partial<Record<NavBadge, number | null>>;

/** Contador a exibir: o número e o texto para leitor de tela que o acompanha (ex.: 1 + "aprovação pendente"). */
export interface NavBadgeInfo {
  count: number;
  /** Complemento do número, no singular ou no plural. */
  noun: string;
}

const BADGE_NOUNS: Record<NavBadge, [singular: string, plural: string]> = {
  approvals: ['aprovação pendente', 'aprovações pendentes'],
  solicitacoes_oe: ['solicitação pendente', 'solicitações pendentes'],
  pendencias_integracao: ['pendência sem ciência', 'pendências sem ciência'],
};

const nounFor = (count: number, [singular, plural]: [string, string]) => (count === 1 ? singular : plural);

/** Texto acessível completo do contador: "1 aprovação pendente", "3 pendências". */
export const badgeText = (badge: NavBadgeInfo) => `${badge.count} ${badge.noun}`;

/** Contador do item (só com valor maior que zero). */
export function itemBadge(item: NavItem, counts: NavBadgeCounts): NavBadgeInfo | null {
  if (!item.badge) return null;
  const count = counts[item.badge];
  return count && count > 0 ? { count, noun: nounFor(count, BADGE_NOUNS[item.badge]) } : null;
}

/**
 * Contador do grupo recolhido: a soma dos contadores dos itens VISÍVEIS do grupo (passe o grupo já filtrado por permissão). Um tipo só →
 * o texto do tipo ("1 aprovação pendente"); tipos diferentes → "N pendências". Aberto, o grupo não mostra o contador: cada item mostra o seu.
 */
export function groupBadge(group: NavGroup, counts: NavBadgeCounts): NavBadgeInfo | null {
  const parts = group.items.flatMap(item => {
    const badge = itemBadge(item, counts);
    return badge && item.badge ? [{ kind: item.badge, count: badge.count }] : [];
  });
  if (parts.length === 0) return null;
  const count = parts.reduce((total, part) => total + part.count, 0);
  const kinds = new Set(parts.map(part => part.kind));
  const nouns: [string, string] = kinds.size === 1 ? BADGE_NOUNS[parts[0].kind] : ['pendência', 'pendências'];
  return { count, noun: nounFor(count, nouns) };
}

/** Lista plana de itens (com o grupo de cada um). */
export function flattenNavigation(entries: NavEntry[]): Array<{ item: NavItem; group?: NavGroup }> {
  return entries.flatMap(entry =>
    entry.kind === 'item' ? [{ item: entry }] : entry.items.map(item => ({ item, group: entry })),
  );
}

const itemMatches = (item: NavItem, pathname: string) =>
  item.match ? item.match(pathname) : prefix(item.to)(pathname);

/** Item ativo para a rota (o casamento mais específico vence → no máximo um ativo). */
export function findActiveItem(entries: NavEntry[], pathname: string): { item: NavItem; group?: NavGroup } | null {
  let best: { item: NavItem; group?: NavGroup } | null = null;
  for (const candidate of flattenNavigation(entries)) {
    if (!itemMatches(candidate.item, pathname)) continue;
    if (!best || candidate.item.to.length > best.item.to.length) best = candidate;
  }
  return best;
}

// ─── Metadados de rota (trilha, título da aba, largura) ──────────────────────

export interface RouteMeta {
  /** Título da tela (título padrão da aba). */
  title: string;
  /** Trilha do cabeçalho, do grupo à tela atual. */
  trail: string[];
  width: ContentWidth;
}

/** Subpáginas que não são itens de menu. */
const SUBPAGES: Array<{ test: (p: string) => boolean; title: string }> = [
  { test: p => /^\/ativos\/[^/]+\/dossie\/?$/.test(p), title: 'Dossiê do ativo' },
  { test: p => /^\/contratos\/[^/]+\/dossie\/?$/.test(p), title: 'Dossiê do contrato' },
  { test: p => p === '/base-instalada/geral', title: 'Visão geral' },
  { test: p => p === '/base-instalada/pendencias-oe', title: 'Pendências para o OE' },
  { test: p => p.startsWith('/base-instalada/projeto/'), title: 'Projeto' },
];

/** Metadados da rota usando o mapa COMPLETO (independe de permissão). */
export function getRouteMeta(pathname: string): RouteMeta {
  const active = findActiveItem(NAVIGATION, pathname);
  if (!active) return { title: 'Página não encontrada', trail: ['Página não encontrada'], width: 'fluid' };
  const { item, group } = active;
  const trail = [...(group ? [group.label] : []), ...(item.section ? [item.section] : []), item.label];
  const sub = item.to !== pathname ? SUBPAGES.find(s => s.test(pathname)) : undefined;
  if (sub) trail.push(sub.title);
  return { title: sub?.title ?? item.label, trail, width: item.width ?? 'fluid' };
}

/** Grupo que contém a rota (para abrir o grupo automaticamente). */
export function findGroupKeyForPath(entries: NavEntry[], pathname: string): string | null {
  return findActiveItem(entries, pathname)?.group?.key ?? null;
}
