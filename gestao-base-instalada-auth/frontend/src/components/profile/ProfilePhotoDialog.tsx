import React, { useEffect, useRef, useState } from 'react';
import { ImagePlus, Trash2 } from 'lucide-react';
import { AppModal } from '../AppModal';
import { ConfirmDialog } from '../ConfirmDialog';
import { Button } from '../ui/Button';
import { DialogCancelButton } from '../ui/DialogParts';
import { notify } from '../ui/Toast';
import { cn } from '../../lib/utils';
import type { ProfilePhotoMeta } from '../../context/AuthContext';
import {
  ACCEPTED_EXTENSIONS,
  ACCEPTED_TYPES,
  clampCrop,
  displayStyle,
  initialCrop,
  isAcceptedFile,
  KEY_STEP,
  MAX_SOURCE_BYTES,
  MAX_ZOOM,
  MIN_ZOOM,
  moveCrop,
  renderCroppedPhoto,
  zoomCrop,
  type CanvasFactory,
  type CropState,
} from './photoCrop';
import { apiMessage, removeProfilePhoto, uploadProfilePhoto } from './profilePhotoService';
import { PHOTO_TEXTS as T } from './profileTexts';
import { UserAvatar } from './UserAvatar';

/** Lado da área de recorte e da pré-visualização, em pixels da tela. */
export const CROP_VIEWPORT = 240;
export const PREVIEW_SIZE = 72;

const ACCEPT = [...ACCEPTED_EXTENSIONS, ...ACCEPTED_TYPES].join(',');

export interface ProfilePhotoDialogProps {
  open: boolean;
  name: string;
  /** Foto atual da sessão. */
  photo: ProfilePhotoMeta | null | undefined;
  onClose: () => void;
  /** Foto salva (nova versão) ou removida (null). */
  onChanged: (photo: ProfilePhotoMeta | null) => void;
  /** Canvas do desenho (trocado nos testes). */
  createCanvas?: CanvasFactory;
}

interface Chosen {
  url: string;
  width: number;
  height: number;
}

/**
 * Janela "Foto do perfil", aberta pelo menu da conta: escolher a imagem (JPG,
 * PNG ou WebP; clique ou arrastar), recortar em círculo (zoom e arrasto pelo
 * mouse, toque ou setas), pré-visualizar no tamanho do avatar, salvar (a
 * imagem vai já recortada, reduzida a 256 × 256 e sem metadados) e remover a
 * foto enviada (com confirmação).
 */
