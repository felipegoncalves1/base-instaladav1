import React, { useEffect } from 'react';
import * as Dialog from '@radix-ui/react-dialog';
import { Command } from 'cmdk';
import { useNavigate } from 'react-router-dom';
import { CornerDownLeft, Search } from 'lucide-react';
import type { LucideIcon } from 'lucide-react';
import { matchesSearch } from '../utils/search';

// ─── Paleta de comando (Ctrl+K / ⌘K) ─────────────────────────────────────────
// Lista só as telas que a pessoa pode ver (mesma lógica de permissão do menu)
// e navega ao escolher. Busca sem diferenciar acentos.

export interface CommandPaletteItem {
  id: string;
  label: string;
  /** Tela de destino. Sem ela, o item é uma ação (onSelect), ex.: "Preferências". */
  to?: string;
  /** Ação executada ao escolher (no lugar da navegação). */
  onSelect?: () => void;
  /** Grupo exibido como cabeçalho (ex.: "Cadastros"). */
  group: string;
  icon?: LucideIcon;
  /** Termos extras de busca. */
  keywords?: string[];
}

export interface CommandPaletteProps {
  items: CommandPaletteItem[];
  open: boolean;
  onOpenChange: (open: boolean) => void;
}

/** Atalho global Ctrl+K / ⌘K para abrir/fechar a paleta. */
export function useCommandPaletteShortcut(toggle: () => void, enabled = true): void {
  useEffect(() => {
    if (!enabled) return;
    const handler = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && !e.altKey && !e.shiftKey && e.key.toLowerCase() === 'k') {
        e.preventDefault();
        toggle();
      }
    };
    window.addEventListener('keydown', handler);
    return () => window.removeEventListener('keydown', handler);
  }, [toggle, enabled]);
}

/** Rótulo do atalho conforme o sistema (⌘K no Mac, Ctrl+K nos demais). */
export function commandShortcutLabel(): string {
  if (typeof navigator !== 'undefined' && /Mac|iPhone|iPad/i.test(navigator.platform || navigator.userAgent)) return '⌘K';
  return 'Ctrl+K';
}

const filterItems = (value: string, search: string, keywords?: string[]) =>
  matchesSearch([value, ...(keywords ?? [])].join(' '), search) ? 1 : 0;

export const CommandPalette: React.FC<CommandPaletteProps> = ({ items, open, onOpenChange }) => {
  const navigate = useNavigate();

  const groups = items.reduce<Record<string, CommandPaletteItem[]>>((acc, item) => {
    (acc[item.group] ??= []).push(item);
    return acc;
  }, {});

  const choose = (item: CommandPaletteItem) => {
    onOpenChange(false);
    if (item.onSelect) item.onSelect();
    else if (item.to) navigate(item.to);
  };

  return (
    <Dialog.Root open={open} onOpenChange={onOpenChange}>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-[1000] bg-slate-950/40 backdrop-blur-[2px] animate-fade-in" />
        <Dialog.Content
          aria-describedby={undefined}
          className="fixed left-1/2 top-[12vh] z-[1000] w-[calc(100vw-2rem)] max-w-xl -translate-x-1/2 overflow-hidden rounded-xl border border-slate-200 bg-white shadow-2xl animate-modal-in focus:outline-none"
        >
          <Dialog.Title className="sr-only">Ir para uma tela</Dialog.Title>
          <Command label="Buscar telas" filter={filterItems} loop>
            <div className="flex items-center gap-2 border-b border-slate-200 px-4">
              <Search className="h-4 w-4 shrink-0 text-slate-500" aria-hidden="true" />
              <Command.Input
                autoFocus
                placeholder="Buscar telas…"
                aria-label="Buscar telas"
                className="h-14 w-full bg-transparent text-base text-slate-800 placeholder:text-slate-500"
                style={{ border: 'none' }}
              />
            </div>
            <Command.List className="max-h-[min(60vh,26rem)] overflow-y-auto p-2">
              <Command.Empty className="px-3 py-8 text-center text-sm text-slate-600">
                Nenhuma tela encontrada.
              </Command.Empty>
              {Object.entries(groups).map(([group, groupItems]) => (
                <Command.Group
                  key={group}
                  heading={group}
                  className="[&_[cmdk-group-heading]]:px-2 [&_[cmdk-group-heading]]:pb-1 [&_[cmdk-group-heading]]:pt-2 [&_[cmdk-group-heading]]:text-xs [&_[cmdk-group-heading]]:font-semibold [&_[cmdk-group-heading]]:text-slate-600"
                >
                  {groupItems.map(item => {
                    const Icon = item.icon;
                    return (
                      <Command.Item
                        key={item.id}
                        value={item.label}
                        keywords={[group, ...(item.to ? [item.to] : []), ...(item.keywords ?? [])]}
                        onSelect={() => choose(item)}
                        className="group flex min-h-[2.6667rem] cursor-pointer items-center gap-3 rounded-lg px-2.5 py-2 text-sm text-slate-800 data-[selected=true]:bg-slate-100"
                      >
                        {Icon && <Icon className="h-4 w-4 shrink-0 text-slate-500" aria-hidden="true" />}
                        <span className="min-w-0 flex-1 truncate">{item.label}</span>
                        <CornerDownLeft className="h-3.5 w-3.5 text-slate-400 opacity-0 group-data-[selected=true]:opacity-100" aria-hidden="true" />
                      </Command.Item>
                    );
                  })}
                </Command.Group>
              ))}
            </Command.List>
            <div className="flex items-center justify-between border-t border-slate-200 bg-slate-50 px-4 py-2 text-xs text-slate-600">
              <span>↑ ↓ para navegar · Enter para abrir</span>
              <span>Esc para fechar</span>
            </div>
          </Command>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
};
