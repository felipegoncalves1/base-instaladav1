import ExcelJS from 'exceljs';
import { classificarLinhas, ImportError, mapHeaders, readSheet, type Contexto } from '../services/ImportAtivosService';

const CTX: Contexto = {
  modelos: [{ id: 1, nome: 'Validacao Link 2500', codigo_terceiros: 'VL2500', status: 'ATIVO' }],
  ativos: [{
    id: 50, descricao: 'Switch antigo', modelo_id: 1, numero_serie: 'SN-1', numero_serie_logico: null,
    patrimonio: 'PAT-1', codigo_terceiros: null, status: 'ATIVO',
  }, {
    id: 51, descricao: 'Outro', modelo_id: 1, numero_serie: 'SN-9', numero_serie_logico: null,
    patrimonio: 'PAT-9', codigo_terceiros: null, status: 'ATIVO',
  }],
};

const HEADERS = ['Descrição', 'Modelo', 'Número de série', 'Patrimônio', 'Situação'];
const row = (linha: number, v: Partial<Record<string, string>>) => ({ linha, values: { 'Descrição': '', 'Modelo': '', 'Número de série': '', 'Patrimônio': '', 'Situação': '', ...v } });

describe('importação de ativos — cabeçalho', () => {
  it('aceita variações sem acento/caixa e exige Descrição e Modelo', () => {
    expect(mapHeaders(['DESCRICAO', 'modelo', 'Serial', 'patrimônio'])).toMatchObject({ descricao: 'DESCRICAO', modelo: 'modelo', numero_serie: 'Serial' });
    expect(() => mapHeaders(['Descrição', 'Serial'])).toThrow(/Modelo/);
  });
});

describe('importação de ativos — classificação', () => {
  const map = mapHeaders(HEADERS);

  it('nova, sem alteração e substituição (com de → para)', () => {
    const linhas = classificarLinhas([
      row(2, { 'Descrição': 'Roteador novo', 'Modelo': 'VL2500', 'Número de série': 'SN-NOVO' }),
      row(3, { 'Descrição': 'Switch antigo', 'Modelo': 'validacao link 2500', 'Número de série': 'sn-1' }),
      row(4, { 'Descrição': 'Switch renomeado', 'Modelo': 'VL2500', 'Patrimônio': 'PAT-1', 'Situação': 'Em manutenção' }),
    ], map, CTX);
    expect(linhas.map(l => l.classificacao)).toEqual(['NOVA', 'SEM_ALTERACAO', 'SUBSTITUICAO']);
    expect(linhas[2].ativoId).toBe(50);
    expect(linhas[2].mudancas).toEqual([
      { campo: 'descricao', de: 'Switch antigo', para: 'Switch renomeado' },
      { campo: 'status', de: 'Ativo', para: 'Em manutenção' },
    ]);
  });

  it('inconsistente: modelo desconhecido, sem identificação, situação inválida', () => {
    const [a, b, c] = classificarLinhas([
      row(2, { 'Descrição': 'X', 'Modelo': 'Inexistente', 'Número de série': 'SN-X' }),
      row(3, { 'Descrição': 'Y', 'Modelo': 'VL2500' }),
      row(4, { 'Descrição': 'Z', 'Modelo': 'VL2500', 'Número de série': 'SN-Z', 'Situação': 'Quebrado' }),
    ], map, CTX);
    expect(a.motivos[0]).toMatch(/não encontrado/);
    expect(b.motivos[0]).toMatch(/identificar o ativo/);
    expect(c.motivos[0]).toMatch(/Situação "Quebrado" inválida/);
    expect([a, b, c].every(l => l.classificacao === 'INCONSISTENTE')).toBe(true);
  });

  it('modelo inativo já aparece como inconsistente na prévia; a linha guarda o modelo resolvido', () => {
    const ctx: Contexto = { ...CTX, modelos: [...CTX.modelos, { id: 2, nome: 'Modelo Antigo', codigo_terceiros: null, status: 'INATIVO' }] };
    const [ok, inativo] = classificarLinhas([
      row(2, { 'Descrição': 'A', 'Modelo': 'VL2500', 'Número de série': 'SN-A' }),
      row(3, { 'Descrição': 'B', 'Modelo': 'Modelo Antigo', 'Número de série': 'SN-B' }),
    ], map, ctx);
    expect(ok.modeloId).toBe(1);
    expect(inativo.classificacao).toBe('INCONSISTENTE');
    expect(inativo.motivos[0]).toBe('Modelo "Modelo Antigo" está inativo.');
  });

  it('repetido na planilha e série/patrimônio de ativos diferentes', () => {
    const linhas = classificarLinhas([
      row(2, { 'Descrição': 'A', 'Modelo': 'VL2500', 'Número de série': 'SN-R' }),
      row(3, { 'Descrição': 'B', 'Modelo': 'VL2500', 'Número de série': 'SN-R' }),
      row(4, { 'Descrição': 'C', 'Modelo': 'VL2500', 'Número de série': 'SN-1', 'Patrimônio': 'PAT-9' }),
    ], map, CTX);
    expect(linhas[0].motivos[0]).toMatch(/repetido na planilha \(linhas 2, 3\)/);
    expect(linhas[2].motivos[0]).toMatch(/ativos diferentes/);
  });

  it('célula vazia mantém o valor atual (não vira "apagar")', () => {
    const [l] = classificarLinhas([row(2, { 'Descrição': 'Switch antigo', 'Modelo': 'VL2500', 'Número de série': 'SN-1', 'Patrimônio': '' })], map, CTX);
    expect(l.classificacao).toBe('SEM_ALTERACAO');
  });
});

