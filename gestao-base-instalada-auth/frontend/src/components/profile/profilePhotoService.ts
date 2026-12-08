import { useEffect, useState } from 'react';
import api from '../../services/api';
import type { ProfilePhotoMeta } from '../../context/AuthContext';
import { blobToDataUrl } from './photoCrop';

// ─── Foto do perfil: envio, remoção e endereço local da imagem ──────────────
// A imagem exige o token (GET /auth/me/photo), então não dá para usar a URL
// direto no <img>: ela é baixada uma vez por versão e vira um endereço local
// (blob:). A versão muda a cada envio; a anterior é liberada.

/** Mensagem legível de um erro da API (`{ error }` já normalizado pelo cliente). */
export function apiMessage(err: unknown, fallback: string): string {
  const data = (err as { response?: { data?: any } })?.response?.data;
  if (typeof data?.error === 'string' && data.error) return data.error;
  if (typeof data?.error?.message === 'string' && data.error.message) return data.error.message;
  if (typeof data?.message === 'string' && data.message) return data.message;
  return fallback;
}

const urls = new Map<string, Promise<string | null>>();
let currentVersion: string | null = null;

const canCreateObjectUrl = () => typeof URL !== 'undefined' && typeof URL.createObjectURL === 'function';

function release(version: string) {
  const previous = urls.get(version);
  urls.delete(version);
  previous?.then((url) => { if (url && typeof URL.revokeObjectURL === 'function') URL.revokeObjectURL(url); });
}

function track(version: string) {
  if (currentVersion && currentVersion !== version) release(currentVersion);
  currentVersion = version;
}

/** Endereço local da foto da versão (baixa uma vez). Falha: null (o avatar mostra a inicial). */
export function loadProfilePhotoUrl(version: string): Promise<string | null> {
  let pending = urls.get(version);
  if (!pending) {
    pending = api
      .get('/auth/me/photo', { params: { v: version }, responseType: 'blob' })
      .then((response) => (canCreateObjectUrl() ? URL.createObjectURL(response.data as Blob) : null))
      .catch(() => {
        urls.delete(version); // tenta de novo na próxima vez
        return null;
      });
    urls.set(version, pending);
  }
  track(version);
  return pending;
}

/** A foto recém-enviada já está no navegador: evita baixá-la de novo. */
export function primeProfilePhoto(version: string, image: Blob): void {
  if (!canCreateObjectUrl()) return;
  urls.set(version, Promise.resolve(URL.createObjectURL(image)));
  track(version);
}

/** Envia a imagem já recortada; devolve a nova versão. */
export async function uploadProfilePhoto(image: Blob): Promise<ProfilePhotoMeta> {
  const dataUrl = await blobToDataUrl(image);
  const response = await api.put('/auth/me/photo', { image: dataUrl }, { timeout: 30000 });
  const meta = response.data?.data as ProfilePhotoMeta;
  primeProfilePhoto(meta.version, image);
  return meta;
}

export async function removeProfilePhoto(): Promise<void> {
  await api.delete('/auth/me/photo');
  if (currentVersion) release(currentVersion);
  currentVersion = null;
}

/** Endereço local da foto da versão informada (null enquanto carrega, sem foto ou com falha). */
export function useProfilePhotoUrl(version: string | null | undefined): string | null {
  const [loaded, setLoaded] = useState<{ version: string; url: string | null } | null>(null);

  useEffect(() => {
    if (!version) return undefined;
    let alive = true;
    loadProfilePhotoUrl(version).then((url) => { if (alive) setLoaded({ version, url }); });
    return () => { alive = false; };
  }, [version]);

  return version && loaded?.version === version ? loaded.url : null;
}
