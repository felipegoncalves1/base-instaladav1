import type { GeneratedColumn, NonNullCondition } from './types';

/**
 * Utilitários para expressões SQL vindas do MySQL (colunas geradas e CHECKs).
 */

/**
 * Normaliza a expressão como o information_schema devolve:
 * - aspas escapadas (`\'`) viram aspas simples;
 * - introdutores de charset (`_utf8mb4'x'`) são removidos.
 */
export function normalizeMysqlExpression(expression: string): string {
  return expression
    .replace(/\\'/g, "'")
    .replace(/_(utf8mb4|utf8mb3|utf8|latin1|ascii|binary)(?=')/gi, '')
    .trim();
}

type Token = { kind: 'ident' | 'string' | 'other'; text: string };

function tokenize(expression: string): Token[] {
  const tokens: Token[] = [];
  let i = 0;
  let other = '';
  const flushOther = () => {
    if (other) tokens.push({ kind: 'other', text: other });
    other = '';
  };
  while (i < expression.length) {
    const ch = expression[i];
    if (ch === '`') {
      flushOther();
      let j = i + 1;
      let name = '';
      while (j < expression.length) {
        if (expression[j] === '`') {
          if (expression[j + 1] === '`') {
            name += '`';
            j += 2;
            continue;
          }
          break;
        }
        name += expression[j];
        j += 1;
      }
      tokens.push({ kind: 'ident', text: name });
      i = j + 1;
      continue;
    }
    if (ch === "'") {
      flushOther();
      let j = i + 1;
      let value = '';
      while (j < expression.length) {
        if (expression[j] === '\\' && j + 1 < expression.length) {
          value += expression[j + 1];
          j += 2;
          continue;
        }
        if (expression[j] === "'") {
          if (expression[j + 1] === "'") {
            value += "'";
            j += 2;
            continue;
          }
          break;
        }
        value += expression[j];
        j += 1;
      }
      tokens.push({ kind: 'string', text: value });
      i = j + 1;
      continue;
    }
    other += ch;
    i += 1;
  }
  flushOther();
  return tokens;
}

/**
 * Traduz uma expressão MySQL simples para outro dialeto trocando apenas a
 * citação de identificadores e de literais de texto. Operadores e palavras
 * reservadas comuns (is null, and, or, =, >=, case when) são iguais nos três
 * SGBDs. Funções específicas do MySQL NÃO são traduzidas (revisar à mão).
 */
export function translateMysqlExpression(
  expression: string,
  quoteIdent: (name: string) => string,
  quoteString: (value: string) => string,
): string {
  return tokenize(normalizeMysqlExpression(expression))
    .map((token) => {
      if (token.kind === 'ident') return quoteIdent(token.text);
      if (token.kind === 'string') return quoteString(token.text);
      return token.text;
    })
    .join('');
}

/** Identificadores (sem crases) referenciados por uma expressão MySQL. */
export function referencedIdentifiers(expression: string): string[] {
  return tokenize(normalizeMysqlExpression(expression))
    .filter((token) => token.kind === 'ident')
    .map((token) => token.text);
}

function wrapsWhole(text: string): boolean {
  if (!text.startsWith('(') || !text.endsWith(')')) return false;
  let depth = 0;
  let inString = false;
  for (let i = 0; i < text.length; i += 1) {
    const ch = text[i];
    if (inString) {
      if (ch === "'") inString = false;
      continue;
    }
    if (ch === "'") inString = true;
    else if (ch === '(') depth += 1;
    else if (ch === ')') {
      depth -= 1;
      if (depth === 0 && i < text.length - 1) return false;
    }
  }
  return depth === 0;
}

function stripOuterParens(text: string): string {
  let out = text.trim();
  while (wrapsWhole(out)) out = out.slice(1, -1).trim();
  return out;
}

/** Divide por um operador lógico apenas no nível 0 de parênteses. */
function splitTopLevel(text: string, operator: 'and' | 'or'): string[] {
  const parts: string[] = [];
  let depth = 0;
  let inString = false;
  let start = 0;
  const lower = text.toLowerCase();
  const needle = ` ${operator} `;
  for (let i = 0; i < text.length; i += 1) {
    const ch = text[i];
    if (inString) {
      if (ch === "'") inString = false;
      continue;
    }
    if (ch === "'") inString = true;
    else if (ch === '(') depth += 1;
    else if (ch === ')') depth -= 1;
    else if (depth === 0 && lower.startsWith(needle, i)) {
      parts.push(text.slice(start, i));
      start = i + needle.length;
      i += needle.length - 1;
    }
  }
  parts.push(text.slice(start));
  return parts.map((part) => part.trim());
}

function parseCondition(term: string): NonNullCondition | null {
  const text = stripOuterParens(term);
  let m = /^`([^`]+)`\s+is\s+null$/i.exec(text);
  if (m) return { column: m[1], op: 'isNull' };
  m = /^`([^`]+)`\s+is\s+not\s+null$/i.exec(text);
  if (m) return { column: m[1], op: 'isNotNull' };
  m = /^`([^`]+)`\s*=\s*(-?\d+)$/.exec(text);
  if (m) return { column: m[1], op: 'eq', value: Number(m[2]) };
  m = /^`([^`]+)`\s*=\s*'((?:[^']|'')*)'$/.exec(text);
  if (m) return { column: m[1], op: 'eq', value: m[2].replace(/''/g, "'") };
  return null;
}

/**
 * Reconhece `CASE WHEN <cond> [AND <cond>...] THEN <valor> ELSE NULL END`,
 * onde cada cond é `col IS NULL`, `col IS NOT NULL` ou `col = literal`.
 * Retorna null se a expressão tiver outra forma.
 */
export function parseNonNullWhen(
  expression: string,
): Pick<GeneratedColumn, 'nonNullWhen' | 'value'> | null {
  const text = stripOuterParens(normalizeMysqlExpression(expression));
  const m = /^case\s+when\s+([\s\S]+)\s+then\s+(-?\d+|'(?:[^']|'')*')\s+else\s+null\s+end$/i.exec(text);
  if (!m) return null;
  const condition = stripOuterParens(m[1]);
  if (/\bthen\b|\bcase\b/i.test(condition)) return null;
  if (splitTopLevel(condition, 'or').length > 1) return null;
  const conditions: NonNullCondition[] = [];
  for (const term of splitTopLevel(condition, 'and')) {
    const parsed = parseCondition(term);
    if (!parsed) return null;
    conditions.push(parsed);
  }
  const rawValue = m[2];
  const value = rawValue.startsWith("'") ? rawValue.slice(1, -1).replace(/''/g, "'") : Number(rawValue);
  return { nonNullWhen: conditions, value };
}
