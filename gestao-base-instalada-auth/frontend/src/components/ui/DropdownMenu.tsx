import React from 'react';
import * as Menu from '@radix-ui/react-dropdown-menu';
import { Check } from 'lucide-react';
import { cn } from '../../lib/utils';

// ─── Menu suspenso acessível (Radix): botão de menu, setas, Esc, clique fora ─
// <DropdownMenu>
//   <DropdownMenuTrigger asChild><IconButton label="Mais ações" icon={<MoreHorizontal/>} /></DropdownMenuTrigger>
//   <DropdownMenuContent align="end">
//     <DropdownMenuItem onSelect={editar} icon={<Pencil/>}>Editar</DropdownMenuItem>
//     <DropdownMenuSeparator />
//     <DropdownMenuItem tone="danger" onSelect={pedirConfirmacao}>Cancelar ciclo</DropdownMenuItem>
//   </DropdownMenuContent>
// </DropdownMenu>

export const DropdownMenu = Menu.Root;
export const DropdownMenuTrigger = Menu.Trigger;
export const DropdownMenuGroup = Menu.Group;
export const DropdownMenuRadioGroup = Menu.RadioGroup;

export const DropdownMenuContent = React.forwardRef<
  React.ElementRef<typeof Menu.Content>,
  React.ComponentPropsWithoutRef<typeof Menu.Content>
>(({ className, sideOffset = 6, ...props }, ref) => (
  <Menu.Portal>
    <Menu.Content
      ref={ref}
      sideOffset={sideOffset}
      collisionPadding={8}
      className={cn(
        'z-popover min-w-[12rem] max-w-[min(22rem,calc(100vw-1rem))] overflow-hidden rounded-lg border border-slate-200 bg-white p-1 text-sm text-slate-800 shadow-lg animate-fade-in',
        className,
      )}
      {...props}
    />
  </Menu.Portal>
));
DropdownMenuContent.displayName = 'DropdownMenuContent';

/** Classes do item (exportadas para itens-link: <Menu.Item asChild><Link className={dropdownItemClasses} /></Menu.Item>). */
export const dropdownItemClasses =
  'relative flex min-h-[2.6667rem] cursor-pointer select-none items-center gap-2 rounded-md px-2.5 py-1.5 outline-none ' +
  'data-[highlighted]:bg-slate-100 data-[disabled]:pointer-events-none data-[disabled]:opacity-50 [&_svg]:h-4 [&_svg]:w-4 [&_svg]:shrink-0';

export interface DropdownMenuItemProps extends React.ComponentPropsWithoutRef<typeof Menu.Item> {
  icon?: React.ReactNode;
  /** danger: texto vermelho para ações destrutivas (que abrem ConfirmDialog). */
  tone?: 'default' | 'danger';
}

export const DropdownMenuItem = React.forwardRef<React.ElementRef<typeof Menu.Item>, DropdownMenuItemProps>(
  ({ className, icon, tone = 'default', children, ...props }, ref) => (
    <Menu.Item
      ref={ref}
      className={cn(dropdownItemClasses, tone === 'danger' ? 'text-danger-fg data-[highlighted]:bg-danger-bg' : 'text-slate-700', className)}
      {...props}
    >
      {icon}
      <span className="min-w-0 flex-1 truncate">{children}</span>
    </Menu.Item>
  ),
);
DropdownMenuItem.displayName = 'DropdownMenuItem';

export const DropdownMenuRadioItem = React.forwardRef<
  React.ElementRef<typeof Menu.RadioItem>,
  React.ComponentPropsWithoutRef<typeof Menu.RadioItem>
>(({ className, children, ...props }, ref) => (
  <Menu.RadioItem ref={ref} className={cn(dropdownItemClasses, 'pl-8 text-slate-700', className)} {...props}>
    <span className="absolute left-2.5 flex h-4 w-4 items-center justify-center">
      <Menu.ItemIndicator>
        <Check className="text-primary" aria-hidden="true" />
      </Menu.ItemIndicator>
    </span>
    {children}
  </Menu.RadioItem>
));
DropdownMenuRadioItem.displayName = 'DropdownMenuRadioItem';

export const DropdownMenuCheckboxItem = React.forwardRef<
  React.ElementRef<typeof Menu.CheckboxItem>,
  React.ComponentPropsWithoutRef<typeof Menu.CheckboxItem>
>(({ className, children, ...props }, ref) => (
  <Menu.CheckboxItem ref={ref} className={cn(dropdownItemClasses, 'pl-8 text-slate-700', className)} {...props}>
    <span className="absolute left-2.5 flex h-4 w-4 items-center justify-center">
      <Menu.ItemIndicator>
        <Check className="text-primary" aria-hidden="true" />
      </Menu.ItemIndicator>
    </span>
    {children}
  </Menu.CheckboxItem>
));
DropdownMenuCheckboxItem.displayName = 'DropdownMenuCheckboxItem';

export const DropdownMenuLabel = React.forwardRef<
  React.ElementRef<typeof Menu.Label>,
  React.ComponentPropsWithoutRef<typeof Menu.Label>
>(({ className, ...props }, ref) => (
  <Menu.Label ref={ref} className={cn('px-2.5 py-1.5 text-xs font-semibold text-slate-600', className)} {...props} />
));
DropdownMenuLabel.displayName = 'DropdownMenuLabel';

export const DropdownMenuSeparator = React.forwardRef<
  React.ElementRef<typeof Menu.Separator>,
  React.ComponentPropsWithoutRef<typeof Menu.Separator>
>(({ className, ...props }, ref) => (
  <Menu.Separator ref={ref} className={cn('-mx-1 my-1 h-px bg-slate-200', className)} {...props} />
));
DropdownMenuSeparator.displayName = 'DropdownMenuSeparator';
