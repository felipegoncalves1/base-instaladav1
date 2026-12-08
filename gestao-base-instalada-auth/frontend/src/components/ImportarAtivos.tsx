import React, { useMemo, useRef, useState } from 'react';
import { ArrowRight, Download, FileSpreadsheet, Upload } from 'lucide-react';
import { AppModal } from './AppModal';
import { Badge, Button, Field, Select, Textarea, notify } from './ui';
import { ativosService } from '../services/ativosService';
import { toApiError } from '../services/apiError';
import { cn } from '../lib/utils';

// ─── Importação de ativos por planilha, com prévia classificada ───────────────
// 1) Escolhe o arquivo (.xlsx/.csv, até 5 MB). 2) A API classifica cada linha:
// Nova, Sem alteração, Substituição (de → para) ou Inconsistente (com motivos).
// 3) "Importar N válidas" grava novas e substituições (justificativa obrigatória
// se houver substituição). Relatório das inconsistências para baixar.

export type Classificacao = 'NOVA' | 'SEM_ALTERACAO' | 'SUBSTITUICAO' | 'INCONSISTENTE';

export interface PreviaImportacao {
  arquivo: string;
  total: number;
  contagem: Record<Classificacao, number>;
  linhas: {
    linha: number;
    classificacao: Classificacao;
    identificacao: string;
    dados: Record<string, string>;
    mudancas: { campo: string; de: string | null; para: string | null }[];
    motivos: string[];
  }[];
}

const CLASSE: Record<Classificacao, { label: string; tone: 'success' | 'neutral' | 'warning' | 'danger' }> = {
  NOVA: { label: 'Nova', tone: 'success' },
  SEM_ALTERACAO: { label: 'Sem alteração', tone: 'neutral' },
  SUBSTITUICAO: { label: 'Substituição', tone: 'warning' },
  INCONSISTENTE: { label: 'Inconsistente', tone: 'danger' },
};

const CAMPO: Record<string, string> = {
  descricao: 'Descrição', modelo: 'Modelo', numero_serie: 'Número de série', numero_serie_logico: 'Número de série lógico',
  patrimonio: 'Patrimônio', codigo_terceiros: 'Código de terceiros', status: 'Situação',
};

const MAX_BYTES = 5 * 1024 * 1024;
const MAX_VISIVEIS = 300;

function baixarTexto(nome: string, conteudo: string): void {
  const blob = new Blob(['﻿' + conteudo], { type: 'text/csv;charset=utf-8' });
  const href = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = href;
  a.download = nome;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(href), 1000);
}

