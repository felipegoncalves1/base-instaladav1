import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { Link, useParams, useSearchParams } from 'react-router-dom';
import { CheckCircle2, ExternalLink, FileText, MessageSquareWarning, RefreshCw, TriangleAlert, XCircle } from 'lucide-react';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { apiErrorMessage, openDanfe, useModulePermission } from '../components/baseInstalada/shared';
import { Badge, Button, EmptyState, ErrorState, Field, FormAlert, Input, PageHeader, Select, Textarea, buttonVariants, notify } from '../components/ui';
import { baseInstaladaService } from '../services/baseInstaladaService';
import {
  solicitacoesOeService,
  type AnaliseSolicitacaoOe, type BlocoComparacaoOe, type CadastroPreviaOe, type CicloEnvolvidoOe, type DependenciaOe,
} from '../services/solicitacoesOeService';
import type { StatusTone } from '../utils/statusRegistry';
import { formatDateTime, toDateInputValue } from '../utils/format';

// ─── Análise da Solicitação de Conciliação (bloco B14 — ABI-03; a decisão é da ABI-04) ──
// O que está na Base Instalada e o que o OE propõe, lado a lado, com as verificações (as mesmas da confirmação, recalculadas
// ao abrir e no "Verificar de novo"), a prévia dos cadastros que a confirmação cria, as dependências, as alterações desde a
// abertura, os documentos, as versões e o histórico. Confirmar fica desabilitado enquanto houver verificação que impede.
// A análise segue a abrangência do usuário, não o Projeto ativo.

const SITUACAO_TONE: Record<string, StatusTone> = {
  AGUARDANDO_ANALISE: 'info', EM_REANALISE: 'warning', AGUARDANDO_CORRECAO_OE: 'neutral', CONFIRMADA: 'success', RECUSADA: 'danger',
  CONFLITO_VERSAO: 'danger',
};

const CAMPO_TONE: Record<string, StatusTone> = { MUDA: 'info', IGUAL: 'neutral', DIVERGENTE: 'warning' };

const CADASTRO_TONE: Record<string, StatusTone> = { EXISTE: 'neutral', CRIAR: 'info', INSUFICIENTE: 'danger' };
const CADASTRO_LABEL: Record<string, string> = { EXISTE: 'Já existe na Base Instalada', CRIAR: 'Será criado na confirmação', INSUFICIENTE: 'Dados insuficientes' };

/** O efeito da confirmação na Base Instalada, por tipo (o resumo do diálogo — ABI-04). */
const EFEITO: Record<string, string> = {
  INCLUSAO_CICLO: 'Cria os cadastros que faltam, o Ativo (se não houver um com o número de série) e o ciclo no status proposto.',
  MUDANCA_STATUS: 'Faz a passagem de status do ciclo com a data efetiva, pela máquina de estados da Base Instalada.',
  DEVOLUCAO: 'Faz a passagem para Em processo de devolução ou Devolvido (com a NF de devolução e o XML).',
  ENCERRAMENTO: 'Passa o ciclo a Encerrado, com a data e o motivo.',
  CANCELAMENTO: 'Passa o ciclo a Cancelado. No ciclo novo de uma troca técnica, o substituído volta a Ativo na mesma operação.',
  TROCA_TECNICA: 'Cria o ciclo da máquina nova e passa o substituído a Em processo de devolução (motivo "Troca técnica").',
  RETIRADA_COBRANCA: 'Nenhum dado do ciclo muda (a Base Instalada não guarda cobrança); a decisão é registrada e a resposta vai ao OE.',
  CORRECAO_DADOS: 'Grava os campos corrigidos no ciclo (e o número de série no Ativo).',
  MUDANCA_VINCULO: 'Troca a loja, o Projeto ou o Contrato no próprio ciclo, com o Vínculo de Cliente conferido na data efetiva.',
  // Bloco B15 (ABI-06): as movimentações, pelas operações da Troca de Endereço e da mudança de Contrato ou Projeto.
  TROCA_ENDERECO: 'Executa a Troca de Endereço: o ciclo de origem passa a Em movimentação e nasce o ciclo de destino na loja nova, ligado à origem.',
  DESISTENCIA_TROCA_ENDERECO: 'Resolve a desistência da Troca de Endereço relacionada.',
};

const linkDoCiclo = (codigo: string | null) => (codigo ? `/base-instalada/geral?busca=${encodeURIComponent(codigo)}` : null);

const Secao: React.FC<{ id: string; titulo: string; children: React.ReactNode; acoes?: React.ReactNode }> = ({ id, titulo, children, acoes }) => (
  <section aria-labelledby={id} className="space-y-3 rounded-xl border border-slate-200 bg-white p-4">
    <div className="flex flex-wrap items-center gap-2">
      <h2 id={id} className="text-base font-semibold text-slate-900">{titulo}</h2>
      {acoes && <div className="ml-auto flex flex-wrap gap-2">{acoes}</div>}
    </div>
    {children}
  </section>
);

const Dado: React.FC<{ rotulo: string; children: React.ReactNode }> = ({ rotulo, children }) => (
  <div>
    <dt className="text-xs font-medium text-slate-600">{rotulo}</dt>
    <dd className="text-sm text-slate-900">{children}</dd>
  </div>
);

