import React, { useId, useState } from 'react';
import { Check } from 'lucide-react';
import { AppModal } from '../AppModal';
import { Button } from '../ui/Button';
import { DialogCancelButton } from '../ui/DialogParts';
import { notify } from '../ui/Toast';
import { cn } from '../../lib/utils';
import {
  MENU_COLOR_HEX,
  type InterfacePreferences,
  type MenuColor,
  type MenuLayout,
  type ThemePreference,
} from '../../theme/appearance';
import {
  MENU_COLOR_OPTIONS,
  MENU_LAYOUT_OPTIONS,
  PREFERENCES_TEXTS as T,
  THEME_OPTIONS,
  type ChoiceOption,
} from './profileTexts';
import { apiMessage } from './profilePhotoService';

export interface PreferencesDialogProps {
  open: boolean;
  /** Preferências atuais da conta. */
  preferences: InterfacePreferences;
  onClose: () => void;
  /** Grava só o que mudou (o shell troca o menu, o tema e a cor na hora). */
  onSave: (changes: Partial<InterfacePreferences>) => Promise<unknown>;
}

// ─── Grupo de opções (rádios nativos: setas trocam a opção, Tab sai do grupo) ─

interface ChoiceGroupProps<V extends string> {
  legend: string;
  value: V;
  options: ChoiceOption<V>[];
  onChange: (value: V) => void;
  preview?: (value: V) => React.ReactNode;
  className?: string;
  compact?: boolean;
}

function ChoiceGroup<V extends string>({ legend, value, options, onChange, preview, className, compact }: ChoiceGroupProps<V>) {
  const name = useId();
  return (
    <fieldset>
      <legend className="text-sm font-semibold text-slate-900">{legend}</legend>
      <div className={cn('mt-2 grid gap-2', className)}>
        {options.map((option) => {
          const id = `${name}-${option.value}`;
          const checked = option.value === value;
          return (
            <div key={option.value} className="relative">
              <input
                type="radio"
                id={id}
                name={name}
                value={option.value}
                checked={checked}
                onChange={() => onChange(option.value)}
                className="peer sr-only"
              />
              <label
                htmlFor={id}
                className={cn(
                  'flex h-full cursor-pointer gap-3 rounded-lg border p-3 transition-colors',
                  'peer-focus-visible:outline peer-focus-visible:outline-2 peer-focus-visible:outline-offset-2 peer-focus-visible:outline-ring',
                  compact ? 'items-center' : 'items-start',
                  checked ? 'border-primary bg-brand-50' : 'border-slate-200 bg-white hover:border-slate-300 hover:bg-slate-50',
                )}
              >
                {preview?.(option.value)}
                <span className="min-w-0 flex-1">
                  <span className="flex items-center gap-1.5 text-sm font-semibold text-slate-900">
                    {option.label}
                    {checked && <Check className="h-4 w-4 text-primary" aria-hidden="true" />}
                  </span>
                  {!compact && <span className="mt-0.5 block text-xs leading-snug text-slate-600">{option.description}</span>}
                </span>
              </label>
            </div>
          );
        })}
      </div>
    </fieldset>
  );
}

// ─── Miniaturas (cores fixas: mostram o resultado, independentemente do tema atual) ─

const LayoutPreview: React.FC<{ layout: MenuLayout; color: MenuColor }> = ({ layout, color }) => (
  <span aria-hidden="true" className="relative mt-0.5 h-11 w-16 flex-shrink-0 overflow-hidden rounded-md border border-slate-300 bg-[#f8fafc]">
    {layout === 'side' ? (
      <>
        <span className="absolute inset-y-0 left-0 w-4" style={{ background: MENU_COLOR_HEX[color] }} />
        <span className="absolute left-6 top-2 h-1.5 w-7 rounded-full bg-[#cbd5e1]" />
        <span className="absolute left-6 top-5 h-4 w-8 rounded-sm bg-[#ffffff] shadow-sm" />
      </>
    ) : (
      <>
        <span className="absolute inset-x-0 top-0 h-3" style={{ background: MENU_COLOR_HEX[color] }} />
        <span className="absolute left-2 top-[1.0833rem] h-1.5 w-8 rounded-full bg-[#cbd5e1]" />
        <span className="absolute left-2 right-2 top-7 h-2.5 rounded-sm bg-[#ffffff] shadow-sm" />
      </>
    )}
  </span>
);

const THEME_SWATCH: Record<Exclude<ThemePreference, 'system'>, { bg: string; card: string; line: string }> = {
  light: { bg: '#f8fafc', card: '#ffffff', line: '#cbd5e1' },
  dark: { bg: '#0b111d', card: '#141b29', line: '#404d63' },
};

