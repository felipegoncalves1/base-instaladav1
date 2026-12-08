import React, { useState } from 'react';
import { cn } from '../../lib/utils';
import { useProfilePhotoUrl } from './profilePhotoService';

const SIZES = {
  sm: 'h-7 w-7 text-xs',
  md: 'h-8 w-8 text-sm',
  lg: 'h-12 w-12 text-lg',
  xl: 'h-16 w-16 text-2xl',
} as const;

export interface UserAvatarProps {
  name: string;
  /** Versão da foto do perfil (sem foto: a inicial do nome). */
  photoVersion?: string | null;
  size?: keyof typeof SIZES;
  /** onDark: sobre o menu (cor do menu); onLight: sobre a superfície. */
  tone?: 'onDark' | 'onLight';
  className?: string;
}

/** Inicial do nome para o avatar sem foto. */
export const avatarInitial = (name: string) => (name.trim().charAt(0) || '?').toUpperCase();

/**
 * Avatar da conta: a foto do perfil ou, sem ela (ou se a imagem não
 * carregar), a inicial do nome. Decorativo: o nome acessível fica em quem o usa.
 */
export const UserAvatar: React.FC<UserAvatarProps> = ({ name, photoVersion, size = 'md', tone = 'onDark', className }) => {
  const url = useProfilePhotoUrl(photoVersion);
  // A falha vale só para o endereço em que aconteceu: a foto nova tenta de novo.
  const [failed, setFailed] = useState<string | null>(null);
  const showPhoto = url !== null && failed !== url;

  return (
    <span
      aria-hidden="true"
      data-photo={showPhoto ? 'true' : 'false'}
      className={cn(
        'inline-flex flex-shrink-0 select-none items-center justify-center overflow-hidden rounded-full font-bold',
        SIZES[size],
        tone === 'onDark' ? 'bg-sidebar-active text-white' : 'bg-brand-50 text-brand-700',
        className,
      )}
    >
      {showPhoto
        ? <img src={url} alt="" draggable={false} className="h-full w-full object-cover" onError={() => setFailed(url)} />
        : avatarInitial(name)}
    </span>
  );
};
