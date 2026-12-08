/**
 * Tipos do catálogo canônico de schema (catalog.json).
 *
 * O catálogo descreve a estrutura do banco de forma independente de SGBD:
 * tabelas, colunas (com tipo portável), PK, FKs, índices, CHECKs e a lista de
 * migrations Knex aplicadas. Ele é GERADO por `npm run db:schema:snapshot`
 * (introspecção somente leitura do MySQL) e consumido pelos geradores de DDL
 * (MySQL / SQL Server / PostgreSQL), pelo `db:schema:check` e pelo
 * `db:schema:create`. Veja README.md nesta pasta.
 */

export const CATALOG_FORMAT_VERSION = 1;

/** Tabelas internas do Knex que nunca entram no catálogo. */
export const EXCLUDED_TABLES: readonly string[] = ['knex_migrations', 'knex_migrations_lock'];

/**
 * Tipo portável de coluna. A tradução para cada SGBD fica em generators/*.
 * - boolean = tinyint(1) no MySQL
 * - integer = int; string = varchar(length); uuid = char(36) (convenção Knex)
 */
export type PortableType =
  | 'boolean'
  | 'tinyint'
  | 'smallint'
  | 'mediumint'
  | 'integer'
  | 'bigint'
  | 'decimal'
  | 'float'
  | 'double'
  | 'bit'
  | 'char'
  | 'string'
  | 'uuid'
  | 'tinytext'
  | 'text'
  | 'mediumtext'
  | 'longtext'
  | 'enum'
  | 'set'
  | 'json'
  | 'date'
  | 'datetime'
  | 'timestamp'
  | 'time'
  | 'year'
  | 'binary'
  | 'varbinary'
  | 'tinyblob'
  | 'blob'
  | 'mediumblob'
  | 'longblob'
  | 'unknown';

/** Valor default de coluna, em forma portável. */
export type ColumnDefault =
  | { kind: 'string'; value: string }
  /** Número guardado como texto para não perder representação (ex.: "0.00"). */
  | { kind: 'number'; value: string }
  | { kind: 'boolean'; value: boolean }
  | { kind: 'currentTimestamp' }
  /** Expressão MySQL sem equivalente portável conhecido (ex.: uuid()). */
  | { kind: 'expression'; value: string };

/** Condição simples usada na forma portável de colunas geradas. */
export interface NonNullCondition {
  column: string;
  op: 'isNull' | 'isNotNull' | 'eq';
  value?: string | number;
}

/**
 * Coluna gerada (GENERATED ALWAYS AS ...).
 * `expression` é a expressão MySQL normalizada. Quando a expressão tem a forma
 * `CASE WHEN <c1> AND <c2> ... THEN <valor> ELSE NULL END` (padrão usado para
 * unique com soft delete), `nonNullWhen` + `value` trazem a forma portável,
 * usada no SQL Server para criar índice único FILTRADO equivalente.
 */
export interface GeneratedColumn {
  stored: boolean;
  expression: string;
  nonNullWhen?: NonNullCondition[];
  value?: string | number;
}

export interface CatalogColumn {
  name: string;
  type: PortableType;
  /** char/string/binary/varbinary/bit */
  length?: number;
  /** decimal/float/double: precisão; datetime/timestamp/time: casas fracionárias (fsp) */
  precision?: number;
  /** decimal/float/double */
  scale?: number;
  /** enum/set */
  values?: string[];
  unsigned: boolean;
  nullable: boolean;
  default: ColumnDefault | null;
  autoIncrement: boolean;
  /** MySQL `ON UPDATE CURRENT_TIMESTAMP` (sem equivalente no SQL Server/Postgres). */
  onUpdate?: 'currentTimestamp';
  generated?: GeneratedColumn;
  comment: string | null;
  /** COLUMN_TYPE original do MySQL (referência e conferência de ida e volta). */
  nativeType: string;
}

export interface CatalogIndex {
  name: string;
  unique: boolean;
  /**
   * Colunas na ordem do índice. Partes funcionais (MySQL 8 functional key
   * parts) aparecem como "(expressão)".
   */
  columns: string[];
  /** Índice com prefixo no MySQL: coluna -> nº de caracteres. */
  prefixLengths?: Record<string, number>;
  /** Colunas em ordem decrescente. */
  descending?: string[];
  /** Ausente = btree comum. */
  type?: 'fulltext' | 'spatial';
}

export type ReferentialAction = 'CASCADE' | 'SET NULL' | 'SET DEFAULT' | 'RESTRICT' | 'NO ACTION';

export interface CatalogForeignKey {
  name: string;
  columns: string[];
  referencedTable: string;
  referencedColumns: string[];
  onDelete: ReferentialAction;
  onUpdate: ReferentialAction;
}

export interface CatalogCheck {
  name: string;
  /** Expressão MySQL normalizada (sem introdutores de charset). */
  expression: string;
  /** Presente apenas quando o CHECK não é aplicado (NOT ENFORCED). */
  enforced?: boolean;
}

export interface CatalogTable {
  name: string;
  comment: string | null;
  primaryKey: string[] | null;
  columns: CatalogColumn[];
  indexes: CatalogIndex[];
  foreignKeys: CatalogForeignKey[];
  checks: CatalogCheck[];
  /** Opções específicas do MySQL de origem. */
  mysql?: { engine: string | null; collation: string | null };
}

export interface CatalogSource {
  client: 'mysql';
  serverVersion: string;
  database: string;
  charset: string | null;
  collation: string | null;
}

export interface CatalogMeta {
  generatedAt: string;
  generatedBy: string;
  source: CatalogSource;
}

export interface CatalogSummary {
  tables: number;
  columns: number;
  foreignKeys: number;
  indexes: number;
  uniqueIndexes: number;
  checks: number;
  migrations: number;
}

export interface SchemaCatalog {
  formatVersion: number;
  meta: CatalogMeta;
  summary: CatalogSummary;
  /** Migrations aplicadas (knex_migrations.name), em ordem alfabética. */
  migrations: string[];
  tables: CatalogTable[];
}
