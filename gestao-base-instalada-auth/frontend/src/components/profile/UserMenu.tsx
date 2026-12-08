import React, { useState } from 'react';
import { ArrowLeftRight, Camera, ChevronDown, ChevronsUpDown, KeyRound, LogOut, SlidersHorizontal } from 'lucide-react';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '../ui/DropdownMenu';
import { Tooltip } from '../ui/Tooltip';
import { cn } from '../../lib/utils';
import { UserAvatar } from './UserAvatar';
import { ACCOUNT_MENU_TEXTS as T } from './profileTexts';
import { ChangePasswordDialog } from './ChangePasswordDialog';
import { useAuth } from '../../context/AuthContext';

export interface UserMenuProps {
  name: string;
  login: string;
  roleName?: string | null;
  photoVersion?: string | null;
  /**
   * sidebar: rodapé do menu lateral (nome e login visíveis; recolhido, só o avatar);
   * topbar: canto direito da barra do topo (nome a partir de telas largas).
   */
  variant: 'sidebar' | 'topbar';
  collapsed?: boolean;
  onOpenPhoto: () => void;
  onOpenPreferences: () => void;
  onLogout: () => void;
  /** "Trocar empresa ou Projeto" (CTX-04): o item aparece quando informado. */
  onOpenContext?: () => void;
}

/**
 * Menu da conta: avatar (foto do perfil ou inicial) que abre "Foto do perfil",
 * "Preferências", "Alterar senha" (só conta local; contas de rede trocam no
 * Windows/AD) e "Encerrar sessão". Teclado do Radix: Enter/Espaço/seta
 * abrem, setas percorrem, Esc fecha e devolve o foco ao avatar.
 * A janela "Alterar senha" fica aqui (usa a sessão do AuthContext).
 */
export const UserMenu: React.FC<UserMenuProps> = ({
  name,
  login,
  roleName,
  photoVersion,
  variant,
  collapsed = false,
  onOpenPhoto,
  onOpenPreferences,
  onLogout,
  onOpenContext,
}) => {
  const iconOnly = variant === 'sidebar' && collapsed;
  const { user, changePassword } = useAuth();
  const canChangePassword = Boolean(user && changePassword && (user.isLocalAccount ?? user.auth_type === 'local'));
  const [passwordOpen, setPasswordOpen] = useState(false);

  const trigger = (
    <DropdownMenuTrigger asChild>
      <button
        type="button"
        aria-label={iconOnly || variant === 'topbar' ? T.trigger(name) : undefined}
        className={cn(
          'group flex min-w-0 items-center rounded-lg text-left text-white transition-colors hover:bg-sidebar-hover data-[state=open]:bg-sidebar-active',
          variant === 'sidebar' && !collapsed && 'flex-1 gap-3 px-1.5 py-1',
          iconOnly && 'h-10 w-10 justify-center',
          variant === 'topbar' && 'h-10 gap-2 px-1.5',
        )}
      >
        <UserAvatar name={name} photoVersion={photoVersion} size={variant === 'topbar' ? 'sm' : 'md'} />
        {variant === 'sidebar' && !collapsed && (
          <>
            <span className="min-w-0 flex-1">
              <span className="block truncate text-sm font-semibold leading-tight text-white">{name}</span>
              <span className="mt-0.5 block truncate text-xs leading-tight text-white/75">{login}</span>
            </span>
            <ChevronsUpDown className="h-4 w-4 flex-shrink-0 text-white/70" aria-hidden="true" />
          </>
        )}
        {variant === 'topbar' && (
          <>
            <span className="hidden max-w-[12rem] truncate text-sm font-semibold xl:inline">{name}</span>
            <ChevronDown className="h-4 w-4 flex-shrink-0 text-white/70" aria-hidden="true" />
          </>
        )}
      </button>
    </DropdownMenuTrigger>
  );

  return (
    <DropdownMenu modal={false}>
      {iconOnly ? <Tooltip content={name} side="right">{trigger}</Tooltip> : trigger}
      <DropdownMenuContent
        side={variant === 'topbar' ? 'bottom' : collapsed ? 'right' : 'top'}
        align={variant === 'topbar' ? 'end' : 'start'}
        className="min-w-[15rem]"
      >
        <DropdownMenuLabel className="flex items-center gap-3 py-2 font-normal">
          <UserAvatar name={name} photoVersion={photoVersion} size="lg" tone="onLight" />
          <span className="min-w-0">
            <span className="block truncate text-sm font-semibold text-slate-900">{name}</span>
            <span className="block truncate text-xs text-slate-600">{login}</span>
            {roleName && <span className="block truncate text-xs text-slate-600">Perfil: {roleName}</span>}
          </span>
        </DropdownMenuLabel>
        <DropdownMenuSeparator />
        {onOpenContext && (
          <>
            <DropdownMenuItem icon={<ArrowLeftRight aria-hidden="true" />} onSelect={onOpenContext}>{T.context}</DropdownMenuItem>
            <DropdownMenuSeparator />
          </>
        )}
        <DropdownMenuItem icon={<Camera aria-hidden="true" />} onSelect={onOpenPhoto}>{T.photo}</DropdownMenuItem>
        <DropdownMenuItem icon={<SlidersHorizontal aria-hidden="true" />} onSelect={onOpenPreferences}>{T.preferences}</DropdownMenuItem>
        {canChangePassword && (
          <DropdownMenuItem icon={<KeyRound aria-hidden="true" />} onSelect={() => setPasswordOpen(true)}>
            {T.changePassword}
          </DropdownMenuItem>
        )}
        <DropdownMenuSeparator />
        <DropdownMenuItem icon={<LogOut aria-hidden="true" />} onSelect={onLogout}>{T.logout}</DropdownMenuItem>
      </DropdownMenuContent>
      {canChangePassword && (
        <ChangePasswordDialog
          open={passwordOpen}
          onClose={() => setPasswordOpen(false)}
          policy={user?.passwordPolicy}
          login={user?.login}
          onSubmit={changePassword}
        />
      )}
    </DropdownMenu>
  );
};
