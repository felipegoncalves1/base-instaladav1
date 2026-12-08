import React from 'react';
import { cn } from '../lib/utils';
import { badgeText, type NavBadgeInfo } from './navigation';

// ─── Contador do menu (itens e grupos) ───────────────────────────────────────
// O mesmo "verdinho" no menu lateral, no menu do topo e na gaveta. Na tela, só
// o número; o leitor de tela lê o texto completo ("Configurações, 1 aprovação pendente").

interface NavCountBadgeProps {
  badge: NavBadgeInfo;
  /**
   * menu: sobre a cor do menu (verde-sinal com texto na cor do menu, como já era);
   * surface: dentro do menu suspenso, sobre a superfície (verde da marca/ação com texto branco, ≥ 4,5:1).
   */
  tone?: 'menu' | 'surface';
  className?: string;
}

export const NavCountBadge: React.FC<NavCountBadgeProps> = ({ badge, tone = 'menu', className }) => (
  <span
    className={cn(
      'inline-flex flex-shrink-0 items-center rounded-full px-1.5 py-px text-xs font-bold',
      tone === 'menu' ? 'bg-sidebar-signal text-sidebar' : 'bg-primary text-white',
      className,
    )}
  >
    <span aria-hidden="true">{badge.count}</span>
    {/* A vírgula separa do rótulo (o espaço inicial se perde no cálculo do nome): "Configurações, 1 aprovação pendente". */}
    <span className="sr-only">{`, ${badgeText(badge)}`}</span>
  </span>
);

/** Ponto do contador no menu recolhido em trilho (o número vai no nome acessível do link ou do grupo). */
export const NavCountDot: React.FC = () => (
  <span aria-hidden="true" className="absolute right-1.5 top-1.5 h-2 w-2 rounded-full bg-sidebar-signal" />
);