const csvCell = (v: string) => (/[";\n]/.test(v) ? `"${v.replace(/"/g, '""')}"` : v);

/** Modelo da planilha (CSV com ";", abre direto no Excel em português). */
export function modeloPlanilha(): string {
  return [
    'Descrição;Modelo;Número de série;Número de série lógico;Patrimônio;Código de terceiros;Situação',
    'Roteador da loja 12;Validacao Link 2500;SN123456;;PAT-0001;;Ativo',
  ].join('\r\n');
}

export function relatorioInconsistencias(previa: PreviaImportacao): string {
  const linhas = previa.linhas.filter(l => l.classificacao === 'INCONSISTENTE');
  return ['Linha;Identificação;Motivos', ...linhas.map(l => [String(l.linha), csvCell(l.identificacao), csvCell(l.motivos.join(' | '))].join(';'))].join('\r\n');
}

export const ImportarAtivosButton: React.FC<{ onDone: () => void }> = ({ onDone }) => {
  const [open, setOpen] = useState(false);
  return (
    <>
      <Button variant="ghost" size="sm" leftIcon={<Upload className="h-4 w-4" aria-hidden="true" />} onClick={() => setOpen(true)}>
        Importar planilha
      </Button>
      <ImportarAtivosDialog open={open} onClose={() => setOpen(false)} onDone={() => { setOpen(false); onDone(); }} />
    </>
  );
};

export const ImportarAtivosDialog: React.FC<{ open: boolean; onClose: () => void; onDone: () => void }> = ({ open, onClose, onDone }) => {
  const inputRef = useRef<HTMLInputElement>(null);
  const [arquivo, setArquivo] = useState<File | null>(null);
  const [previa, setPrevia] = useState<PreviaImportacao | null>(null);
  const [erro, setErro] = useState<string | null>(null);
  const [lendo, setLendo] = useState(false);
  const [gravando, setGravando] = useState(false);
  const [filtro, setFiltro] = useState<'' | Classificacao>('');
  const [justificativa, setJustificativa] = useState('');
  const [erroJustificativa, setErroJustificativa] = useState<string | null>(null);

  const reiniciar = () => {
    setArquivo(null); setPrevia(null); setErro(null); setFiltro(''); setJustificativa(''); setErroJustificativa(null);
    if (inputRef.current) inputRef.current.value = '';
  };
  const fechar = () => { reiniciar(); onClose(); };

  const escolher = async (file: File | undefined) => {
    if (!file) return;
    setErro(null);
    if (!/\.(xlsx|csv)$/i.test(file.name)) { setErro('Envie uma planilha .xlsx ou .csv.'); return; }
    if (file.size > MAX_BYTES) { setErro('Arquivo grande demais: o limite é 5 MB.'); return; }
    setArquivo(file);
    setLendo(true);
    try {
      const res = await ativosService.importarPrevia(file);
      setPrevia(res.data?.data ?? null);
    } catch (err) {
      setErro(toApiError(err, 'Não foi possível ler a planilha.').message);
      setArquivo(null);
    } finally {
      setLendo(false);
    }
  };

  const validas = previa ? previa.contagem.NOVA + previa.contagem.SUBSTITUICAO : 0;
  const visiveis = useMemo(
    () => (previa ? previa.linhas.filter(l => !filtro || l.classificacao === filtro) : []),
    [previa, filtro],
  );

  const importar = async () => {
    if (!arquivo || !previa) return;
    if (previa.contagem.SUBSTITUICAO > 0 && !justificativa.trim()) {
      setErroJustificativa('Informe a justificativa das substituições.');
      return;
    }
    setGravando(true);
    try {
      const res = await ativosService.importar(arquivo, justificativa.trim() || undefined);
      const r = res.data?.data as { criados: number; atualizados: number; ignorados: number; falhas: { linha: number; motivo: string }[] };
      const texto = `${r.criados} criado(s), ${r.atualizados} atualizado(s), ${r.ignorados} ignorado(s).`;
      if (r.falhas?.length) {
        notify.warning(`Importação concluída com ${r.falhas.length} falha(s). ${texto}`, {
          description: r.falhas.slice(0, 5).map(f => `Linha ${f.linha}: ${f.motivo}`).join(' · '),
          duration: Infinity,
        });
      } else {
        notify.success(`Importação concluída: ${texto}`);
      }
      reiniciar();
      onDone();
    } catch (err) {
      const apiError = toApiError(err, 'Não foi possível importar a planilha.');
      setErro(apiError.message);
    } finally {
      setGravando(false);
    }
  };

  return (
    <AppModal
      open={open}
      onClose={fechar}
      size="2xl"
      title="Importar ativos por planilha"
      description="Confira a prévia antes de gravar: nada muda até você confirmar."
      footer={previa ? (
        <>
          <Button variant="secondary" onClick={reiniciar} disabled={gravando}>Escolher outro arquivo</Button>
          <Button onClick={() => void importar()} loading={gravando} loadingText="Importando..." disabled={validas === 0}>
            {validas > 0 ? `Importar ${validas} ${validas === 1 ? 'linha válida' : 'linhas válidas'}` : 'Nenhuma linha para importar'}
          </Button>
        </>
      ) : (
        <Button variant="secondary" onClick={fechar}>Cancelar</Button>
      )}
    >
      {erro && <p role="alert" className="mb-3 rounded-lg border border-danger-border bg-danger-bg px-3 py-2 text-sm text-danger-fg">{erro}</p>}

      {!previa ? (
        <div className="space-y-3">
          <div
            onDragOver={e => e.preventDefault()}
            onDrop={e => { e.preventDefault(); void escolher(e.dataTransfer.files?.[0]); }}
            className="flex flex-col items-center justify-center gap-2 rounded-xl border-2 border-dashed border-slate-300 bg-slate-50 px-4 py-8 text-center"
          >
            <FileSpreadsheet className="h-8 w-8 text-slate-500" aria-hidden="true" />
            <p className="text-sm text-slate-700">Arraste a planilha aqui ou</p>
            <Button variant="secondary" size="sm" loading={lendo} loadingText="Lendo a planilha..." onClick={() => inputRef.current?.click()}>
              Escolher arquivo
            </Button>
            <input
              ref={inputRef}
              type="file"
              accept=".xlsx,.csv"
              className="sr-only"
              aria-label="Planilha de ativos"
              onChange={e => void escolher(e.target.files?.[0])}
            />
            <p className="text-xs text-slate-600">.xlsx ou .csv, até 5 MB e 5.000 linhas.</p>
          </div>
          <ul className="list-disc space-y-0.5 pl-5 text-sm text-slate-700">
            <li>Colunas obrigatórias: <strong>Descrição</strong> e <strong>Modelo</strong> (nome ou código de terceiros do modelo).</li>
            <li>Cada linha precisa de número de série, patrimônio ou código de terceiros para identificar o ativo.</li>
            <li>Célula vazia mantém o valor atual do ativo já cadastrado.</li>
          </ul>
          <Button variant="link" leftIcon={<Download className="h-4 w-4" aria-hidden="true" />} onClick={() => baixarTexto('modelo-importacao-ativos.csv', modeloPlanilha())}>
            Baixar modelo da planilha
          </Button>
        </div>
      ) : (
        <div className="space-y-3">
          <p className="text-sm text-slate-700"><strong>{previa.arquivo}</strong> · {previa.total} {previa.total === 1 ? 'linha' : 'linhas'}</p>
          <ul aria-label="Resumo da prévia" className="flex flex-wrap gap-2">
            {(Object.keys(CLASSE) as Classificacao[]).map(c => (
              <li key={c}><Badge tone={CLASSE[c].tone}>{CLASSE[c].label}: {previa.contagem[c]}</Badge></li>
            ))}
          </ul>
          <div className="flex flex-wrap items-end justify-between gap-2">
            <Field label="Mostrar" className="w-56">
              <Select
                size="sm"
                value={filtro}
                onChange={e => setFiltro(e.target.value as '' | Classificacao)}
                placeholder="Todas as linhas"
                options={(Object.keys(CLASSE) as Classificacao[]).map(c => ({ value: c, label: CLASSE[c].label }))}
              />
            </Field>
            {previa.contagem.INCONSISTENTE > 0 && (
              <Button variant="ghost" size="sm" leftIcon={<Download className="h-4 w-4" aria-hidden="true" />}
                onClick={() => baixarTexto('inconsistencias-importacao-ativos.csv', relatorioInconsistencias(previa))}>
                Baixar relatório das inconsistências
              </Button>
            )}
          </div>

          <div className="max-h-[22rem] overflow-y-auto rounded-lg border border-slate-200">
            <table className="w-full text-sm">
              <caption className="sr-only">Prévia da importação</caption>
              <thead className="sticky top-0 bg-slate-50">
                <tr>
                  <th scope="col" className="px-3 py-2 text-left text-xs font-semibold text-slate-700">Linha</th>
                  <th scope="col" className="px-3 py-2 text-left text-xs font-semibold text-slate-700">Identificação</th>
                  <th scope="col" className="px-3 py-2 text-left text-xs font-semibold text-slate-700">Resultado</th>
                  <th scope="col" className="px-3 py-2 text-left text-xs font-semibold text-slate-700">Detalhes</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {visiveis.slice(0, MAX_VISIVEIS).map(l => (
                  <tr key={l.linha} className={cn(l.classificacao === 'INCONSISTENTE' && 'bg-danger-bg/40')}>
                    <td className="px-3 py-2 tabular-nums text-slate-700">{l.linha}</td>
                    <td className="px-3 py-2 text-slate-800">{l.identificacao}<span className="block text-xs text-slate-600">{l.dados.descricao}</span></td>
                    <td className="px-3 py-2"><Badge tone={CLASSE[l.classificacao].tone}>{CLASSE[l.classificacao].label}</Badge></td>
                    <td className="px-3 py-2 text-slate-700">
                      {l.motivos.length > 0 && <ul className="list-disc pl-4">{l.motivos.map(m => <li key={m}>{m}</li>)}</ul>}
                      {l.mudancas.map(m => (
                        <span key={m.campo} className="flex flex-wrap items-baseline gap-x-1">
                          <span className="font-medium">{CAMPO[m.campo] ?? m.campo}:</span>
                          <span className="text-slate-600 line-through decoration-slate-400">{m.de ?? '—'}</span>
                          <ArrowRight className="h-3 w-3 self-center text-slate-500" aria-label="para" />
                          <span>{m.para ?? '—'}</span>
                        </span>
                      ))}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
            {visiveis.length > MAX_VISIVEIS && (
              <p className="border-t border-slate-200 px-3 py-2 text-xs text-slate-600">
                Mostrando {MAX_VISIVEIS} de {visiveis.length} linhas. Use o filtro ou o relatório para ver o restante.
              </p>
            )}
          </div>

          {previa.contagem.SUBSTITUICAO > 0 && (
            <Field label="Justificativa das substituições" required error={erroJustificativa ?? undefined}
              description="Vai para a trilha de auditoria junto com a importação.">
              <Textarea rows={2} value={justificativa} onChange={e => { setJustificativa(e.target.value); setErroJustificativa(null); }} />
            </Field>
          )}
          {previa.contagem.INCONSISTENTE > 0 && (
            <p className="text-sm text-slate-600">As linhas inconsistentes ficam de fora; corrija a planilha e importe de novo se precisar.</p>
          )}
        </div>
      )}
    </AppModal>
  );
};
