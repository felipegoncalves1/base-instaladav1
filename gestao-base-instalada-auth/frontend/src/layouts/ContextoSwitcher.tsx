import React, { useEffect, useState } from 'react';
import { Building2, ChevronDown, Eye } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { AppModal } from '../components/AppModal';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { SearchableSelect } from '../components/SearchableSelect';
import { Button } from '../components/ui/Button';
import { Field, FormAlert } from '../components/ui/Field';
import { notify } from '../components/ui/Toast';
import { hasUnsavedChanges } from '../hooks/useUnsavedChangesGuard';
import { contextoService, ordenarPorCodigo, TODOS_OS_PROJETOS, type EmpresaContexto, type ProjetoContexto } from '../services/contextoService';
import { toApiError } from '../services/apiError';
import { cn } from '../lib/utils';

/** Valor da opção "Todos os Projetos" na caixa "Projeto". */
const TODOS = '';

/** Textos da troca do contexto (CTX-04). */
export const CONTEXTO_TEXTS = {
  trocar: 'Trocar empresa ou Projeto',
  somenteConsulta: 'Somente consulta',
  naoSalvasTitulo: 'Alterações não salvas',
  naoSalvasMensagem: 'Há alterações não salvas nesta tela. Ao trocar a empresa ou o Projeto, elas serão perdidas.',
  descartar: 'Descartar e trocar',
  voltar: 'Voltar',
} as const;

/** Recarrega a tela atual no novo contexto, sem os parâmetros do endereço do contexto anterior (CTX-04). */
export function recarregarNoNovoContexto(): void {
  window.location.assign(window.location.pathname);
}

interface ContextoSwitcherProps {
  /** Abre a janela por fora (item "Trocar empresa ou Projeto" do menu da conta). */
  open?: boolean;
  onOpenChange?: (open: boolean) => void;
  /** Recarga da tela depois da troca (padrão: recarrega a página sem os parâmetros). */
  onChanged?: () => void;
  className?: string;
}

/**
 * Bloco do contexto no cabeçalho (CTX-04): mostra o tempo todo a empresa ("CÓDIGO - Nome"), o Projeto ativo ou "Todos os Projetos" e, na empresa
 * só de consulta do administrador global, "Somente consulta". O clique abre "Trocar empresa ou Projeto": as caixas "Empresa" (CTX-01) e "Projeto"
 * (CTX-03) — ao mudar a empresa, o Projeto volta a "Todos os Projetos". Com alteração não salva na tela, pede "Descartar e trocar" ou "Voltar".
 * O mesmo contexto não faz nada; a troca descarta os filtros guardados do contexto anterior e recarrega a tela. Substitui o menu "BU: nome".
 */
