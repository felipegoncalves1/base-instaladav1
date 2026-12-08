import React, { useCallback, useEffect, useId, useState } from 'react';
import { useFormContext } from 'react-hook-form';
import { z } from 'zod';
import { Copy, KeyRound } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { ConfirmDialog } from '../components/ConfirmDialog';
import {
  Button, EmptyState, ErrorState, Form, FormErrorSummary, FormField, FormRootError, Input, PageHeader, Spinner, applyApiErrors, notify, useZodForm,
} from '../components/ui';
import { integracaoOeService, type ConfiguracaoIntegracaoOe, type CredenciaisIntegracaoOe } from '../services/solicitacoesOeService';
import { EstadoDiarioSecao } from '../components/integracaoOe/EstadoDiarioSecao';
import { useModulePermission } from '../components/baseInstalada/shared';
import { toApiError } from '../services/apiError';
import { formatDateTime } from '../utils/format';

// ─── Configurações › Integração com o OE (bloco B13, ABI-01) ──────────────────
// Configuração única para a aplicação (não por empresa), mantida só pelo
// administrador global: habilitação, chave de acesso e segredo de assinatura
// (gerados pela aplicação e mostrados uma vez) e o horário do estado diário.
// Bloco B15 (ABI-15): a seção "Estado diário" (histórico, "Executar agora" e a
// carga inicial) aparece também para quem tem integracoes consultar na empresa.

const schema = z.object({
  habilitada: z.boolean(),
  horario_estado_diario: z.string().trim().regex(/^([01]\d|2[0-3]):[0-5]\d$/, 'Informe o horário no formato HH:mm (00:00 a 23:59).'),
});

const Toggle: React.FC<{ name: 'habilitada'; label: string; description: string }> = ({ name, label, description }) => {
  const { register } = useFormContext();
  const id = useId().replace(/[^a-zA-Z0-9_-]/g, '');
  return (
    <div className="flex items-start gap-3 rounded-lg border border-slate-200 bg-slate-50 p-4">
      <input id={`oe-${id}`} type="checkbox" {...register(name)} aria-describedby={`oe-${id}-ajuda`} className="mt-0.5 h-5 w-5 shrink-0 cursor-pointer accent-primary" />
      <div className="min-w-0">
        <label htmlFor={`oe-${id}`} className="cursor-pointer text-sm font-medium text-slate-800">{label}</label>
        <p id={`oe-${id}-ajuda`} className="mt-0.5 text-xs text-slate-600">{description}</p>
      </div>
    </div>
  );
};

const Copiavel: React.FC<{ rotulo: string; valor: string }> = ({ rotulo, valor }) => {
  const copiar = async () => {
    try {
      await navigator.clipboard.writeText(valor);
      notify.success(`${rotulo} copiado.`);
    } catch {
      notify.error('Não foi possível copiar. Selecione o texto e copie manualmente.');
    }
  };
  return (
    <div>
      <p className="text-xs font-medium text-slate-700">{rotulo}</p>
      <div className="mt-1 flex items-center gap-2">
        <code className="min-w-0 flex-1 break-all rounded border border-slate-200 bg-white px-2 py-1.5 font-mono text-sm text-slate-900">{valor}</code>
        <Button type="button" variant="secondary" size="sm" leftIcon={<Copy className="h-4 w-4" aria-hidden="true" />} onClick={() => void copiar()}
          aria-label={`Copiar ${rotulo.toLowerCase()}`}>
          Copiar
        </Button>
      </div>
    </div>
  );
};

