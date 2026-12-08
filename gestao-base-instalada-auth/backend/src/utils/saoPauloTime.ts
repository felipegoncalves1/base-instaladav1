/**
 * Data e hora de parede de São Paulo, independentes do fuso do servidor.
 *
 * `new Date().toISOString()` dá a hora UTC: das 21h à meia-noite o "hoje" virava
 * o dia seguinte, e colunas DATETIME (gravadas em horário de São Paulo desde a
 * migração 20260617200000) recebiam a hora 3 h adiantada.
 */
const SP_PARTS = new Intl.DateTimeFormat('en-CA', {
  timeZone: 'America/Sao_Paulo', year: 'numeric', month: '2-digit', day: '2-digit',
  hour: '2-digit', minute: '2-digit', second: '2-digit', hourCycle: 'h23',
});

function parts(now: Date): Record<string, string> {
  return Object.fromEntries(SP_PARTS.formatToParts(now).map(p => [p.type, p.value]));
}

/** "YYYY-MM-DD" do dia corrente em São Paulo. */
export function todaySaoPaulo(now: Date = new Date()): string {
  const p = parts(now);
  return `${p.year}-${p.month}-${p.day}`;
}

/** Ano corrente em São Paulo (código do ciclo "BI-AAAA-NNNNNN": em 31/12 após 21h não vira o ano seguinte). */
export function cicloCodigoYear(now: Date = new Date()): number {
  return Number(todaySaoPaulo(now).slice(0, 4));
}

/** "YYYY-MM-DD HH:mm:ss" no horário de São Paulo, para colunas DATETIME. */
export function nowSaoPauloDateTime(now: Date = new Date()): string {
  const p = parts(now);
  return `${p.year}-${p.month}-${p.day} ${p.hour}:${p.minute}:${p.second}`;
}