export const ContextoSwitcher: React.FC<ContextoSwitcherProps> = ({ open: controlledOpen, onOpenChange, onChanged = recarregarNoNovoContexto, className }) => {
  const { activeBU, activeProject, somenteConsulta, setContext } = useAuth();
  const [internalOpen, setInternalOpen] = useState(false);
  const open = controlledOpen ?? internalOpen;
  const setOpen = (value: boolean) => {
    if (onOpenChange) onOpenChange(value);
    else setInternalOpen(value);
  };

  const [empresas, setEmpresas] = useState<EmpresaContexto[]>([]);
  const [projetos, setProjetos] = useState<ProjetoContexto[]>([]);
  const [empresa, setEmpresa] = useState('');
  const [projeto, setProjeto] = useState(TODOS);
  const [carregandoEmpresas, setCarregandoEmpresas] = useState(false);
  const [carregandoProjetos, setCarregandoProjetos] = useState(false);
  const [erro, setErro] = useState<string | null>(null);
  const [salvando, setSalvando] = useState(false);
  const [confirmarDescarte, setConfirmarDescarte] = useState(false);

  // Abre a janela com o contexto atual.
  useEffect(() => {
    if (!open) return;
    setErro(null);
    setEmpresa(activeBU ? String(activeBU.business_unit_id) : '');
    setProjeto(activeProject ? String(activeProject.id) : TODOS);
    setCarregandoEmpresas(true);
    contextoService.empresas()
      .then(lista => setEmpresas(ordenarPorCodigo(lista)))
      .catch(err => setErro(toApiError(err, 'Não foi possível carregar as empresas disponíveis.').message))
      .finally(() => setCarregandoEmpresas(false));
  }, [open]);

  // Projetos da empresa escolhida na janela.
  useEffect(() => {
    if (!open || !empresa) {
      setProjetos([]);
      return;
    }
    let ativo = true;
    setCarregandoProjetos(true);
    contextoService.projetos(Number(empresa))
      .then(lista => { if (ativo) setProjetos(ordenarPorCodigo(lista)); })
      .catch(err => { if (ativo) setErro(toApiError(err, 'Não foi possível carregar os projetos disponíveis.').message); })
      .finally(() => { if (ativo) setCarregandoProjetos(false); });
    return () => { ativo = false; };
  }, [open, empresa]);

  const trocarEmpresa = (valor: string) => {
    setEmpresa(valor);
    setProjeto(TODOS); // ao mudar a empresa, o Projeto volta a "Todos os Projetos"
  };

  const aplicar = async () => {
    if (!empresa) {
      setErro('Selecione a empresa.');
      return;
    }
    setSalvando(true);
    setErro(null);
    try {
      const mudou = await setContext(Number(empresa), projeto ? Number(projeto) : null);
      setOpen(false);
      if (mudou) onChanged();
    } catch (err) {
      const apiError = toApiError(err, 'Não foi possível trocar o contexto.');
      setErro(apiError.message);
      notify.error(apiError.message);
    } finally {
      setSalvando(false);
    }
  };

  const confirmar = () => {
    const mesmo = activeBU?.business_unit_id === Number(empresa) && (activeProject?.id ?? null) === (projeto ? Number(projeto) : null);
    if (mesmo) {
      setOpen(false); // o mesmo contexto não faz nada
      return;
    }
    if (hasUnsavedChanges()) {
      setConfirmarDescarte(true);
      return;
    }
    void aplicar();
  };

  const empresaLabel = activeBU ? `${activeBU.business_unit_code} - ${activeBU.business_unit_name}` : 'Nenhuma empresa';
  const projetoLabel = activeProject ? `${activeProject.codigo} - ${activeProject.nome}` : TODOS_OS_PROJETOS;

  return (
    <>
      <button
        type="button"
        onClick={() => setOpen(true)}
        aria-label={`Contexto: ${empresaLabel}, ${projetoLabel}${somenteConsulta ? `, ${CONTEXTO_TEXTS.somenteConsulta}` : ''}. ${CONTEXTO_TEXTS.trocar}`}
        className={cn(
          'flex h-10 min-w-0 max-w-[14rem] items-center gap-2 rounded-lg border border-slate-300 bg-white px-2.5 text-left text-sm text-slate-800 transition-colors hover:bg-slate-50 sm:max-w-[22rem] sm:px-3',
          className,
        )}
      >
        <Building2 className="h-4 w-4 shrink-0 text-slate-500" aria-hidden="true" />
        <span className="min-w-0 flex-1 leading-tight">
          <span className="block truncate font-semibold">{empresaLabel}</span>
          <span className="block truncate text-xs text-slate-600">{projetoLabel}</span>
        </span>
        {somenteConsulta && (
          <span className="hidden shrink-0 items-center gap-1 rounded-full border border-warning-border bg-warning-bg px-2 py-0.5 text-xs font-semibold text-warning-fg sm:inline-flex">
            <Eye className="h-3 w-3" aria-hidden="true" />
            {CONTEXTO_TEXTS.somenteConsulta}
          </span>
        )}
        <ChevronDown className="h-4 w-4 shrink-0 text-slate-500" aria-hidden="true" />
      </button>

      <AppModal
        open={open}
        onClose={() => setOpen(false)}
        title={CONTEXTO_TEXTS.trocar}
        description="O contexto vale para todas as telas desta sessão."
        size="xl"
        footer={(
          <>
            <Button variant="secondary" onClick={() => setOpen(false)} disabled={salvando}>Cancelar</Button>
            <Button onClick={confirmar} loading={salvando} loadingText="Trocando...">Trocar</Button>
          </>
        )}
      >
        {/* As listas abrem por portal (fora da rolagem do modal), com a largura do campo; a escolha é obrigatória (sem a linha "nenhum"). */}
        <div className="space-y-5">
          {erro && <FormAlert>{erro}</FormAlert>}
          <Field label="Empresa" required>
            <SearchableSelect
              options={empresas.map(e => ({ value: String(e.id), label: e.label }))}
              value={empresa}
              onChange={trocarEmpresa}
              placeholder="Selecione a empresa"
              searchPlaceholder="Pesquisar por código ou nome"
              noResultsText="Nenhuma empresa encontrada"
              loading={carregandoEmpresas}
              clearable={false}
              portal
            />
          </Field>
          <Field label="Projeto" description="Sem Projeto escolhido, as telas mostram os Projetos da sua abrangência.">
            <SearchableSelect
              options={[{ value: TODOS, label: TODOS_OS_PROJETOS }, ...projetos.map(p => ({ value: String(p.id), label: p.label }))]}
              value={projeto}
              onChange={valor => setProjeto(valor)}
              placeholder={TODOS_OS_PROJETOS}
              searchPlaceholder="Pesquisar por código ou nome"
              noResultsText="Nenhum projeto encontrado"
              loading={carregandoProjetos}
              disabled={!empresa}
              clearable={false}
              portal
            />
          </Field>
        </div>
      </AppModal>

      <ConfirmDialog
        open={confirmarDescarte}
        variant="warning"
        title={CONTEXTO_TEXTS.naoSalvasTitulo}
        message={CONTEXTO_TEXTS.naoSalvasMensagem}
        confirmLabel={CONTEXTO_TEXTS.descartar}
        cancelLabel={CONTEXTO_TEXTS.voltar}
        onCancel={() => setConfirmarDescarte(false)}
        onConfirm={() => {
          setConfirmarDescarte(false);
          void aplicar();
        }}
      />
    </>
  );
};