export const IntegracaoOeTab: React.FC = () => {
  const { isGlobalAdmin } = useAuth();
  const integracoes = useModulePermission('integracoes');
  const veEstadoDiario = isGlobalAdmin || integracoes.canRead;
  const form = useZodForm(schema, { defaultValues: { habilitada: false, horario_estado_diario: '02:00' } });
  const [config, setConfig] = useState<ConfiguracaoIntegracaoOe | null>(null);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [credenciais, setCredenciais] = useState<CredenciaisIntegracaoOe | null>(null);
  const [confirmarGeracao, setConfirmarGeracao] = useState(false);
  const [gerando, setGerando] = useState(false);

  const aplicar = useCallback((c: ConfiguracaoIntegracaoOe) => {
    setConfig(c);
    form.reset({ habilitada: c.habilitada, horario_estado_diario: c.horario_estado_diario });
  }, [form]);

  const load = useCallback(async () => {
    if (!isGlobalAdmin) { setLoading(false); return; }
    setLoading(true);
    setLoadError(null);
    try {
      const res = await integracaoOeService.getConfiguracao();
      if (res.data?.data) aplicar(res.data.data);
    } catch (err) {
      setLoadError(toApiError(err, 'Verifique sua conexão e tente novamente.').message);
    } finally {
      setLoading(false);
    }
  }, [isGlobalAdmin, aplicar]);

  useEffect(() => { void load(); }, [load]);

  const onSubmit = async (v: z.output<typeof schema>) => {
    try {
      const res = await integracaoOeService.gravarConfiguracao(v);
      const gravacao = res.data?.data;
      if (gravacao) {
        aplicar(gravacao.configuracao);
        if (gravacao.credenciais) setCredenciais(gravacao.credenciais);
      }
      notify.success(res.data?.message ?? 'Configuração da integração com o OE gravada.');
    } catch (err) {
      applyApiErrors(form, err, 'Não foi possível gravar a configuração da integração com o OE.');
    }
  };

  const gerar = async () => {
    setGerando(true);
    try {
      const res = await integracaoOeService.gerarCredenciais();
      const gravacao = res.data?.data;
      if (gravacao) {
        aplicar(gravacao.configuracao);
        setCredenciais(gravacao.credenciais);
      }
      setConfirmarGeracao(false);
    } catch (err) {
      notify.error(toApiError(err, 'Não foi possível gerar a chave e o segredo.').message);
    } finally {
      setGerando(false);
    }
  };

  const header = (
    <PageHeader
      title="Integração com o OE"
      description="Configuração única para a aplicação (vale para todas as empresas), mantida só pelo administrador global."
    />
  );

  if (!isGlobalAdmin) {
    return (
      <div className="space-y-6">
        {header}
        <div className="rounded-xl border border-slate-200 bg-white">
          <EmptyState title="Acesso restrito ao administrador global." description="A configuração da integração com o OE não depende da permissão de uma empresa." />
        </div>
        {veEstadoDiario && <EstadoDiarioSecao podeAlterar={integracoes.canUpdate} />}
      </div>
    );
  }

  return (
    <div className="space-y-6">
      {header}

      {loadError ? (
        <div className="rounded-xl border border-slate-200 bg-white p-6">
          <ErrorState title="Não foi possível carregar a configuração da integração com o OE." description={loadError} onRetry={() => void load()} retrying={loading} />
        </div>
      ) : loading ? (
        <div className="flex items-center gap-2 rounded-xl border border-slate-200 bg-white p-6 text-sm text-slate-600" role="status">
          <Spinner /> Carregando a configuração...
        </div>
      ) : (
        <>
          {credenciais && (
            <section aria-labelledby="oe-credenciais" className="space-y-3 rounded-xl border border-amber-300 bg-amber-50 p-5" role="alert">
              <h2 id="oe-credenciais" className="flex items-center gap-2 text-base font-semibold text-amber-900">
                <KeyRound className="h-4 w-4" aria-hidden="true" /> Chave de acesso e segredo de assinatura gerados
              </h2>
              <p className="text-sm text-amber-900">Copie agora e entregue ao middleware: eles não aparecem de novo. Gerar outros invalida estes.</p>
              <Copiavel rotulo="Chave de acesso" valor={credenciais.chave_acesso} />
              <Copiavel rotulo="Segredo de assinatura" valor={credenciais.segredo_assinatura} />
              <div className="flex justify-end">
                <Button type="button" variant="secondary" onClick={() => setCredenciais(null)}>Já copiei</Button>
              </div>
            </section>
          )}

          <section className="rounded-xl border border-slate-200 bg-white p-6">
            <Form form={form} onSubmit={onSubmit} className="space-y-5">
              <FormErrorSummary />
              <FormRootError />
              <Toggle
                name="habilitada"
                label="Integração com o OE habilitada"
                description="Com a integração desabilitada, a rota de entrada recusa as Solicitações de Conciliação e a rotina do estado diário não roda. Na primeira habilitação, a aplicação gera a chave e o segredo."
              />
              <FormField name="horario_estado_diario" label="Horário do estado diário" required description="Hora e minuto (HH:mm) da rotina do estado diário. Padrão: 02:00.">
                {f => <Input {...f} inputMode="numeric" placeholder="02:00" className="max-w-[8rem]" />}
              </FormField>
              <div className="flex justify-end">
                <Button type="submit" loading={form.formState.isSubmitting} loadingText="Salvando...">Salvar configuração</Button>
              </div>
            </Form>
          </section>

          <section aria-labelledby="oe-credencial" className="space-y-3 rounded-xl border border-slate-200 bg-white p-6">
            <h2 id="oe-credencial" className="text-base font-semibold text-slate-900">Credencial do OE</h2>
            <p className="text-sm text-slate-700">
              {config?.credenciais_geradas
                ? `Chave de acesso e segredo de assinatura gerados${config.credenciais_geradas_em ? ` em ${formatDateTime(config.credenciais_geradas_em)}` : ''}. Os valores não são mostrados de novo.`
                : 'A chave de acesso e o segredo de assinatura ainda não foram gerados: eles são gerados na habilitação.'}
            </p>
            <p className="text-xs text-slate-600">
              A rota de entrada <code className="font-mono">POST /api/v1/integracoes/oe/solicitacoes</code> aceita só chamadas com a chave
              (<code className="font-mono">x-oe-access-key</code>), o carimbo de tempo de até 5 minutos (<code className="font-mono">x-oe-timestamp</code>) e a
              assinatura do corpo (<code className="font-mono">x-oe-signature</code>).
            </p>
            <Button type="button" variant="secondary" onClick={() => setConfirmarGeracao(true)}>Gerar nova chave e segredo</Button>
          </section>

          {veEstadoDiario && <EstadoDiarioSecao podeAlterar />}
        </>
      )}

      <ConfirmDialog
        open={confirmarGeracao}
        title="Gerar nova chave e segredo"
        message="A chave de acesso e o segredo de assinatura atuais deixam de valer."
        description="O middleware precisa receber os novos valores para continuar enviando as Solicitações de Conciliação."
        confirmLabel="Gerar nova chave e segredo"
        variant="destructive"
        loading={gerando}
        onConfirm={gerar}
        onCancel={() => setConfirmarGeracao(false)}
      />
    </div>
  );
};

export default IntegracaoOeTab;