describe('importação de ativos — leitura do arquivo', () => {
  it('lê .xlsx (1ª aba, cabeçalho na linha 1, ignora linhas vazias)', async () => {
    const wb = new ExcelJS.Workbook();
    const ws = wb.addWorksheet('Ativos');
    ws.addRow(['Descrição', 'Modelo', 'Número de série']);
    ws.addRow(['Switch', 'VL2500', 'SN-1']);
    ws.addRow([]);
    const buffer = Buffer.from(await wb.xlsx.writeBuffer() as ArrayBuffer);
    const { headers, rows } = await readSheet(buffer, 'ativos.xlsx');
    expect(headers).toEqual(['Descrição', 'Modelo', 'Número de série']);
    expect(rows).toEqual([{ linha: 2, values: { 'Descrição': 'Switch', 'Modelo': 'VL2500', 'Número de série': 'SN-1' } }]);
  });

  it('CSV mantém o texto como digitado: zero à esquerda, aspas e célula só com espaços', async () => {
    const csv = 'Descrição;Modelo;Número de série;Patrimônio\r\n"Switch; rack 2";VL2500;000123;   \r\n';
    const { rows } = await readSheet(Buffer.from(csv, 'utf8'), 'ativos.csv');
    expect(rows[0].values).toEqual({ 'Descrição': 'Switch; rack 2', 'Modelo': 'VL2500', 'Número de série': '000123', 'Patrimônio': '' });
  });

  it('lê .csv com ponto e vírgula (Excel em português)', async () => {
    const csv = 'Descrição;Modelo;Patrimônio\r\nRoteador;VL2500;PAT-77\r\n';
    const { rows } = await readSheet(Buffer.from(csv, 'utf8'), 'ativos.csv');
    expect(rows[0].values).toEqual({ 'Descrição': 'Roteador', 'Modelo': 'VL2500', 'Patrimônio': 'PAT-77' });
  });

  it('arquivo inválido: mensagem clara', async () => {
    await expect(readSheet(Buffer.from('não é planilha'), 'x.xlsx')).rejects.toBeInstanceOf(ImportError);
  });
});
