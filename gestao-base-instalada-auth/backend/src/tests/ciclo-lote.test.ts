import { classificar, LOTE_MAX, LoteError, parseIds, validarDadosEncerramento } from '../services/CicloLoteService';

const LIVRE = { accessMode: 'ALL', allowedProjectIds: [] } as any;
const RESTRITO = { accessMode: 'PROJECT_RESTRICTED', allowedProjectIds: [10] } as any;

describe('encerramento em lote — classificação (prévia do impacto)', () => {
  it('ativo → será encerrado; já encerrado; status que não permite; não encontrado', () => {
    expect(classificar({ status: 'ATIVO', situacao: 'ATIVO', projeto_id: 10 }, LIVRE)).toBe('sera_encerrado');
    expect(classificar({ status: 'DEVOLVIDO', situacao: 'ENCERRADO', projeto_id: 10 }, LIVRE)).toBe('ja_encerrado');
    expect(classificar({ status: 'INATIVO', situacao: 'ATIVO', projeto_id: 10 }, LIVRE)).toBe('status_nao_permite');
    expect(classificar(undefined, LIVRE)).toBe('nao_encontrado');
  });

  it('acesso restrito a projetos: ciclo de outro projeto fica de fora', () => {
    expect(classificar({ status: 'ATIVO', situacao: 'ATIVO', projeto_id: 99 }, RESTRITO)).toBe('sem_acesso');
    expect(classificar({ status: 'ATIVO', situacao: 'ATIVO', projeto_id: 10 }, RESTRITO)).toBe('sera_encerrado');
  });
});

describe('encerramento em lote — validação', () => {
  it('ids: sem repetição, ao menos um, no máximo o limite', () => {
    expect(parseIds([3, '3', 4, 0, -1, 'x'])).toEqual([3, 4]);
    expect(() => parseIds([])).toThrow(LoteError);
    expect(() => parseIds(Array.from({ length: LOTE_MAX + 1 }, (_, i) => i + 1))).toThrow(/no máximo/);
  });

  it('dados comuns: status final válido, motivo e, na devolução, NF ou justificativa', () => {
    expect(() => validarDadosEncerramento({ statusFinal: 'X', motivoEncerramento: 'm' })).toThrow(/status final/);
    expect(() => validarDadosEncerramento({ statusFinal: 'INATIVO', motivoEncerramento: ' ' })).toThrow(/Motivo/);
    expect(() => validarDadosEncerramento({ statusFinal: 'DEVOLVIDO', motivoEncerramento: 'fim' })).toThrow(/NF de devolução/);
    expect(validarDadosEncerramento({ statusFinal: 'DEVOLVIDO', motivoEncerramento: ' fim ', nf_devolucao: '123' }))
      .toEqual({ statusFinal: 'DEVOLVIDO', motivoEncerramento: 'fim', observacao: undefined, nf_devolucao: '123' });
  });

  it('o erro aponta o campo, para a tela mostrar junto dele', () => {
    try {
      validarDadosEncerramento({ statusFinal: 'INATIVO', motivoEncerramento: '' });
    } catch (err) {
      expect((err as LoteError).field).toBe('motivoEncerramento');
    }
  });
});
