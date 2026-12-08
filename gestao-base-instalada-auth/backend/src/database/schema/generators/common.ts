import crypto from 'crypto';
import { compareText } from '../catalog-io';
import type { CatalogForeignKey, CatalogTable, ReferentialAction, SchemaCatalog } from '../types';

export type Dialect = 'mysql' | 'mssql' | 'postgres';
export const DIALECTS: readonly Dialect[] = ['mysql', 'mssql', 'postgres'];

export type DdlSection = 'preamble' | 'tables' | 'foreignKeys' | 'indexes' | 'comments' | 'epilogue';

export interface DdlStatement {
  section: DdlSection;
  /** SQL sem o terminador. Vazio = bloco só de comentários. */
  sql: string;
  /** Linhas de comentário (sem "--") impressas antes do comando. */
  notes?: string[];
  /** Só vai para o arquivo .sql (SET/GO/BEGIN TRAN); o create.ts não executa. */
  fileOnly?: boolean;
  /** Terminador no arquivo (padrão ";"). GO usa "". */
  terminator?: string;
  table?: string;
}

export interface DdlScript {
  dialect: Dialect;
  statements: DdlStatement[];
  /** Avisos de portabilidade (também impressos no cabeçalho do .sql). */
  warnings: string[];
  /** Ordem de criação das tabelas (pais antes de filhos) = ordem de carga de dados. */
  tableOrder: string[];
}

/** Hash curto e determinístico para encurtar identificadores. */
export function shortHash(text: string, size = 8): string {
  return crypto.createHash('sha1').update(text).digest('hex').slice(0, size);
}

/** Garante tamanho máximo de identificador de forma determinística. */
export function limitIdentifier(name: string, max: number): string {
  if (name.length <= max) return name;
  return `${name.slice(0, max - 9)}_${shortHash(name)}`;
}

export function fkKey(table: string, fkName: string): string {
  return `${table}.${fkName}`;
}

/**
 * Ordena as tabelas para que todo pai venha antes dos filhos (Kahn; empates
 * em ordem alfabética). Auto-referências são ignoradas; ciclos entre tabelas
 * diferentes são quebrados em ordem alfabética e reportados em `cycles`.
 */
export function sortTablesTopologically(tables: CatalogTable[]): { order: string[]; cycles: string[] } {
  const names = tables.map((t) => t.name).sort(compareText);
  const known = new Set(names);
  const parents = new Map<string, Set<string>>();
  for (const name of names) parents.set(name, new Set());
  for (const table of tables) {
    for (const fk of table.foreignKeys) {
      if (fk.referencedTable !== table.name && known.has(fk.referencedTable)) {
        parents.get(table.name)!.add(fk.referencedTable);
      }
    }
  }
  const order: string[] = [];
  const done = new Set<string>();
  const cycles: string[] = [];
  while (order.length < names.length) {
    const ready = names.filter((n) => !done.has(n) && [...parents.get(n)!].every((p) => done.has(p)));
    if (ready.length === 0) {
      const stuck = names.filter((n) => !done.has(n));
      cycles.push(...stuck);
      order.push(...stuck);
      break;
    }
    const next = ready[0];
    order.push(next);
    done.add(next);
  }
  return { order, cycles };
}

/** Ações que o SQL Server trata como "cascading" na checagem de caminhos. */
function isCascading(action: ReferentialAction): boolean {
  return action === 'CASCADE' || action === 'SET NULL' || action === 'SET DEFAULT';
}

export interface CascadeDowngrade {
  rule: 'onDelete' | 'onUpdate';
  from: ReferentialAction;
  reason: string;
}

export interface FkActionPlan {
  onDelete: ReferentialAction;
  onUpdate: ReferentialAction;
  downgrades: CascadeDowngrade[];
}

/**
 * Simula a regra do SQL Server (erro 1785: "may cause cycles or multiple
 * cascade paths"). Para DELETE e UPDATE separadamente, percorre as FKs na
 * mesma ordem em que o script as cria (tabelas em ordem topológica, FKs por
 * nome) e aceita uma ação em cascata (CASCADE / SET NULL / SET DEFAULT) só se
 * ela não criar:
 *   - ciclo (inclui auto-referência), ou
 *   - um segundo caminho de cascata entre o mesmo par de tabelas.
 * As recusadas são rebaixadas para NO ACTION (a aplicação passa a ser
 * responsável pela exclusão/atualização em cascata). RESTRICT vira NO ACTION
 * (SQL Server não tem RESTRICT; o efeito é o mesmo).
 */