const ThemeHalf: React.FC<{ mode: 'light' | 'dark'; className?: string }> = ({ mode, className }) => {
  const c = THEME_SWATCH[mode];
  return (
    <span className={cn('absolute inset-0', className)} style={{ background: c.bg }}>
      <span className="absolute left-2 top-2 h-1.5 w-7 rounded-full" style={{ background: c.line }} />
      <span className="absolute left-2 right-2 top-5 h-4 rounded-sm" style={{ background: c.card }} />
    </span>
  );
};

const ThemePreview: React.FC<{ theme: ThemePreference }> = ({ theme }) => (
  <span aria-hidden="true" className="relative mt-0.5 h-11 w-16 flex-shrink-0 overflow-hidden rounded-md border border-slate-300">
    {theme === 'system' ? (
      <>
        <ThemeHalf mode="light" />
        <ThemeHalf mode="dark" className="[clip-path:polygon(100%_0,100%_100%,0_100%)]" />
      </>
    ) : (
      <ThemeHalf mode={theme} />
    )}
  </span>
);

const ColorSwatch: React.FC<{ color: MenuColor }> = ({ color }) => (
  <span
    aria-hidden="true"
    className="relative inline-flex h-8 w-8 flex-shrink-0 items-center justify-center rounded-full ring-1 ring-black/10"
    style={{ background: MENU_COLOR_HEX[color] }}
  >
    <span className="h-2 w-2 rounded-full bg-sidebar-signal" />
  </span>
);

// ─── Janela ──────────────────────────────────────────────────────────────────

/**
 * Janela "Preferências", aberta pelo menu da conta: posição do menu (lateral,
 * padrão, ou no topo), tema (claro, escuro ou seguir o sistema) e cor do
 * menu. Salvar grava na conta só o que mudou, fecha e troca na hora; a recusa
 * mostra a mensagem da API e mantém a janela. Salvar sem mudança só fecha.
 */
export const PreferencesDialog: React.FC<PreferencesDialogProps> = ({ open, preferences, onClose, onSave }) => {
  const [chosen, setChosen] = useState<InterfacePreferences>(preferences);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // Cada abertura começa nas preferências atuais (ajuste do estado durante a renderização).
  const [wasOpen, setWasOpen] = useState(open);
  if (wasOpen !== open) {
    setWasOpen(open);
    if (open) {
      setChosen(preferences);
      setError(null);
    }
  }

  const changes = (Object.keys(chosen) as (keyof InterfacePreferences)[]).reduce<Partial<InterfacePreferences>>(
    (acc, key) => (chosen[key] !== preferences[key] ? { ...acc, [key]: chosen[key] } : acc),
    {},
  );

  const set = <K extends keyof InterfacePreferences>(key: K) => (value: InterfacePreferences[K]) =>
    setChosen((current) => ({ ...current, [key]: value }));

  const save = async () => {
    if (Object.keys(changes).length === 0) {
      onClose();
      return;
    }
    setSaving(true);
    setError(null);
    try {
      await onSave(changes);
      notify.success(T.saved);
      onClose();
    } catch (err) {
      setError(apiMessage(err, T.error));
    } finally {
      setSaving(false);
    }
  };

  return (
    <AppModal
      open={open}
      onClose={onClose}
      title={T.title}
      description={T.help}
      size="2xl"
      confirmOnClose={false}
      footer={(
        <>
          <DialogCancelButton>{T.cancel}</DialogCancelButton>
          <Button onClick={save} loading={saving} loadingText="Salvando...">{T.save}</Button>
        </>
      )}
    >
      <div className="space-y-6">
        <ChoiceGroup
          legend={T.menuLayout}
          value={chosen.menuLayout}
          options={MENU_LAYOUT_OPTIONS}
          onChange={set('menuLayout')}
          preview={(layout) => <LayoutPreview layout={layout} color={chosen.menuColor} />}
          className="sm:grid-cols-2"
        />
        <ChoiceGroup
          legend={T.theme}
          value={chosen.theme}
          options={THEME_OPTIONS}
          onChange={set('theme')}
          preview={(theme) => <ThemePreview theme={theme} />}
          className="sm:grid-cols-3"
        />
        <ChoiceGroup
          legend={T.menuColor}
          value={chosen.menuColor}
          options={MENU_COLOR_OPTIONS}
          onChange={set('menuColor')}
          preview={(color) => <ColorSwatch color={color} />}
          className="grid-cols-2 sm:grid-cols-4"
          compact
        />
        {error && (
          <p role="alert" className="rounded-lg border border-danger-border bg-danger-bg px-3 py-2 text-sm text-danger-fg">
            {error}
          </p>
        )}
      </div>
    </AppModal>
  );
};
