/**
 * Correções no Node apontadas na migração da Base Instalada para .NET (fase 5).
 */
import { nowSaoPauloDateTime, todaySaoPaulo } from '../utils/saoPauloTime';
import { maskSensitiveData } from '../utils/sensitiveData';
import { motivoDaFalha } from '../services/CicloLoteService';
import { CicloStateMachine } from '../services/CicloStateMachine';
import { CicloStatus } from '../types/CicloStatus';
import { calendarDay, computeFieldChanges } from '../utils/domainEventDiff';

describe('monitoramento reenviado sem mudança', () => {
  it('1 no banco e true no envio não é alteração; 1 → false é', () => {
    const opts = { booleanFields: ['monitoramento'] };
    expect(computeFieldChanges({ monitoramento: 1 }, { monitoramento: true }, ['monitoramento'], opts)).toEqual([]);
    expect(computeFieldChanges({ monitoramento: 1 }, { monitoramento: false }, ['monitoramento'], opts))
      .toEqual([{ field: 'monitoramento', oldValue: 1, newValue: false }]);
  });
});

describe('"hoje" e "agora" no horário de São Paulo', () => {
  it('22h em São Paulo (01h UTC do dia seguinte) ainda é o mesmo dia', () => {
    const instante = new Date('2026-11-30T01:30:00Z'); // 29/11 22:30 em São Paulo
    expect(todaySaoPaulo(instante)).toBe('2026-11-29');
    expect(nowSaoPauloDateTime(instante)).toBe('2026-11-29 22:30:00');
  });

  it('meia-noite e começo do dia', () => {
    expect(nowSaoPauloDateTime(new Date('2026-11-29T03:00:00Z'))).toBe('2026-11-29 00:00:00');
    expect(todaySaoPaulo(new Date('2026-11-29T02:59:59Z'))).toBe('2026-11-28');
  });

  it('transição de status grava ultimo_status_em sem o "T" e sem estar 3 h adiantado', () => {
    const fields = CicloStateMachine.getTransitionFieldUpdates(CicloStatus.ATIVO, undefined, undefined, undefined, 1);
    expect(fields.ultimo_status_em).toMatch(/^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}$/);
    expect(fields.data_ativacao).toBe(todaySaoPaulo());
    const diffMs = Math.abs(
      new Date(`${fields.ultimo_status_em.replace(' ', 'T')}-03:00`).getTime() - Date.now(),
    );
    expect(diffMs).toBeLessThan(5_000);
  });
});

describe('datas da timeline', () => {
  it('DATE do driver (meia-noite em -03:00) vira "YYYY-MM-DD", não "Mon Jun 01"', () => {
    expect(calendarDay(new Date('2026-06-01T03:00:00Z'))).toBe('2026-06-01');
    expect(calendarDay('2026-06-01')).toBe('2026-06-01');
  });
});

describe('motivo de falha no encerramento em lote', () => {
  it('regra de negócio é repassada', () => {
    expect(motivoDaFalha(Object.assign(new Error('Transição inválida.'), { status: 400 }))).toBe('Transição inválida.');
    expect(motivoDaFalha(Object.assign(new Error('Registro alterado por outro usuário.'), { status: 409 }))).toBe('Registro alterado por outro usuário.');
  });

  it('erro técnico vira texto padrão', () => {
    const driver = Object.assign(new Error("ER_LOCK_DEADLOCK: Deadlock found when trying to get lock"), { code: 'ER_LOCK_DEADLOCK' });
    expect(motivoDaFalha(driver)).toBe('Falha ao encerrar.');
    expect(motivoDaFalha(Object.assign(new Error('boom'), { status: 500 }))).toBe('Falha ao encerrar.');
    expect(motivoDaFalha(undefined)).toBe('Falha ao encerrar.');
  });
});

describe('máscara de dados sensíveis', () => {
  it('código de ciclo, série e patrimônio com letras não são mascarados', () => {
    const out = maskSensitiveData({ ciclo_codigo: 'BI-2026-000001', numero_serie: 'SN-1234567890', camposAlterados: ['status'] });
    expect(out).toEqual({ ciclo_codigo: 'BI-2026-000001', numero_serie: 'SN-1234567890', camposAlterados: ['status'] });
  });

  it('telefone, CPF e CNPJ continuam mascarados (valor numérico ou pelo nome do campo)', () => {
    const out = maskSensitiveData({ contato: '(11) 98765-4321', doc: '123.456.789-09', telefone: 'ramal 12', cnpj: '12.ABC.345/01DE-35' }) as any;
    expect(out.contato).toBe('(**) *****-**21');
    expect(out.doc).toBe('***.***.***-09');
    expect(out.telefone).not.toBe('ramal 12');
    expect(out.cnpj).not.toBe('12.ABC.345/01DE-35');
  });

  it('documento ou telefone formatado dentro de texto livre é mascarado; o resto do texto fica', () => {
    const out = maskSensitiveData({ observacao: 'Ligar (11) 98765-4321 — CPF 123.456.789-09, ciclo BI-2026-000001' }) as any;
    expect(out.observacao).toBe('Ligar (**) *****-**21 — CPF ***.***.***-09, ciclo BI-2026-000001');
  });
});
