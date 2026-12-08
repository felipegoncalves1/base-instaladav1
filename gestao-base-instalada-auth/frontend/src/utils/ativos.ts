// Regras do Ativo usadas pelas telas (bloco B10 — ABI-12), fora do service (que os testes dublam).

/** Situações do Ativo: só Ativo e Baixado. */
export const ATIVO_STATUSES = ['ATIVO', 'BAIXADO'] as const;

/** Número de série: até 100 caracteres, gravado sem espaços nas pontas, em maiúsculas e com espaços simples. */
export const NUMERO_SERIE_MAX = 100;

/** A forma em que o servidor grava o número de série ("  abc   123 " → "ABC 123"). */
export function normalizarNumeroSerie(valor: string): string {
  return valor.replace(/^ +| +$/g, '').replace(/ {2,}/g, ' ').toUpperCase();
}