const CicloLink: React.FC<{ c: CicloEnvolvidoOe }> = ({ c }) => {
  const to = linkDoCiclo(c.ciclo_codigo);
  return (
    <span>
      <span className="text-slate-600">{c.papel_rotulo}: </span>
      {to ? <Link to={to} className="font-mono text-primary underline-offset-2 hover:underline">{c.ciclo_codigo}</Link>
        : <span className="text-slate-700">{c.existe ? '—' : c.id ? `ciclo ${c.id} (não encontrado)` : 'será criado'}</span>}
      {c.status_rotulo && <span className="text-slate-600"> · {c.status_rotulo}</span>}
      {c.id_ciclo_oe && <span className="text-xs text-slate-600"> · OE {c.id_ciclo_oe}</span>}
    </span>
  );
};

const Comparacao: React.FC<{ blocos: BlocoComparacaoOe[] }> = ({ blocos }) => {
  const [soDiferencas, setSoDiferencas] = useState(false);
  return (
    <Secao id="analise-comparacao" titulo="Comparação" acoes={
      <label className="flex items-center gap-2 text-sm text-slate-800">
        <input type="checkbox" className="h-4 w-4" checked={soDiferencas} onChange={e => setSoDiferencas(e.target.checked)} />
        Só o que muda ou diverge
      </label>}>
      {blocos.map(b => {
        const linhas = soDiferencas ? b.linhas.filter(l => l.situacao !== 'IGUAL') : b.linhas;
        return (
          <div key={b.chave} className="space-y-1">
            <h3 className="text-sm font-semibold text-slate-800">
              {b.titulo}{b.ciclo_codigo && <span className="ml-2 font-mono text-slate-600">{b.ciclo_codigo}</span>}
            </h3>
            <div className="overflow-x-auto">
              <table className="w-full text-sm">
                <caption className="sr-only">Comparação — {b.titulo}</caption>
                <thead>
                  <tr className="border-b border-slate-200 text-left text-xs text-slate-600">
                    <th scope="col" className="py-1 pr-3">Campo</th>
                    <th scope="col" className="py-1 pr-3">Antes, no OE</th>
                    <th scope="col" className="py-1 pr-3">Atual na Base Instalada</th>
                    <th scope="col" className="py-1 pr-3">Proposto pelo OE</th>
                    <th scope="col" className="py-1">Situação</th>
                  </tr>
                </thead>
                <tbody>
                  {linhas.map(l => (
                    <tr key={l.campo} className={`border-b border-slate-100 ${l.situacao === 'IGUAL' ? '' : 'bg-amber-50/60'}`}>
                      <th scope="row" className="py-1 pr-3 text-left font-medium text-slate-800">{l.rotulo}</th>
                      <td className="py-1 pr-3">{l.antes_oe ?? '—'}</td>
                      <td className="py-1 pr-3">{l.atual ?? '—'}</td>
                      <td className="py-1 pr-3">{l.proposto ?? '—'}</td>
                      <td className="py-1"><Badge tone={CAMPO_TONE[l.situacao] ?? 'neutral'}>{l.situacao_rotulo}</Badge></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            {linhas.length === 0 && <p className="text-sm text-slate-600">Nada muda neste bloco.</p>}
          </div>
        );
      })}
    </Secao>
  );
};

const Previa: React.FC<{ cadastros: CadastroPreviaOe[]; tiposAtivo: { id: number; nome: string }[]; tipoAtivoId: number | null;
  onTipoAtivo: (id: number | null) => void }> = ({ cadastros, tiposAtivo, tipoAtivoId, onTipoAtivo }) => (
  <Secao id="analise-cadastros" titulo="Prévia dos cadastros">
    <p className="text-sm text-slate-600">A Base Instalada é a dona dos cadastros: o que falta é criado na confirmação com os dados do OE; o que existe não muda.</p>
    <ul className="space-y-2">
      {cadastros.map(c => (
        <li key={`${c.cadastro}-${c.valor}`} className="rounded-lg border border-slate-200 p-3">
          <div className="flex flex-wrap items-center gap-2">
            <span className="font-medium text-slate-900">{c.rotulo} {c.valor}</span>
            <Badge tone={CADASTRO_TONE[c.situacao] ?? 'neutral'}>{CADASTRO_LABEL[c.situacao] ?? c.situacao}</Badge>
            {c.link && (
              <Link to={c.link} className="ml-auto inline-flex items-center gap-1 text-sm text-primary underline-offset-2 hover:underline">
                {c.situacao === 'INSUFICIENTE' ? 'Completar o cadastro' : 'Abrir o cadastro'} <ExternalLink className="h-3.5 w-3.5" aria-hidden="true" />
              </Link>
            )}
          </div>
          {c.dados.length > 0 && (
            <dl className="mt-2 grid grid-cols-1 gap-2 sm:grid-cols-3">
              {c.dados.map(d => <Dado key={d.rotulo} rotulo={d.rotulo}>{d.valor ?? '—'}</Dado>)}
            </dl>
          )}
          {c.motivos.length > 0 && <ul className="mt-2 list-disc pl-5 text-sm text-danger">{c.motivos.map(m => <li key={m}>{m}</li>)}</ul>}
          {c.diferencas.length > 0 && (
            <ul className="mt-2 text-sm text-slate-700">
              {c.diferencas.map(d => (
                <li key={d.rotulo}>{d.rotulo}: na Base Instalada “{d.na_base_instalada ?? '—'}”; recebido do OE “{d.recebido ?? '—'}” (só informação)</li>
              ))}
            </ul>
          )}
          {c.cadastro === 'MODELO' && c.situacao !== 'EXISTE' && tiposAtivo.length > 0 && (
            <div className="mt-2 max-w-sm">
              <Field label="Tipo de Ativo do Modelo" description="O OE não envia o Tipo de Ativo: escolha entre os da empresa.">
                <Select value={tipoAtivoId ? String(tipoAtivoId) : ''} placeholder="Escolha o Tipo de Ativo"
                  onChange={e => onTipoAtivo(e.target.value ? Number(e.target.value) : null)}
                  options={tiposAtivo.map(t => ({ value: String(t.id), label: t.nome }))} />
              </Field>
            </div>
          )}
        </li>
      ))}
    </ul>
  </Secao>
);

const ListaDependencias: React.FC<{ titulo: string; itens: DependenciaOe[] }> = ({ titulo, itens }) => (
  <div>
    <h3 className="text-sm font-semibold text-slate-800">{titulo}</h3>
    {itens.length === 0 ? <p className="text-sm text-slate-600">Nenhuma.</p> : (
      <ul className="text-sm">
        {itens.map(d => (
          <li key={d.numero_solicitacao}>
            {d.id ? <Link to={`/solicitacoes-oe/${d.id}`} className="font-mono text-primary underline-offset-2 hover:underline">nº {d.numero_solicitacao}</Link>
              : <span className="font-mono">nº {d.numero_solicitacao}</span>}
            {' — '}{d.recebida ? `${d.tipo_rotulo} · ${d.situacao_rotulo}${d.decidida_em ? ` em ${formatDateTime(d.decidida_em)}` : ''}` : 'ainda não recebida'}
          </li>
        ))}
      </ul>
    )}
  </div>
);

export const SolicitacaoOeAnalise: React.FC = () => {
  const { id: idParam } = useParams();
  const id = Number(idParam);
  const [searchParams, setSearchParams] = useSearchParams();
  const versaoPedida = searchParams.get('versao') ? Number(searchParams.get('versao')) : undefined;
  const podeLer = useModulePermission('solicitacoes_oe').canRead;
  const [analise, setAnalise] = useState<AnaliseSolicitacaoOe | null>(null);
  const [loading, setLoading] = useState(true);
  const [erro, setErro] = useState<string | null>(null);
  const [tipoAtivoId, setTipoAtivoId] = useState<number | null>(null);
  const [dialogo, setDialogo] = useState<'confirmar' | 'recusar' | 'regularizar' | 'devolucao' | 'correcao' | null>(null);

  const carregar = useCallback(async () => {
    if (!podeLer) return;
    if (!Number.isFinite(id) || id <= 0) {
      setErro('Solicitação não encontrada.');
      setLoading(false);
      return;
    }
    setLoading(true);
    setErro(null);
    try {
      const res = await solicitacoesOeService.analise(id, { versao: versaoPedida, tipo_ativo_id: tipoAtivoId ?? undefined });
      setAnalise(res.data.data);
    } catch (err) {
      setErro(apiErrorMessage(err, 'Não foi possível carregar a análise.'));
    } finally {
      setLoading(false);
    }
  }, [podeLer, id, versaoPedida, tipoAtivoId]);

  useEffect(() => { void carregar(); }, [carregar]);

  const impedem = useMemo(() => analise?.verificacoes.filter(v => v.resultado === 'IMPEDE') ?? [], [analise]);
  const alertas = useMemo(() => analise?.verificacoes.filter(v => v.resultado === 'ALERTA') ?? [], [analise]);
  // "Ir para o ciclo": o primeiro ciclo da aplicação envolvido (na troca técnica e nas movimentações, o de origem vem antes).
  const cicloPrincipal = analise?.ciclos.find(c => c.ciclo_codigo)?.ciclo_codigo ?? null;

  const header = (
    <PageHeader
      title={analise ? `Solicitação do OE nº ${analise.numero_solicitacao}` : 'Solicitação do OE'}
      description="Análise da Solicitação de Conciliação: o que está na Base Instalada e o que o OE propõe."
      back={{ to: '/solicitacoes-oe', label: 'Voltar para Solicitações do OE' }}
      actions={analise && (
        <>
          {cicloPrincipal && (
            <Link to={linkDoCiclo(cicloPrincipal)!} className={buttonVariants({ variant: 'secondary' })}>Ir para o ciclo</Link>
          )}
          <Button variant="secondary" leftIcon={<RefreshCw className="h-4 w-4" aria-hidden="true" />} onClick={() => void carregar()} loading={loading}>
            Verificar de novo
          </Button>
          {analise.acoes.pode_decidir && (
            <>
              {analise.acoes.pode_pedir_correcao && (
                <Button variant="secondary" leftIcon={<MessageSquareWarning className="h-4 w-4" aria-hidden="true" />} onClick={() => setDialogo('correcao')}>
                  Pedir correção ao OE
                </Button>
              )}
              <Button variant="secondary" leftIcon={<XCircle className="h-4 w-4" aria-hidden="true" />} onClick={() => setDialogo('recusar')}>Recusar</Button>
              <Button leftIcon={<CheckCircle2 className="h-4 w-4" aria-hidden="true" />} disabled={!analise.pode_confirmar} onClick={() => setDialogo('confirmar')}>
                Confirmar
              </Button>
            </>
          )}
          {analise.acoes.pode_regularizar && <Button onClick={() => setDialogo('regularizar')}>Registrar regularização</Button>}
          {analise.acoes.ciclo_para_iniciar_devolucao && <Button variant="secondary" onClick={() => setDialogo('devolucao')}>Iniciar devolução deste ciclo</Button>}
        </>
      )}
    />
  );

  if (!podeLer) {
    return <div className="space-y-6">{header}<EmptyState title="Sem acesso" description="Você não tem permissão para consultar as Solicitações do OE." /></div>;
  }
  if (erro && !analise) {
    return <div className="space-y-6">{header}<ErrorState title="Não foi possível carregar a análise." description={erro} onRetry={() => void carregar()} retrying={loading} /></div>;
  }
  if (!analise) return <div className="space-y-6">{header}<p className="text-sm text-slate-600" aria-live="polite">Carregando a análise…</p></div>;

  const a = analise;
  const fechar = () => setDialogo(null);
  const decidido = () => { fechar(); setSearchParams({}); void carregar(); };

  return (
    <div className="space-y-4">
      {header}

      {a.versao !== a.versao_vigente && (
        <div role="status" className="flex flex-wrap items-center gap-2 rounded-lg border border-amber-200 bg-amber-50 px-3 py-2 text-sm text-amber-900">
          <TriangleAlert className="h-4 w-4" aria-hidden="true" />
          Você está vendo a versão {a.versao}, só para leitura. A versão vigente é a {a.versao_vigente}.
          <button type="button" className="font-medium text-primary underline-offset-2 hover:underline" onClick={() => setSearchParams({})}>
            Abrir a versão {a.versao_vigente}
          </button>
        </div>
      )}

      {/* Cabeçalho */}
      <section aria-label="Cabeçalho da solicitação" className="rounded-xl border border-slate-200 bg-white p-4">
        <div className="mb-3 flex flex-wrap items-center gap-2">
          <span className="font-mono text-sm">nº {a.numero_solicitacao} · v{a.versao}</span>
          <Badge tone="neutral">{a.tipo_rotulo}</Badge>
          <Badge tone={SITUACAO_TONE[a.situacao] ?? 'neutral'}>{a.situacao_rotulo}</Badge>
          {a.indicadores.map(i => (
            <Badge key={i.codigo} tone={i.codigo === 'ATRASADA' || i.codigo === 'FALHA_ENTREGA' ? 'danger' : i.codigo === 'NOVA_VERSAO_APOS_CORRECAO' ? 'info' : 'warning'}>
              {i.rotulo}
            </Badge>
          ))}
        </div>
        <dl className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
          <Dado rotulo="Aberta em">{formatDateTime(a.aberta_em)} · {a.idade_dias} {a.idade_dias === 1 ? 'dia' : 'dias'}</Dado>
          <Dado rotulo="Responsável no OE">{a.responsavel_oe_nome} ({a.responsavel_oe_login})</Dado>
          <Dado rotulo="Justificativa do OE">{a.justificativa ?? '—'}</Dado>
          <Dado rotulo="Projeto / Contrato">{a.projeto?.codigo ?? '—'}{a.contrato?.codigo ? ` / ${a.contrato.codigo}` : ''}</Dado>
          <Dado rotulo="Loja">{[a.loja?.codigo, a.loja?.nome].filter(Boolean).join(' — ') || '—'}</Dado>
          <Dado rotulo="Ativo">
            {a.ativo?.id ? <Link to={`/ativos/${a.ativo.id}/dossie`} className="font-mono text-primary underline-offset-2 hover:underline">{a.ativo.codigo}</Link>
              : <span className="font-mono">{a.ativo?.codigo ?? '—'}</span>}
          </Dado>
          <Dado rotulo="Ciclos envolvidos">
            <span className="flex flex-col">{a.ciclos.map(c => <CicloLink key={c.papel} c={c} />)}</span>
          </Dado>
          <Dado rotulo="Resposta ao OE">
            {a.resposta ? `${a.resposta.rotulo}${a.resposta.entregue_em ? ` em ${formatDateTime(a.resposta.entregue_em)}` : ''} · ${a.resposta.tentativas} tentativa(s)`
              : 'Sem resposta ainda'}
            {a.resposta?.ultima_falha && <span className="block text-xs text-danger">Última falha: {a.resposta.ultima_falha}</span>}
          </Dado>
          {a.decisao && (
            <Dado rotulo="Decisão">
              {a.decisao.rotulo} na versão {a.decisao.versao} por {a.decisao.decidida_por_nome ?? '—'}{a.decisao.decidida_em ? ` em ${formatDateTime(a.decisao.decidida_em)}` : ''}
              {a.decisao.motivo && <span className="block text-xs text-slate-700">{a.decisao.motivo}</span>}
            </Dado>
          )}
          {a.motivo_reanalise && (
            <Dado rotulo="Reanálise">
              {a.motivo_reanalise}
              {a.solicitacao_recusada_id && <Link to={`/solicitacoes-oe/${a.solicitacao_recusada_id}`} className="ml-1 text-primary underline-offset-2 hover:underline">Ver a recusada</Link>}
            </Dado>
          )}
          {a.pedido_correcao && (
            <Dado rotulo="Pedido de correção ao OE">
              {a.pedido_correcao.inconsistencia}
              <span className="block text-xs text-slate-700">O que corrigir: {a.pedido_correcao.o_que_corrigir}</span>
              {a.pedido_correcao.campos_afetados.length > 0 && (
                <span className="block text-xs text-slate-700">Campos afetados: {a.pedido_correcao.campos_afetados.map(c => c.rotulo).join(', ')}</span>
              )}
              <span className="block text-xs text-slate-600">
                {a.pedido_correcao.solicitada_por_nome ?? '—'}{a.pedido_correcao.solicitada_em ? ` em ${formatDateTime(a.pedido_correcao.solicitada_em)}` : ''}
              </span>
            </Dado>
          )}
        </dl>
      </section>

      {a.conflito && (
        <Secao id="analise-conflito" titulo={`Conflito de versão: ${a.conflito.rotulo}`}>
          <p className="text-sm text-slate-700">
            A decisão da versão {a.versao_decidida} não muda. {a.conflito.versao_oe ? `Versão vigente no OE: ${a.conflito.versao_oe}.` : ''}
          </p>
          {a.conflito.divergencias.length > 0 && (
            <table className="w-full text-sm">
              <caption className="sr-only">Campos que divergem</caption>
              <thead><tr className="text-left text-xs text-slate-600"><th scope="col">Campo</th><th scope="col">Na Base Instalada</th><th scope="col">Proposto na versão vigente</th></tr></thead>
              <tbody>{a.conflito.divergencias.map(d => (
                <tr key={d.campo}><th scope="row" className="text-left font-medium">{d.campo}</th><td>{d.na_base_instalada ?? '—'}</td><td>{d.proposto ?? '—'}</td></tr>
              ))}</tbody>
            </table>
          )}
          {a.conflito.regularizada_em && (
            <p className="text-sm text-slate-700">Regularização registrada por {a.conflito.regularizada_por_nome ?? '—'} em {formatDateTime(a.conflito.regularizada_em)}: {a.conflito.justificativa}</p>
          )}
        </Secao>
      )}

      <Comparacao blocos={a.comparacao} />

      <Secao id="analise-verificacoes" titulo="Verificações">
        {!a.pode_confirmar && a.acoes.pode_decidir && (
          <FormAlert>
            <p className="font-medium">O Confirmar está desabilitado enquanto houver verificação que impede:</p>
            <ul className="list-disc pl-5">{a.motivos_que_impedem.map(m => <li key={m}>{m}</li>)}</ul>
          </FormAlert>
        )}
        {a.verificacoes.length === 0 ? <p className="text-sm text-slate-600">Nenhuma verificação pendente.</p> : (
          <ul className="space-y-1">
            {[...impedem, ...alertas].map(v => (
              <li key={`${v.codigo}-${v.mensagem}`} className="flex flex-wrap items-start gap-2 text-sm">
                <Badge tone={v.resultado === 'IMPEDE' ? 'danger' : 'warning'}>{v.resultado === 'IMPEDE' ? 'Impede' : 'Alerta'}</Badge>
                <span className="min-w-0 flex-1 text-slate-900">{v.mensagem}</span>
                {v.link && <Link to={v.link} className="text-primary underline-offset-2 hover:underline">Abrir</Link>}
              </li>
            ))}
          </ul>
        )}
      </Secao>

      {a.cadastros.length > 0 && <Previa cadastros={a.cadastros} tiposAtivo={a.tipos_ativo} tipoAtivoId={tipoAtivoId ?? a.tipo_ativo_id} onTipoAtivo={setTipoAtivoId} />}

      <Secao id="analise-dependencias" titulo="Dependências">
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
          <ListaDependencias titulo="Depende de" itens={a.dependencias.depende_de} />
          <ListaDependencias titulo="Dependentes" itens={a.dependencias.dependentes} />
        </div>
        {a.dependencias.ordem && <p className="text-sm font-medium text-slate-800">{a.dependencias.ordem}</p>}
      </Secao>

      <Secao id="analise-alteracoes" titulo="Alterações na Base Instalada desde a abertura">
        {a.alteracoes.length === 0 ? <p className="text-sm text-slate-600">Nenhuma alteração depois de {formatDateTime(a.aberta_em)}.</p> : (
          <ul className="space-y-1 text-sm">
            {a.alteracoes.map((e, i) => (
              <li key={`${e.em}-${i}`}>
                <span className="text-slate-600">{formatDateTime(e.em)}</span> · {e.evento} · {e.registro} · {e.usuario ?? '—'}
                {e.campos.length > 0 && (
                  <span className="block pl-3 text-xs text-slate-700">{e.campos.map(c => `${c.campo}: ${c.anterior ?? '—'} → ${c.novo ?? '—'}`).join('; ')}</span>
                )}
              </li>
            ))}
          </ul>
        )}
      </Secao>

      <Secao id="analise-documentos" titulo="Documentos">
        {a.documentos.length === 0 ? <p className="text-sm text-slate-600">Nenhum documento recebido.</p> : (
          <ul className="space-y-1">
            {a.documentos.map(d => (
              <li key={d.indice} className="flex flex-wrap items-center gap-2 text-sm">
                <FileText className="h-4 w-4 text-slate-500" aria-hidden="true" />
                <span>{d.rotulo}{d.nome_arquivo ? ` (${d.nome_arquivo})` : ''}</span>
                <Button size="sm" variant="secondary" onClick={() => void abrirDocumento(a.id, d.indice, 'danfe', a.versao)}>Visualizar DANFE</Button>
                <Button size="sm" variant="secondary" onClick={() => void abrirDocumento(a.id, d.indice, 'xml', a.versao, d.nome_arquivo)}>Baixar XML</Button>
              </li>
            ))}
          </ul>
        )}
        {a.ciclo_documento_atual_id && (
          <Button size="sm" variant="secondary" onClick={() => openDanfe(a.ciclo_documento_atual_id!).catch(err => notify.error(apiErrorMessage(err, 'Não foi possível gerar a DANFE.')))}>
            DANFE atual da Base Instalada
          </Button>
        )}
      </Secao>

      <Secao id="analise-versoes" titulo="Versões">
        <ul className="space-y-1 text-sm">
          {a.versoes.map(v => (
            <li key={v.versao} className="flex flex-wrap items-center gap-2">
              <span className="font-mono">v{v.versao}</span>
              <Badge tone={v.situacao === 'VIGENTE' ? 'info' : 'neutral'}>{v.situacao_rotulo}</Badge>
              <span className="text-slate-600">{formatDateTime(v.registrada_em)} · {v.responsavel_nome}</span>
              {v.campos_alterados.length > 0 && <span className="text-slate-700">Mudou: {v.campos_alterados.join(', ')}</span>}
              {!v.aberta && (
                <button type="button" className="text-primary underline-offset-2 hover:underline"
                  onClick={() => setSearchParams(v.versao === a.versao_vigente ? {} : { versao: String(v.versao) })}>
                  {v.versao === a.versao_vigente ? 'Abrir' : 'Abrir só para leitura'}
                </button>
              )}
            </li>
          ))}
        </ul>
      </Secao>

      <Secao id="analise-historico" titulo="Histórico">
        <ul className="space-y-1 text-sm">
          {a.historico.map((h, i) => (
            <li key={`${h.em}-${i}`}>
              <span className="text-slate-600">{formatDateTime(h.em)}</span> · {h.descricao}{h.usuario ? ` · ${h.usuario}` : ''}
              {h.entrega && (
                <span className="block pl-3 text-xs text-slate-700">
                  Entrega: {h.entrega.rotulo} · {h.entrega.tentativas} tentativa(s){h.entrega.ultima_falha ? ` · última falha: ${h.entrega.ultima_falha}` : ''}
                </span>
              )}
            </li>
          ))}
        </ul>
      </Secao>

      <ConfirmarDialog aberto={dialogo === 'confirmar'} analise={a} tipoAtivoId={tipoAtivoId ?? a.tipo_ativo_id} onFechar={fechar} onFeito={decidido} />
      <RecusarDialog aberto={dialogo === 'recusar'} analise={a} onFechar={fechar} onFeito={decidido} />
      <RegularizarDialog aberto={dialogo === 'regularizar'} analise={a} onFechar={fechar} onFeito={decidido} />
      <DevolucaoDialog aberto={dialogo === 'devolucao'} cicloId={a.acoes.ciclo_para_iniciar_devolucao} onFechar={fechar} onFeito={decidido} />
      <CorrecaoDialog aberto={dialogo === 'correcao'} analise={a} onFechar={fechar} onFeito={decidido} />
    </div>
  );
};

async function abrirDocumento(id: number, indice: number, formato: 'xml' | 'danfe', versao: number, nome?: string | null) {
  try {
    const res = await solicitacoesOeService.documento(id, indice, formato, versao);
    const url = URL.createObjectURL(new Blob([res.data], { type: formato === 'danfe' ? 'application/pdf' : 'application/xml' }));
    if (formato === 'danfe') {
      window.open(url, '_blank');
      return;
    }
    const link = document.createElement('a');
    link.href = url;
    link.download = nome ?? `solicitacao-${id}-${indice + 1}.xml`;
    link.click();
  } catch (err) {
    notify.error(apiErrorMessage(err, formato === 'danfe' ? 'Não foi possível gerar a DANFE.' : 'Não foi possível baixar o XML.'));
  }
}

type Erros = Record<string, string>;

/** Os erros por campo da resposta do servidor (<c>error.details</c>). */
function errosDoServidor(err: unknown): Erros {
  const details = (err as { response?: { data?: { error?: { details?: { field?: string; message?: string }[] } } } })?.response?.data?.error?.details;
  const erros: Erros = {};
  for (const d of details ?? []) if (d.field && d.message && !erros[d.field]) erros[d.field] = d.message;
  return erros;
}

interface DialogoProps { aberto: boolean; analise: AnaliseSolicitacaoOe; onFechar: () => void; onFeito: () => void }

const ConfirmarDialog: React.FC<DialogoProps & { tipoAtivoId: number | null }> = ({ aberto, analise, tipoAtivoId, onFechar, onFeito }) => {
  const [ciente, setCiente] = useState(false);
  const [fiscal, setFiscal] = useState(false);
  const [observacao, setObservacao] = useState('');
  const [erros, setErros] = useState<Erros>({});
  const [apiError, setApiError] = useState<string | null>(null);
  useEffect(() => {
    if (!aberto) return;
    setCiente(false); setFiscal(false); setObservacao(''); setErros({}); setApiError(null);
  }, [aberto]);
  const alertas = analise.verificacoes.filter(v => v.resultado === 'ALERTA');
  const confirmar = () => {
    const faltando: Erros = {};
    if (analise.acoes.exige_ciencia_alertas && !ciente) faltando.ciente_alertas = 'Marque “Li os alertas e confirmo” para confirmar.';
    if (analise.acoes.exige_regularizacao_fiscal) {
      if (!fiscal) faltando.regularizacao_fiscal = 'Marque “Regularização fiscal concluída”.';
      if (!observacao.trim()) faltando.observacao = 'Informe a observação da regularização fiscal.';
    }
    setErros(faltando);
    setApiError(null);
    if (Object.keys(faltando).length > 0) return;
    return solicitacoesOeService.confirmar(analise.id, {
      versao: analise.versao, ciente_alertas: ciente || undefined, regularizacao_fiscal: fiscal || undefined,
      observacao: observacao.trim() || undefined, tipo_ativo_id: tipoAtivoId ?? undefined,
    }).then(() => {
      notify.success(`Solicitação nº ${analise.numero_solicitacao} confirmada. Resposta ao OE: Aguardando entrega.`);
      onFeito();
    }).catch(err => {
      setErros(errosDoServidor(err));
      setApiError(apiErrorMessage(err, 'Não foi possível confirmar a solicitação.'));
    });
  };
  return (
    <ConfirmDialog open={aberto} variant="default" title={`Confirmar a solicitação nº ${analise.numero_solicitacao}`} confirmLabel="Confirmar"
      message={analise.acoes.efeito_confirmacao ?? EFEITO[analise.tipo_operacao] ?? 'A alteração passa a valer na Base Instalada.'}
      description="Tudo numa só operação: os cadastros que faltam, a alteração, a decisão e a resposta ao OE."
      onConfirm={confirmar} onCancel={onFechar}>
      <div className="space-y-3">
        {apiError && <FormAlert>{apiError}</FormAlert>}
        {alertas.length > 0 && (
          <div>
            <ul className="list-disc pl-5 text-sm text-slate-800">{alertas.map(v => <li key={v.mensagem}>{v.mensagem}</li>)}</ul>
            <label className="mt-2 flex items-center gap-2 text-sm">
              <input type="checkbox" className="h-4 w-4" checked={ciente} onChange={e => setCiente(e.target.checked)} /> Li os alertas e confirmo
            </label>
            {erros.ciente_alertas && <p className="text-sm text-danger">{erros.ciente_alertas}</p>}
          </div>
        )}
        {analise.acoes.exige_regularizacao_fiscal && (
          <label className="flex items-center gap-2 text-sm">
            <input type="checkbox" className="h-4 w-4" checked={fiscal} onChange={e => setFiscal(e.target.checked)} /> Regularização fiscal concluída
          </label>
        )}
        {erros.regularizacao_fiscal && <p className="text-sm text-danger">{erros.regularizacao_fiscal}</p>}
        <Field label={analise.acoes.exige_regularizacao_fiscal ? 'Observação da regularização fiscal' : 'Observação (opcional)'} error={erros.observacao}
          required={analise.acoes.exige_regularizacao_fiscal}>
          {p => <Textarea {...p} value={observacao} onChange={e => setObservacao(e.target.value)} maxLength={1000} />}
        </Field>
      </div>
    </ConfirmDialog>
  );
};

const RecusarDialog: React.FC<DialogoProps> = ({ aberto, analise, onFechar, onFeito }) => {
  const [motivo, setMotivo] = useState('');
  const [erro, setErro] = useState<string | null>(null);
  useEffect(() => { if (aberto) { setMotivo(''); setErro(null); } }, [aberto]);
  const recusar = () => {
    if (!motivo.trim()) {
      setErro('Informe o motivo da recusa.');
      return;
    }
    return solicitacoesOeService.recusar(analise.id, { versao: analise.versao, motivo: motivo.trim() }).then(res => {
      const reanalise = res.data?.data?.reanalise ?? [];
      notify.success(`Solicitação nº ${analise.numero_solicitacao} recusada.${reanalise.length ? ` Em reanálise: nº ${reanalise.join(', nº ')}.` : ''}`);
      onFeito();
    }).catch(err => setErro(apiErrorMessage(err, 'Não foi possível recusar a solicitação.')));
  };
  const prevalece = analise.estado_que_deve_prevalecer;
  return (
    <ConfirmDialog open={aberto} variant="warning" title={`Recusar a solicitação nº ${analise.numero_solicitacao}`} confirmLabel="Recusar"
      message="A recusa não altera os dados do ciclo. O OE recebe o estado que deve prevalecer:"
      description={prevalece.sem_ciclo ? prevalece.mensagem : prevalece.ciclos.map(c => `${c.papel_rotulo} ${c.ciclo_codigo} — ${c.status_rotulo}`).join('; ')}
      onConfirm={recusar} onCancel={onFechar}>
      <Field label="Motivo da recusa" required error={erro ?? undefined}>
        {p => <Textarea {...p} value={motivo} onChange={e => setMotivo(e.target.value)} maxLength={1000} />}
      </Field>
    </ConfirmDialog>
  );
};

const RegularizarDialog: React.FC<DialogoProps> = ({ aberto, analise, onFechar, onFeito }) => {
  const [justificativa, setJustificativa] = useState('');
  const [erro, setErro] = useState<string | null>(null);
  useEffect(() => { if (aberto) { setJustificativa(''); setErro(null); } }, [aberto]);
  const registrar = () => {
    if (!justificativa.trim()) {
      setErro('Informe a justificativa da regularização.');
      return;
    }
    return solicitacoesOeService.regularizar(analise.id, { justificativa: justificativa.trim() }).then(() => {
      notify.success('Regularização registrada. O conflito voltou a Em conciliação.');
      onFeito();
    }).catch(err => setErro(apiErrorMessage(err, 'Não foi possível registrar a regularização.')));
  };
  return (
    <ConfirmDialog open={aberto} variant="default" title="Registrar regularização" confirmLabel="Registrar"
      message="Ajuste antes os ciclos pelas operações normais da Base Instalada. O registro pede ao middleware uma nova conciliação."
      onConfirm={registrar} onCancel={onFechar}>
      <Field label="Justificativa" required error={erro ?? undefined}>
        {p => <Textarea {...p} value={justificativa} onChange={e => setJustificativa(e.target.value)} maxLength={1000} />}
      </Field>
    </ConfirmDialog>
  );
};

/**
 * "Pedir correção ao OE" (bloco B15, ABI-05): só na solicitação Em reanálise. A inconsistência e o que corrigir são obrigatórios; os campos afetados são
 * escolhidos entre os campos da solicitação. A solicitação fica Aguardando correção no OE e o pedido vai ao OE.
 */
const CorrecaoDialog: React.FC<DialogoProps> = ({ aberto, analise, onFechar, onFeito }) => {
  const [inconsistencia, setInconsistencia] = useState('');
  const [oQueCorrigir, setOQueCorrigir] = useState('');
  const [campos, setCampos] = useState<string[]>([]);
  const [erros, setErros] = useState<Erros>({});
  const [apiError, setApiError] = useState<string | null>(null);
  useEffect(() => {
    if (!aberto) return;
    setInconsistencia(''); setOQueCorrigir(''); setCampos([]); setErros({}); setApiError(null);
  }, [aberto]);
  const pedir = () => {
    const faltando: Erros = {};
    if (!inconsistencia.trim()) faltando.inconsistencia = 'Informe a inconsistência: o que impede a confirmação.';
    if (!oQueCorrigir.trim()) faltando.o_que_corrigir = 'Informe o que corrigir no OE.';
    setErros(faltando);
    setApiError(null);
    if (Object.keys(faltando).length > 0) return;
    return solicitacoesOeService.pedirCorrecao(analise.id, {
      versao: analise.versao, inconsistencia: inconsistencia.trim(), o_que_corrigir: oQueCorrigir.trim(), campos_afetados: campos,
    }).then(() => {
      notify.success(`Correção pedida ao OE. A solicitação nº ${analise.numero_solicitacao} ficou Aguardando correção no OE.`);
      onFeito();
    }).catch(err => {
      setErros(errosDoServidor(err));
      setApiError(apiErrorMessage(err, 'Não foi possível pedir a correção ao OE.'));
    });
  };
  const alternar = (campo: string) => setCampos(atuais => (atuais.includes(campo) ? atuais.filter(c => c !== campo) : [...atuais, campo]));
  return (
    <ConfirmDialog open={aberto} variant="default" title={`Pedir correção ao OE — nº ${analise.numero_solicitacao}`} confirmLabel="Pedir correção"
      message="A solicitação fica Aguardando correção no OE. Quando a versão corrigida chegar, ela volta à fila como Aguardando análise."
      onConfirm={pedir} onCancel={onFechar}>
      <div className="space-y-3">
        {apiError && <FormAlert>{apiError}</FormAlert>}
        <Field label="Inconsistência" required error={erros.inconsistencia}>
          {p => <Textarea {...p} value={inconsistencia} onChange={e => setInconsistencia(e.target.value)} maxLength={1000} />}
        </Field>
        <Field label="O que corrigir" required error={erros.o_que_corrigir}>
          {p => <Textarea {...p} value={oQueCorrigir} onChange={e => setOQueCorrigir(e.target.value)} maxLength={1000} />}
        </Field>
        {analise.campos_da_solicitacao.length > 0 && (
          <fieldset>
            <legend className="text-sm font-medium text-slate-800">Campos afetados (opcional)</legend>
            <div className="mt-1 grid grid-cols-1 gap-1 sm:grid-cols-2">
              {analise.campos_da_solicitacao.map(c => (
                <label key={c.campo} className="flex items-center gap-2 text-sm">
                  <input type="checkbox" className="h-4 w-4" checked={campos.includes(c.campo)} onChange={() => alternar(c.campo)} /> {c.rotulo}
                </label>
              ))}
            </div>
            {erros.campos_afetados && <p className="text-sm text-danger">{erros.campos_afetados}</p>}
          </fieldset>
        )}
      </div>
    </ConfirmDialog>
  );
};

/** "Iniciar devolução deste ciclo" (depois da Retirada da cobrança): a passagem a Em processo de devolução pela operação normal (RN-BI-18 do OE). */
const DevolucaoDialog: React.FC<{ aberto: boolean; cicloId: number | null; onFechar: () => void; onFeito: () => void }> = ({ aberto, cicloId, onFechar, onFeito }) => {
  const [motivo, setMotivo] = useState('');
  const [data, setData] = useState(toDateInputValue(new Date().toISOString()));
  const [erro, setErro] = useState<string | null>(null);
  useEffect(() => { if (aberto) { setMotivo(''); setErro(null); } }, [aberto]);
  const iniciar = () => {
    if (!cicloId) return;
    if (!motivo.trim()) {
      setErro('Informe o motivo da solicitação de devolução.');
      return;
    }
    return baseInstaladaService.transicionarStatus(cicloId, { status: 'EM_PROCESSO_DEVOLUCAO', motivo: motivo.trim(), data_evento: data })
      .then(() => { notify.success('Devolução iniciada: o ciclo passou a Em processo de devolução.'); onFeito(); })
      .catch(err => setErro(apiErrorMessage(err, 'Não foi possível iniciar a devolução.')));
  };
  return (
    <ConfirmDialog open={aberto} variant="default" title="Iniciar devolução deste ciclo" confirmLabel="Iniciar devolução"
      message="O ciclo passa a Em processo de devolução pela passagem de status normal da Base Instalada." onConfirm={iniciar} onCancel={onFechar}>
      <div className="space-y-3">
        <Field label="Motivo da devolução" required error={erro ?? undefined}>
          {p => <Textarea {...p} value={motivo} onChange={e => setMotivo(e.target.value)} maxLength={500} />}
        </Field>
        <Field label="Data da Solicitação de Devolução">{p => <Input {...p} type="date" value={data} onChange={e => setData(e.target.value)} />}</Field>
      </div>
    </ConfirmDialog>
  );
};

export default SolicitacaoOeAnalise;
