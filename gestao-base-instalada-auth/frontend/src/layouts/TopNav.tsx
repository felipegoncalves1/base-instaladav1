import React, { useLayoutEffect, useRef, useState, type RefObject } from 'react';
import { Link } from 'react-router-dom';
import * as Menu from '@radix-ui/react-dropdown-menu';
import { ChevronDown, Menu as MenuIcon } from 'lucide-react';
import { DropdownMenu, DropdownMenuContent, DropdownMenuLabel, DropdownMenuTrigger, dropdownItemClasses } from '../components/ui/DropdownMenu';
import { cn } from '../lib/utils';
import { groupBadge, itemBadge, type NavBadgeCounts, type NavEntry, type NavGroup, type NavItem } from './navigation';
import { NavCountBadge } from './NavCountBadge';

/** Folga para voltar do botão "Menu" aos grupos: evita alternar na borda. */
export const MENU_FIT_SLACK = 24;
export const COMPACT_MENU_LABEL = 'Menu';

/**
 * Os grupos cabem na barra? Compara a largura livre da área do menu (`area`)
 * com a largura que a cópia invisível dos itens (`content`) precisa, a cada
 * mudança de tamanho (ResizeObserver) e de `key` (itens visíveis). Para voltar
 * do modo compacto exige a folga. Sem medidas (jsdom), considera que cabe.
 */
export function useMenuFits(area: RefObject<HTMLElement | null>, content: RefObject<HTMLElement | null>, key: string): boolean {
  const [fits, setFits] = useState(true);

  useLayoutEffect(() => {
    const areaEl = area.current;
    const contentEl = content.current;
    if (!areaEl || !contentEl || typeof ResizeObserver === 'undefined') return undefined;
    const check = () => setFits((previous) => {
      const available = areaEl.clientWidth;
      const required = contentEl.scrollWidth;
      if (available === 0 && required === 0) return true;
      return required <= available - (previous ? 0 : MENU_FIT_SLACK);
    });
    check();
    const observer = new ResizeObserver(check);
    observer.observe(areaEl);
    observer.observe(contentEl);
    return () => observer.disconnect();
  }, [area, content, key]);

  return fits;
}

const itemClass = (active: boolean) => cn(
  'relative inline-flex h-9 flex-shrink-0 items-center gap-1.5 whitespace-nowrap rounded-lg px-3 text-sm transition-colors',
  active
    ? 'bg-sidebar-active font-semibold text-white after:absolute after:inset-x-3 after:bottom-0.5 after:h-[2px] after:rounded-full after:bg-sidebar-signal'
    : 'font-medium text-white/80 hover:bg-sidebar-hover hover:text-white data-[state=open]:bg-sidebar-hover data-[state=open]:text-white',
);

/** Ícones só em telas muito largas (sobra espaço); antes, só o texto. */
const iconClass = 'hidden h-4 w-4 flex-shrink-0 2xl:block';

export interface TopNavProps {
  entries: NavEntry[];
  activeKey: string | null;
  activeGroupKey: string | null;
  /** Contadores (aprovações pendentes, Solicitações do OE, Pendências de integração): o grupo mostra a soma; aberto, cada item o seu. */
  badgeCounts?: NavBadgeCounts;
  /** Abre a gaveta com o menu completo (quando os grupos não cabem). */
  onOpenCompactMenu: () => void;
  compactMenuOpen: boolean;
  compactMenuId: string;
  className?: string;
}

/**
 * Menu principal na barra do topo: telas soltas como links e grupos como
 * menus suspensos (Radix: setas, Enter, Esc devolve o foco ao grupo). O grupo
 * da tela atual fica destacado. Quando os itens não cabem na largura, dão
 * lugar ao botão "Menu", que abre a mesma gaveta do celular.
 */