export const ProfilePhotoDialog: React.FC<ProfilePhotoDialogProps> = ({ open, name, photo, onClose, onChanged, createCanvas }) => {
  const [url, setUrl] = useState<string | null>(null);
  const [chosen, setChosen] = useState<Chosen | null>(null);
  const [crop, setCrop] = useState<CropState | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [confirmRemove, setConfirmRemove] = useState(false);
  const [dragOver, setDragOver] = useState(false);
  const image = useRef<HTMLImageElement | null>(null);
  const fileInput = useRef<HTMLInputElement | null>(null);
  const drag = useRef<{ x: number; y: number } | null>(null);

  // Cada abertura começa sem imagem escolhida (ajuste do estado durante a renderização).
  const [wasOpen, setWasOpen] = useState(open);
  if (wasOpen !== open) {
    setWasOpen(open);
    if (!open) {
      setUrl(null);
      setChosen(null);
      setCrop(null);
      setError(null);
      setConfirmRemove(false);
    }
  }

  // O endereço local da imagem escolhida é liberado ao trocar de imagem ou fechar.
  useEffect(() => () => {
    if (url && typeof URL.revokeObjectURL === 'function') URL.revokeObjectURL(url);
  }, [url]);

  const choose = (file: File | undefined | null) => {
    if (!file) return;
    setChosen(null);
    setCrop(null);
    if (!isAcceptedFile(file)) {
      setError(T.invalidType);
      return;
    }
    if (file.size > MAX_SOURCE_BYTES) {
      setError(T.tooLarge);
      return;
    }
    setError(null);
    setUrl(URL.createObjectURL(file));
  };

  const loaded = (element: HTMLImageElement) => {
    if (!url || !element.naturalWidth || !element.naturalHeight) return;
    setChosen({ url, width: element.naturalWidth, height: element.naturalHeight });
    setCrop(initialCrop(element.naturalWidth, element.naturalHeight));
  };

  const move = (dx: number, dy: number) => {
    if (chosen && crop) setCrop(moveCrop(chosen.width, chosen.height, crop, dx, dy, CROP_VIEWPORT));
  };

  const zoom = (value: number) => {
    if (chosen && crop) setCrop(zoomCrop(chosen.width, chosen.height, crop, value));
  };

  const onPointerDown = (event: React.PointerEvent<HTMLDivElement>) => {
    drag.current = { x: event.clientX, y: event.clientY };
    event.currentTarget.setPointerCapture?.(event.pointerId);
  };

  const onPointerMove = (event: React.PointerEvent<HTMLDivElement>) => {
    if (!drag.current) return;
    move(event.clientX - drag.current.x, event.clientY - drag.current.y);
    drag.current = { x: event.clientX, y: event.clientY };
  };

  const onCropKeyDown = (event: React.KeyboardEvent<HTMLDivElement>) => {
    const moves: Record<string, [number, number]> = {
      ArrowLeft: [-KEY_STEP, 0], ArrowRight: [KEY_STEP, 0], ArrowUp: [0, -KEY_STEP], ArrowDown: [0, KEY_STEP],
    };
    if (moves[event.key]) {
      event.preventDefault();
      move(...moves[event.key]);
    } else if ((event.key === '+' || event.key === '=') && crop) {
      event.preventDefault();
      zoom(crop.zoom + 0.1);
    } else if (event.key === '-' && crop) {
      event.preventDefault();
      zoom(crop.zoom - 0.1);
    }
  };

  const save = async () => {
    if (!chosen || !crop || !image.current) return;
    setSaving(true);
    setError(null);
    try {
      let blob: Blob;
      try {
        blob = await renderCroppedPhoto(image.current, chosen.width, chosen.height, clampCrop(chosen.width, chosen.height, crop), createCanvas);
      } catch {
        setError(T.notPrepared);
        return;
      }
      const saved = await uploadProfilePhoto(blob);
      onChanged(saved);
      notify.success(T.saved);
      onClose();
    } catch (err) {
      setError(apiMessage(err, T.saveError));
    } finally {
      setSaving(false);
    }
  };

  const remove = async () => {
    try {
      await removeProfilePhoto();
      setConfirmRemove(false);
      onChanged(null);
      notify.success(T.removed);
      onClose();
    } catch (err) {
      setConfirmRemove(false);
      setError(apiMessage(err, T.removeError));
    }
  };

  const openPicker = () => fileInput.current?.click();
  const style = chosen && crop ? displayStyle(chosen.width, chosen.height, crop, CROP_VIEWPORT) : null;
  const previewStyle = chosen && crop ? displayStyle(chosen.width, chosen.height, crop, PREVIEW_SIZE) : null;

  return (
    <>
      <AppModal
        open={open}
        onClose={onClose}
        title={T.title}
        description={T.help}
        size="xl"
        isDirty={!!chosen}
        footer={(
          <div className="flex w-full flex-wrap items-center justify-between gap-2.5">
            <span>
              {photo && (
                <Button variant="ghost" leftIcon={<Trash2 className="h-4 w-4" aria-hidden="true" />} onClick={() => setConfirmRemove(true)} disabled={saving}>
                  {T.remove}
                </Button>
              )}
            </span>
            <span className="flex gap-2.5">
              <DialogCancelButton />
              <Button onClick={save} loading={saving} loadingText="Salvando..." disabled={!chosen}>{T.save}</Button>
            </span>
          </div>
        )}
      >
        <div className="mb-4 flex items-center gap-3">
          <UserAvatar name={name} photoVersion={photo?.version} size="xl" tone="onLight" />
          <p className="text-sm text-slate-600">{photo ? T.hasPhoto : T.noPhoto}</p>
        </div>

        <input
          ref={fileInput}
          type="file"
          accept={ACCEPT}
          className="sr-only"
          tabIndex={-1}
          aria-hidden="true"
          onChange={(event) => {
            choose(event.target.files?.[0]);
            event.target.value = '';
          }}
        />

        {!url ? (
          <button
            type="button"
            onClick={openPicker}
            onDragOver={(event) => { event.preventDefault(); setDragOver(true); }}
            onDragLeave={() => setDragOver(false)}
            onDrop={(event) => {
              event.preventDefault();
              setDragOver(false);
              choose(event.dataTransfer.files?.[0]);
            }}
            className={cn(
              'flex w-full flex-col items-center justify-center gap-1.5 rounded-xl border-2 border-dashed px-6 py-8 text-center transition-colors',
              dragOver ? 'border-primary bg-brand-50' : 'border-slate-300 bg-slate-50 hover:border-slate-400',
            )}
          >
            <ImagePlus className="h-8 w-8 text-slate-500" aria-hidden="true" />
            <span className="text-sm font-semibold text-slate-800">{T.drop}</span>
            <span className="text-xs text-slate-600">{T.dropHint}</span>
          </button>
        ) : (
          <div className="flex flex-wrap items-start gap-6">
            <div className="flex flex-col gap-3">
              <div
                role="group"
                tabIndex={0}
                aria-label={T.cropLabel}
                onPointerDown={onPointerDown}
                onPointerMove={onPointerMove}
                onPointerUp={() => { drag.current = null; }}
                onPointerCancel={() => { drag.current = null; }}
                onKeyDown={onCropKeyDown}
                className="relative cursor-grab touch-none select-none overflow-hidden rounded-lg bg-slate-100 active:cursor-grabbing"
                style={{ width: CROP_VIEWPORT, height: CROP_VIEWPORT }}
              >
                <img
                  ref={image}
                  src={url}
                  alt=""
                  draggable={false}
                  className="pointer-events-none absolute max-w-none"
                  style={style ?? { visibility: 'hidden' }}
                  onLoad={(event) => loaded(event.currentTarget)}
                  onError={() => {
                    setUrl(null);
                    setError(T.unreadable);
                  }}
                />
                {/* Máscara circular: o que fica fora do círculo não entra na foto */}
                <span aria-hidden="true" className="pointer-events-none absolute inset-0 rounded-full shadow-[0_0_0_999px_rgba(2,6,23,0.5)]" />
              </div>
              <label className="flex items-center gap-3 text-sm text-slate-700">
                <span className="w-10">{T.zoom}</span>
                <input
                  type="range"
                  min={MIN_ZOOM}
                  max={MAX_ZOOM}
                  step={0.01}
                  value={crop?.zoom ?? MIN_ZOOM}
                  disabled={!crop}
                  onChange={(event) => zoom(Number(event.target.value))}
                  className="h-2 flex-1 cursor-pointer accent-[#137a3a]"
                />
              </label>
              <Button variant="secondary" size="sm" leftIcon={<ImagePlus className="h-4 w-4" aria-hidden="true" />} onClick={openPicker}>
                {T.chooseOther}
              </Button>
            </div>
            <div className="flex flex-col items-center gap-2 text-sm text-slate-600">
              <span>{T.preview}</span>
              <div aria-hidden="true" className="relative overflow-hidden rounded-full bg-slate-100" style={{ width: PREVIEW_SIZE, height: PREVIEW_SIZE }}>
                {previewStyle && <img src={url} alt="" className="absolute max-w-none" style={previewStyle} />}
              </div>
            </div>
          </div>
        )}

        {error && (
          <p role="alert" className="mt-4 rounded-lg border border-danger-border bg-danger-bg px-3 py-2 text-sm text-danger-fg">
            {error}
          </p>
        )}
      </AppModal>

      <ConfirmDialog
        open={confirmRemove}
        title={T.removeConfirmTitle}
        message={T.removeConfirmText}
        description={T.removeConfirmDescription}
        confirmLabel={T.remove}
        variant="destructive"
        onConfirm={remove}
        onCancel={() => setConfirmRemove(false)}
      />
    </>
  );
};
