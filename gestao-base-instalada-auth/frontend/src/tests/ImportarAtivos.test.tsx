/** Importação de ativos por planilha: prévia classificada, justificativa e gravação das válidas. */
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { ImportarAtivosDialog, modeloPlanilha, relatorioInconsistencias, type PreviaImportacao } from '../components/ImportarAtivos';
import { AppToaster } from '../components/ui/Toast';

const service = vi.hoisted(() => ({ importarPrevia: vi.fn(), importar: vi.fn() }));
vi.mock('../services/ativosService', () => ({ ativosService: service }));

const PREVIA: PreviaImportacao = {
  arquivo: 'ativos.xlsx',
  total: 3,
  contagem: { NOVA: 1, SEM_ALTERACAO: 0, SUBSTITUICAO: 1, INCONSISTENTE: 1 },
  linhas: [
    { linha: 2, classificacao: 'NOVA', identificacao: 'SN-NOVO', dados: { descricao: 'Roteador' }, mudancas: [], motivos: [] },
    { linha: 3, classificacao: 'SUBSTITUICAO', identificacao: 'PAT-1', dados: { descricao: 'Switch' }, mudancas: [{ campo: 'descricao', de: 'Switch antigo', para: 'Switch' }], motivos: [] },
    { linha: 4, classificacao: 'INCONSISTENTE', identificacao: 'SN-X', dados: { descricao: 'X' }, mudancas: [], motivos: ['Modelo "Y" não encontrado no cadastro.'] },
  ],
};

const arquivo = () => new File(['x'], 'ativos.xlsx', { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' });
const escolher = (file: File) => fireEvent.change(screen.getByLabelText('Planilha de ativos'), { target: { files: [file] } });

beforeEach(() => {
  vi.clearAllMocks();
  service.importarPrevia.mockResolvedValue({ data: { data: PREVIA } });
  service.importar.mockResolvedValue({ data: { data: { criados: 1, atualizados: 1, ignorados: 1, falhas: [] } } });
});

describe('ImportarAtivosDialog', () => {
  it('recusa tipo de arquivo não aceito antes de enviar', () => {
    render(<ImportarAtivosDialog open onClose={vi.fn()} onDone={vi.fn()} />);
    escolher(new File(['x'], 'ativos.pdf', { type: 'application/pdf' }));
    expect(screen.getByRole('alert')).toHaveTextContent('Envie uma planilha .xlsx ou .csv.');
    expect(service.importarPrevia).not.toHaveBeenCalled();
  });

  it('mostra a prévia: resumo por classificação, de → para e motivos', async () => {
    render(<ImportarAtivosDialog open onClose={vi.fn()} onDone={vi.fn()} />);
    escolher(arquivo());
    const resumo = await screen.findByRole('list', { name: 'Resumo da prévia' });
    expect(within(resumo).getByText('Nova: 1')).toBeInTheDocument();
    expect(within(resumo).getByText('Inconsistente: 1')).toBeInTheDocument();
    expect(screen.getByText('Switch antigo')).toBeInTheDocument();
    expect(screen.getByText('Modelo "Y" não encontrado no cadastro.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Importar 2 linhas válidas' })).toBeInTheDocument();
  });

  it('com substituições, exige justificativa antes de gravar', async () => {
    render(<ImportarAtivosDialog open onClose={vi.fn()} onDone={vi.fn()} />);
    escolher(arquivo());
    fireEvent.click(await screen.findByRole('button', { name: 'Importar 2 linhas válidas' }));
    expect(await screen.findByText('Informe a justificativa das substituições.')).toBeInTheDocument();
    expect(service.importar).not.toHaveBeenCalled();
  });

  it('grava as válidas com a justificativa e avisa o resultado', async () => {
    const onDone = vi.fn();
    render(<><AppToaster /><ImportarAtivosDialog open onClose={vi.fn()} onDone={onDone} /></>);
    const file = arquivo();
    escolher(file);
    fireEvent.change(await screen.findByLabelText(/Justificativa das substituições/), { target: { value: 'Correção do inventário de novembro' } });
    fireEvent.click(screen.getByRole('button', { name: 'Importar 2 linhas válidas' }));
    await waitFor(() => expect(service.importar).toHaveBeenCalledWith(file, 'Correção do inventário de novembro'));
    expect(await screen.findByText(/1 criado\(s\), 1 atualizado\(s\), 1 ignorado\(s\)/)).toBeInTheDocument();
    expect(onDone).toHaveBeenCalled();
  });

  it('erro da API ao ler (ex.: coluna obrigatória ausente) aparece na janela', async () => {
    service.importarPrevia.mockRejectedValue({ response: { status: 400, data: { error: 'Colunas obrigatórias ausentes: Modelo. Use o modelo da planilha.' } } });
    render(<ImportarAtivosDialog open onClose={vi.fn()} onDone={vi.fn()} />);
    escolher(arquivo());
    expect(await screen.findByRole('alert')).toHaveTextContent('Colunas obrigatórias ausentes: Modelo.');
  });
});

describe('arquivos auxiliares', () => {
  it('modelo da planilha com as colunas esperadas', () => {
    expect(modeloPlanilha().split('\r\n')[0]).toBe('Descrição;Modelo;Número de série;Número de série lógico;Patrimônio;Código de terceiros;Situação');
  });

  it('relatório só com as inconsistências e os motivos', () => {
    expect(relatorioInconsistencias(PREVIA)).toBe('Linha;Identificação;Motivos\r\n4;SN-X;"Modelo ""Y"" não encontrado no cadastro."');
  });
});