export function planSqlServerCascades(tables: CatalogTable[]): Map<string, FkActionPlan> {
  const fks: Array<{ table: string; fk: CatalogForeignKey }> = [];
  for (const name of sortTablesTopologically(tables).order) {
    const table = tables.find((t) => t.name === name)!;
    for (const fk of [...table.foreignKeys].sort((a, b) => compareText(a.name, b.name))) {
      fks.push({ table: table.name, fk });
    }
  }
  const plans = new Map<string, FkActionPlan>();
  for (const { table, fk } of fks) {
    plans.set(fkKey(table, fk.name), {
      onDelete: fk.onDelete === 'RESTRICT' ? 'NO ACTION' : fk.onDelete,
      onUpdate: fk.onUpdate === 'RESTRICT' ? 'NO ACTION' : fk.onUpdate,
      downgrades: [],
    });
  }

  for (const rule of ['onDelete', 'onUpdate'] as const) {
    const children = new Map<string, string[]>(); // pai -> filhos (arestas aceitas)
    const parentsOf = new Map<string, string[]>(); // filho -> pais
    const reach = (start: string, graph: Map<string, string[]>): Set<string> => {
      const seen = new Set<string>([start]);
      const stack = [start];
      while (stack.length > 0) {
        const node = stack.pop()!;
        for (const next of graph.get(node) ?? []) {
          if (!seen.has(next)) {
            seen.add(next);
            stack.push(next);
          }
        }
      }
      return seen;
    };

    for (const { table, fk } of fks) {
      const plan = plans.get(fkKey(table, fk.name))!;
      const action = plan[rule];
      if (!isCascading(action)) continue;
      const parent = fk.referencedTable;
      const child = table;
      let reason: string | null = null;
      if (parent === child) {
        reason = `auto-referencia em ${child} (ciclo)`;
      } else {
        const ancestors = reach(parent, parentsOf); // inclui o próprio pai
        if (ancestors.has(child)) {
          reason = `ciclo de cascata ${child} -> ... -> ${parent} -> ${child}`;
        } else {
          const descendants = reach(child, children); // inclui o próprio filho
          for (const ancestor of ancestors) {
            const reachable = reach(ancestor, children);
            const hit = [...descendants].find((d) => reachable.has(d));
            if (hit) {
              reason = `caminho de cascata multiplo de ${ancestor} ate ${hit}`;
              break;
            }
          }
        }
      }
      if (reason) {
        plan.downgrades.push({ rule, from: action, reason });
        plan[rule] = 'NO ACTION';
        continue;
      }
      children.set(parent, [...(children.get(parent) ?? []), child]);
      parentsOf.set(child, [...(parentsOf.get(child) ?? []), parent]);
    }
  }
  return plans;
}

export function sqlRule(rule: 'onDelete' | 'onUpdate'): string {
  return rule === 'onDelete' ? 'ON DELETE' : 'ON UPDATE';
}

export function lastMigration(catalog: SchemaCatalog): string {
  return catalog.migrations.length > 0 ? catalog.migrations[catalog.migrations.length - 1] : '(nenhuma)';
}

export function findTable(catalog: SchemaCatalog | CatalogTable[], name: string): CatalogTable | undefined {
  const tables = Array.isArray(catalog) ? catalog : catalog.tables;
  return tables.find((t) => t.name === name);
}

/** Conjuntos de colunas referenciados por FKs, por tabela-pai (chave: colunas unidas por ","). */
export function referencedColumnSets(tables: CatalogTable[]): Map<string, Set<string>> {
  const map = new Map<string, Set<string>>();
  for (const table of tables) {
    for (const fk of table.foreignKeys) {
      const set = map.get(fk.referencedTable) ?? new Set<string>();
      set.add([...fk.referencedColumns].sort(compareText).join(','));
      map.set(fk.referencedTable, set);
    }
  }
  return map;
}

/** true se as colunas formam a PK ou um índice único sem prefixo na tabela-pai. */
export function hasUniqueKeyOn(table: CatalogTable, columns: string[]): boolean {
  const key = [...columns].sort(compareText).join(',');
  if (table.primaryKey && [...table.primaryKey].sort(compareText).join(',') === key) return true;
  return table.indexes.some(
    (idx) => idx.unique && !idx.prefixLengths && [...idx.columns].sort(compareText).join(',') === key,
  );
}

/** Avisos comuns de FK (independentes do dialeto de destino). */
export function foreignKeyWarnings(tables: CatalogTable[]): string[] {
  const warnings: string[] = [];
  for (const table of tables) {
    for (const fk of table.foreignKeys) {
      const parent = findTable(tables, fk.referencedTable);
      if (!parent) {
        warnings.push(`FK ${table.name}.${fk.name} referencia ${fk.referencedTable}, que nao esta no catalogo.`);
      } else if (!hasUniqueKeyOn(parent, fk.referencedColumns)) {
        warnings.push(
          `FK ${table.name}.${fk.name} referencia ${fk.referencedTable}(${fk.referencedColumns.join(', ')}) sem PK/UNIQUE: SQL Server e Postgres recusam.`,
        );
      }
    }
  }
  return warnings;
}

/** Monta o texto do arquivo .sql a partir do script. */
export function renderScriptFile(script: DdlScript, header: string[]): string {
  const out: string[] = [];
  const rule = `-- ${'='.repeat(74)}`;
  out.push(rule);
  for (const line of header) out.push(line ? `-- ${line}` : '--');
  if (script.warnings.length > 0) {
    out.push('--');
    out.push(`-- AVISOS DE PORTABILIDADE (${script.warnings.length}):`);
    for (const warning of script.warnings) out.push(`--   * ${warning}`);
  }
  out.push(rule);
  const titles: Record<DdlSection, string> = {
    preamble: 'Preparacao',
    tables: 'Tabelas (ordem topologica: pais antes dos filhos)',
    foreignKeys: 'Chaves estrangeiras',
    indexes: 'Indices',
    comments: 'Comentarios',
    epilogue: 'Finalizacao',
  };
  let current: DdlSection | null = null;
  for (const statement of script.statements) {
    if (statement.section !== current) {
      current = statement.section;
      out.push('');
      out.push(`-- ---- ${titles[current]} ${'-'.repeat(Math.max(4, 66 - titles[current].length))}`);
    }
    if (statement.section === 'tables' || (statement.notes && statement.notes.length > 0)) out.push('');
    for (const note of statement.notes ?? []) out.push(`-- ${note}`);
    if (statement.sql) out.push(`${statement.sql}${statement.terminator ?? ';'}`);
  }
  return `${out.join('\n')}\n`;
}

/** Comandos que o create.ts executa (sem os exclusivos de arquivo e sem blocos só de comentário). */
export function executableStatements(script: DdlScript): string[] {
  return script.statements.filter((s) => !s.fileOnly && s.sql.trim() !== '').map((s) => s.sql);
}