export const TopNav: React.FC<TopNavProps> = ({
  entries,
  activeKey,
  activeGroupKey,
  badgeCounts = {},
  onOpenCompactMenu,
  compactMenuOpen,
  compactMenuId,
  className,
}) => {
  const area = useRef<HTMLElement>(null);
  const measure = useRef<HTMLDivElement>(null);
  const fits = useMenuFits(area, measure, entries.map(entry => entry.key).join('|'));

  const badgeOf = (entry: NavEntry) => (entry.kind === 'item' ? itemBadge(entry, badgeCounts) : groupBadge(entry, badgeCounts));

  const renderItem = (item: NavItem) => {
    const active = activeKey === item.key;
    const Icon = item.icon;
    const badge = itemBadge(item, badgeCounts);
    return (
      <li key={item.key}>
        <Link to={item.to} aria-current={active ? 'page' : undefined} className={itemClass(active)}>
          <Icon aria-hidden="true" className={iconClass} />
          {item.label}
          {badge && <NavCountBadge badge={badge} />}
        </Link>
      </li>
    );
  };

  const renderGroup = (group: NavGroup) => {
    const containsActive = activeGroupKey === group.key;
    const Icon = group.icon;
    // A soma dos contadores no grupo fechado; com o menu aberto, some do grupo e cada item mostra o seu.
    const badge = groupBadge(group, badgeCounts);
    return (
      <li key={group.key}>
        <DropdownMenu modal={false}>
          <DropdownMenuTrigger asChild>
            <button type="button" className={cn('group', itemClass(containsActive))} aria-current={containsActive ? 'true' : undefined}>
              <Icon aria-hidden="true" className={iconClass} />
              {group.label}
              {badge && <NavCountBadge badge={badge} className="group-data-[state=open]:hidden" />}
              <ChevronDown aria-hidden="true" className="h-3.5 w-3.5 opacity-70 transition-transform group-data-[state=open]:rotate-180" />
            </button>
          </DropdownMenuTrigger>
          <DropdownMenuContent align="start" className="min-w-[14rem]">
            {group.items.map((item, index) => {
              const active = activeKey === item.key;
              const ItemIcon = item.icon;
              const itemCount = itemBadge(item, badgeCounts);
              // Seção dentro do grupo (ex.: "Catálogo de Equipamentos", "Conversões"): rótulo antes do primeiro item da seção, como no menu lateral.
              const inicio = item.section && item.section !== group.items[index - 1]?.section;
              return (
                <React.Fragment key={item.key}>
                  {inicio && <DropdownMenuLabel>{item.section}</DropdownMenuLabel>}
                  <Menu.Item asChild>
                    <Link
                      to={item.to}
                      aria-current={active ? 'page' : undefined}
                      className={cn(dropdownItemClasses, active ? 'bg-brand-50 font-semibold text-slate-900' : 'text-slate-700')}
                    >
                      <ItemIcon aria-hidden="true" className={active ? 'text-primary' : 'text-slate-500'} />
                      <span className="min-w-0 flex-1 truncate">{item.label}</span>
                      {itemCount && <NavCountBadge badge={itemCount} tone="surface" />}
                    </Link>
                  </Menu.Item>
                </React.Fragment>
              );
            })}
          </DropdownMenuContent>
        </DropdownMenu>
      </li>
    );
  };

  return (
    <nav ref={area} aria-label="Menu principal" className={cn('relative min-w-0 flex-1 items-center', className)}>
      {/* Cópia invisível dos itens, só para medir a largura que precisam (o ativo em negrito, como na barra). */}
      <div ref={measure} aria-hidden="true" className="pointer-events-none invisible absolute left-0 top-0 flex items-center gap-1">
        {entries.map(entry => {
          const active = entry.kind === 'item' ? activeKey === entry.key : activeGroupKey === entry.key;
          const Icon = entry.icon;
          const badge = badgeOf(entry);
          return (
            <span key={entry.key} className={itemClass(active)}>
              <Icon className={iconClass} />
              {entry.label}
              {badge && <span className="px-1.5 text-xs font-bold">{badge.count}</span>}
              {entry.kind === 'group' && <ChevronDown className="h-3.5 w-3.5" />}
            </span>
          );
        })}
      </div>

      {fits ? (
        <ul className="flex items-center gap-1">
          {entries.map(entry => (entry.kind === 'item' ? renderItem(entry) : renderGroup(entry)))}
        </ul>
      ) : (
        <button
          type="button"
          onClick={onOpenCompactMenu}
          aria-haspopup="dialog"
          aria-expanded={compactMenuOpen}
          aria-controls={compactMenuOpen ? compactMenuId : undefined}
          className="inline-flex h-9 items-center gap-2 rounded-lg px-3 text-sm font-semibold text-white/90 transition-colors hover:bg-sidebar-hover hover:text-white"
        >
          <MenuIcon className="h-5 w-5" aria-hidden="true" />
          {COMPACT_MENU_LABEL}
        </button>
      )}
    </nav>
  );
};
