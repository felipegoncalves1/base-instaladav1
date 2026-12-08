import React from 'react';
import * as TabsPrimitive from '@radix-ui/react-tabs';
import { cn } from '../../lib/utils';

// ─── Abas acessíveis (Radix): tablist/tab/tabpanel, setas, Home/End ─────────
// <Tabs value={aba} onValueChange={setAba}>
//   <TabsList aria-label="Seções do ativo">
//     <TabsTrigger value="geral">Visão geral</TabsTrigger>
//     <TabsTrigger value="ciclos" count={3}>Ciclos</TabsTrigger>
//   </TabsList>
//   <TabsContent value="geral">…</TabsContent>
// </Tabs>
// Para guardar a aba no endereço, ligue value/onValueChange a useSearchParams.

export const Tabs = TabsPrimitive.Root;

export const TabsList = React.forwardRef<
  React.ElementRef<typeof TabsPrimitive.List>,
  React.ComponentPropsWithoutRef<typeof TabsPrimitive.List>
>(({ className, ...props }, ref) => (
  <TabsPrimitive.List
    ref={ref}
    className={cn('flex max-w-full items-end gap-1 overflow-x-auto border-b border-slate-200', className)}
    {...props}
  />
));
TabsList.displayName = 'TabsList';

export interface TabsTriggerProps extends React.ComponentPropsWithoutRef<typeof TabsPrimitive.Trigger> {
  /** Contador opcional ao lado do rótulo. */
  count?: number;
  icon?: React.ReactNode;
}

export const TabsTrigger = React.forwardRef<React.ElementRef<typeof TabsPrimitive.Trigger>, TabsTriggerProps>(
  ({ className, children, count, icon, ...props }, ref) => (
    <TabsPrimitive.Trigger
      ref={ref}
      className={cn(
        '-mb-px inline-flex h-11 shrink-0 items-center gap-2 border-b-2 border-transparent px-3 text-sm font-medium text-slate-600 transition-colors',
        'hover:text-slate-900 disabled:cursor-not-allowed disabled:opacity-50',
        'data-[state=active]:border-primary data-[state=active]:font-semibold data-[state=active]:text-slate-900',
        '[&_svg]:h-4 [&_svg]:w-4',
        className,
      )}
      {...props}
    >
      {icon}
      {children}
      {count !== undefined && (
        <span className="rounded-full bg-slate-100 px-1.5 py-px text-xs font-semibold text-slate-700">{count}</span>
      )}
    </TabsPrimitive.Trigger>
  ),
);
TabsTrigger.displayName = 'TabsTrigger';

export const TabsContent = React.forwardRef<
  React.ElementRef<typeof TabsPrimitive.Content>,
  React.ComponentPropsWithoutRef<typeof TabsPrimitive.Content>
>(({ className, ...props }, ref) => (
  <TabsPrimitive.Content ref={ref} className={cn('pt-4 focus-visible:outline-none', className)} {...props} />
));
TabsContent.displayName = 'TabsContent';
