/**
 * Catálogo de schema (backend/src/database/schema) — testes sem banco.
 *
 * (a) Trava da rotina: toda migration da pasta precisa constar do catalog.json
 *     (migration nova sem `npm run db:schema:snapshot` reprova aqui).
 * (b) generated/*.sql precisam bater com o que os geradores produzem.
 * (c) Geradores com um catálogo pequeno: ordem, tipos, enum/CHECK, índice
 *     único filtrado e rebaixamento de cascata do SQL Server.
 */
import fs from 'fs';
import {
  loadCatalog,
  normalizeNewlines,
  serializeCatalog,
} from '../database/schema/catalog-io';
import { escapeForKnexRaw, isSameDatabase, normalizeClient } from '../database/schema/create';
import { diffCatalogs } from '../database/schema/diff';
import { normalizeMysqlExpression, parseNonNullWhen } from '../database/schema/expressions';
import {
  DIALECTS,
  executableStatements,
  generateDdl,
  generatedDdlPath,
  mssqlColumnType,
  mysqlColumnType,
  planSqlServerCascades,
  renderDdlFile,
  sortTablesTopologically,
} from '../database/schema/generators';
import { CATALOG_PATH, listMigrationFiles, migrationBaseName, migrationsMissingFromCatalog } from '../database/schema/paths';
import type {
  CatalogColumn,
  CatalogTable,
  SchemaCatalog,
} from '../database/schema/types';

// ── Helpers para o catálogo de exemplo ──────────────────────────────────────

function col(name: string, partial: Partial<CatalogColumn> = {}): CatalogColumn {
  return {
    name,
    type: 'integer',
    unsigned: false,
    nullable: false,
    default: null,
    autoIncrement: false,
    comment: null,
    nativeType: 'int',
    ...partial,
  };
}

const idCol = () => col('id', { unsigned: true, autoIncrement: true, nativeType: 'int unsigned' });
const fkCol = (name: string, nullable = false) => col(name, { unsigned: true, nullable, nativeType: 'int unsigned' });

function table(name: string, partial: Partial<CatalogTable>): CatalogTable {
  return {
    name,
    comment: null,
    primaryKey: ['id'],
    columns: [idCol()],
    indexes: [],
    foreignKeys: [],
    checks: [],
    ...partial,
  };
}

function catalogOf(tables: CatalogTable[], migrations: string[] = ['20260101000000_exemplo.ts']): SchemaCatalog {
  return {
    formatVersion: 1,
    meta: {
      generatedAt: '2026-01-01T00:00:00.000Z',
      generatedBy: 'teste',
      source: { client: 'mysql', serverVersion: '8.4.0', database: 'exemplo', charset: 'utf8mb4', collation: 'utf8mb4_0900_ai_ci' },
    },
    summary: { tables: 0, columns: 0, foreignKeys: 0, indexes: 0, uniqueIndexes: 0, checks: 0, migrations: 0 },
    migrations,
    tables,
  };
}

/**
 * empresas <- usuarios <- pedidos, e pedidos -> empresas direto (CASCADE nos
 * três: dois caminhos empresas -> pedidos), pedidos.pedido_pai_id auto-ref
 * com SET NULL. Nomes escolhidos para a ordem alfabética (empresas, pedidos,
 * usuarios) diferir da topológica (empresas, usuarios, pedidos).
 */
function sampleCatalog(): SchemaCatalog {
  const empresas = table('empresas', {
    columns: [
      idCol(),
      col('nome', { type: 'string', length: 100, nativeType: 'varchar(100)' }),
      col('cnpj', { type: 'string', length: 18, nullable: true, nativeType: 'varchar(18)' }),
      col('status', {
        type: 'enum',
        values: ['ATIVO', 'INATIVO'],
        default: { kind: 'string', value: 'ATIVO' },
        nativeType: "enum('ATIVO','INATIVO')",
      }),
      col('ativo', { type: 'boolean', default: { kind: 'boolean', value: true }, nativeType: 'tinyint(1)' }),
      col('valor', { type: 'decimal', precision: 14, scale: 2, nullable: true, nativeType: 'decimal(14,2)' }),
      col('dados', { type: 'json', nullable: true, nativeType: 'json' }),
      col('foto', { type: 'mediumblob', nullable: true, nativeType: 'mediumblob' }),
      col('criado_em', { type: 'timestamp', precision: 0, default: { kind: 'currentTimestamp' }, nativeType: 'timestamp' }),
      col('atualizado_em', {
        type: 'datetime',
        precision: 0,
        nullable: true,
        default: { kind: 'currentTimestamp' },
        onUpdate: 'currentTimestamp',
        nativeType: 'datetime',
      }),
    ],
    indexes: [{ name: 'ux_empresas_cnpj', unique: true, columns: ['cnpj'] }],
  });
  const usuarios = table('usuarios', {
    columns: [idCol(), fkCol('empresa_id')],
    foreignKeys: [
      {
        name: 'usuarios_empresa_id_foreign',
        columns: ['empresa_id'],
        referencedTable: 'empresas',
        referencedColumns: ['id'],
        onDelete: 'CASCADE',
        onUpdate: 'RESTRICT',
      },
    ],
  });
  const pedidos = table('pedidos', {
    columns: [
      idCol(),
      fkCol('empresa_id'),
      fkCol('usuario_id'),
      fkCol('pedido_pai_id', true),
      col('numero', { type: 'string', length: 30, nativeType: 'varchar(30)' }),
      col('deleted_at', { type: 'timestamp', precision: 0, nullable: true, nativeType: 'timestamp' }),
      col('ativo_key', {
        type: 'tinyint',
        nullable: true,
        nativeType: 'tinyint',
        generated: {
          stored: true,
          expression: '(case when (`deleted_at` is null) then 1 else NULL end)',
          nonNullWhen: [{ column: 'deleted_at', op: 'isNull' }],
          value: 1,
        },
      }),
    ],
    indexes: [{ name: 'ux_pedidos_numero', unique: true, columns: ['empresa_id', 'numero', 'ativo_key'] }],
    foreignKeys: [
      { name: 'pedidos_usuario_id_foreign', columns: ['usuario_id'], referencedTable: 'usuarios', referencedColumns: ['id'], onDelete: 'CASCADE', onUpdate: 'NO ACTION' },
      { name: 'pedidos_empresa_id_foreign', columns: ['empresa_id'], referencedTable: 'empresas', referencedColumns: ['id'], onDelete: 'CASCADE', onUpdate: 'NO ACTION' },
      { name: 'pedidos_pedido_pai_id_foreign', columns: ['pedido_pai_id'], referencedTable: 'pedidos', referencedColumns: ['id'], onDelete: 'SET NULL', onUpdate: 'NO ACTION' },
    ],
  });
  return catalogOf([pedidos, usuarios, empresas]);
}

const sqlOf = (catalog: SchemaCatalog, dialect: 'mysql' | 'mssql' | 'postgres') => executableStatements(generateDdl(catalog, dialect));

// ── (a) e (b): catálogo real versionado ─────────────────────────────────────

describe('catalog.json versionado', () => {
  const catalog = loadCatalog();

  it('(a) toda migration da pasta consta do catálogo (rode npm run db:schema:snapshot)', () => {
    const missing = migrationsMissingFromCatalog(catalog.migrations);
    expect(missing).toEqual([]);
  });

  it('não lista migration que não existe mais na pasta', () => {
    const files = new Set(listMigrationFiles().map(migrationBaseName));
    expect(catalog.migrations.filter((m) => !files.has(migrationBaseName(m)))).toEqual([]);
  });

  it('está em formato canônico (gerado, não editado à mão)', () => {
    const text = normalizeNewlines(fs.readFileSync(CATALOG_PATH, 'utf8'));
    expect(serializeCatalog(catalog)).toBe(text);
  });

  it.each(DIALECTS.map((d) => [d]))('(b) generated/%s.sql bate com o gerador', (dialect) => {
    const file = generatedDdlPath(dialect);
    expect(fs.existsSync(file)).toBe(true);
    const onDisk = normalizeNewlines(fs.readFileSync(file, 'utf8'));
    expect(onDisk === renderDdlFile(catalog, dialect)).toBe(true);
  });

  it('o tipo portável reproduz exatamente o tipo MySQL de origem (ida e volta)', () => {
    const mismatches = catalog.tables.flatMap((t) =>
      t.columns.filter((c) => mysqlColumnType(c) !== c.nativeType).map((c) => `${t.name}.${c.name}: ${mysqlColumnType(c)} != ${c.nativeType}`),
    );
    expect(mismatches).toEqual([]);
  });

  it('exclui as tabelas internas do Knex e tem PK em todas as tabelas', () => {
    const names = catalog.tables.map((t) => t.name);
    expect(names).not.toContain('knex_migrations');
    expect(names).not.toContain('knex_migrations_lock');
    expect(catalog.tables.filter((t) => !t.primaryKey).map((t) => t.name)).toEqual([]);
  });

  it('no SQL Server os dois lados de cada FK têm o mesmo tipo', () => {
    const problems: string[] = [];
    for (const t of catalog.tables) {
      for (const fk of t.foreignKeys) {
        const parent = catalog.tables.find((p) => p.name === fk.referencedTable)!;
        fk.columns.forEach((c, i) => {
          const child = t.columns.find((x) => x.name === c)!;
          const ref = parent.columns.find((x) => x.name === fk.referencedColumns[i])!;
          if (mssqlColumnType(child) !== mssqlColumnType(ref)) problems.push(`${t.name}.${fk.name}`);
        });
      }
    }
    expect(problems).toEqual([]);
  });
});

// ── (c) geradores com catálogo de exemplo ───────────────────────────────────

describe('geradores de DDL (catálogo de exemplo)', () => {
  const catalog = sampleCatalog();

  it('ordena tabelas topologicamente (pais antes dos filhos)', () => {
    expect(sortTablesTopologically(catalog.tables).order).toEqual(['empresas', 'usuarios', 'pedidos']);
  });

  it.each(['mysql', 'mssql', 'postgres'] as const)('%s: CREATE TABLE em ordem e FKs só depois de todas as tabelas', (dialect) => {
    const statements = sqlOf(catalog, dialect);
    const creates = statements.map((s, i) => [s, i] as const).filter(([s]) => s.startsWith('CREATE TABLE'));
    expect(creates.map(([s]) => /CREATE TABLE (?:\[dbo\]\.)?[`"[](\w+)/.exec(s)![1])).toEqual(['empresas', 'usuarios', 'pedidos']);
    const lastCreate = Math.max(...creates.map(([, i]) => i));
    const fkIdx = statements.map((s, i) => (s.includes('FOREIGN KEY') ? i : -1)).filter((i) => i >= 0);
    expect(fkIdx).toHaveLength(4); // 1 em usuarios + 3 em pedidos
    expect(Math.min(...fkIdx)).toBeGreaterThan(lastCreate);
    if (dialect !== 'mysql') {
      const idxIdx = statements.map((s, i) => (/^CREATE (UNIQUE )?(NONCLUSTERED )?INDEX/.test(s) ? i : -1)).filter((i) => i >= 0);
      expect(Math.min(...idxIdx)).toBeGreaterThan(Math.max(...fkIdx));
    }
  });

  it('SQL Server: mapeamento de tipos, defaults e comentários de ON UPDATE', () => {
    const sql = sqlOf(catalog, 'mssql').join('\n');
    expect(sql).toContain('[id] int IDENTITY(1,1) NOT NULL');
    expect(sql).toContain('[nome] nvarchar(100) NOT NULL');
    expect(sql).toContain('[ativo] bit NOT NULL CONSTRAINT [DF_empresas_ativo] DEFAULT (1)');
    expect(sql).toContain('[valor] decimal(14,2) NULL');
    expect(sql).toContain('[dados] nvarchar(max) NULL');
    expect(sql).toContain('CHECK (ISJSON([dados]) = 1)');
    expect(sql).toContain('[foto] varbinary(max) NULL');
    expect(sql).toContain('[criado_em] datetime2(0) NOT NULL CONSTRAINT [DF_empresas_criado_em] DEFAULT (SYSDATETIME())');
    expect(sql).toMatch(/\[atualizado_em\] datetime2\(0\) NULL .*-- MySQL ON UPDATE CURRENT_TIMESTAMP/);
    expect(sql).toContain('CONSTRAINT [PK_empresas] PRIMARY KEY CLUSTERED ([id])');
    expect(sql).toContain('[ativo_key] AS (CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END) PERSISTED');
    expect(sql).not.toMatch(/unsigned/i);
  });

  it('SQL Server: enum vira nvarchar + CHECK IN (...)', () => {
    const sql = sqlOf(catalog, 'mssql').join('\n');
    expect(sql).toContain('[status] nvarchar(7) NOT NULL CONSTRAINT [DF_empresas_status] DEFAULT (N\'ATIVO\')');
    expect(sql).toContain("CONSTRAINT [CK_empresas_status] CHECK ([status] IN (N'ATIVO', N'INATIVO'))");
  });

  it('SQL Server: UNIQUE em coluna anulável vira índice único filtrado', () => {
    const sql = sqlOf(catalog, 'mssql');
    expect(sql).toContain('CREATE UNIQUE NONCLUSTERED INDEX [ux_empresas_cnpj] ON [dbo].[empresas] ([cnpj]) WHERE [cnpj] IS NOT NULL');
    // coluna gerada CASE WHEN ... é trocada pelo filtro equivalente
    expect(sql).toContain(
      'CREATE UNIQUE NONCLUSTERED INDEX [ux_pedidos_numero] ON [dbo].[pedidos] ([empresa_id], [numero]) WHERE [deleted_at] IS NULL',
    );
  });

  it('SQL Server: rebaixa cascata múltipla e auto-referência para NO ACTION, com aviso', () => {
    const plan = planSqlServerCascades(catalog.tables);
    expect(plan.get('usuarios.usuarios_empresa_id_foreign')).toMatchObject({ onDelete: 'CASCADE', onUpdate: 'NO ACTION', downgrades: [] });
    expect(plan.get('pedidos.pedidos_empresa_id_foreign')).toMatchObject({ onDelete: 'CASCADE', downgrades: [] });
    const viaUsuario = plan.get('pedidos.pedidos_usuario_id_foreign')!;
    expect(viaUsuario.onDelete).toBe('NO ACTION');
    expect(viaUsuario.downgrades[0]).toMatchObject({ rule: 'onDelete', from: 'CASCADE' });
    expect(viaUsuario.downgrades[0].reason).toMatch(/multiplo/);
    const selfRef = plan.get('pedidos.pedidos_pedido_pai_id_foreign')!;
    expect(selfRef.onDelete).toBe('NO ACTION');
    expect(selfRef.downgrades[0].reason).toMatch(/auto-referencia/);

    const script = generateDdl(catalog, 'mssql');
    expect(script.warnings.filter((w) => w.includes('rebaixado para NO ACTION'))).toHaveLength(2);
    const text = renderDdlFile(catalog, 'mssql');
    expect(text).toContain('-- AVISO: ON DELETE CASCADE do MySQL rebaixado para NO ACTION');
    expect(text).toContain('[pedidos_usuario_id_foreign] FOREIGN KEY ([usuario_id]) REFERENCES [dbo].[usuarios] ([id]) ON DELETE NO ACTION');
    // RESTRICT não existe no SQL Server
    expect(text).toContain('[usuarios_empresa_id_foreign] FOREIGN KEY ([empresa_id]) REFERENCES [dbo].[empresas] ([id]) ON DELETE CASCADE ON UPDATE NO ACTION');
  });

  it('SQL Server: ciclo de CASCADE entre duas tabelas é rebaixado', () => {
    const a = table('a', {
      columns: [idCol(), fkCol('b_id', true)],
      foreignKeys: [{ name: 'a_b_fk', columns: ['b_id'], referencedTable: 'b', referencedColumns: ['id'], onDelete: 'CASCADE', onUpdate: 'NO ACTION' }],
    });
    const b = table('b', {
      columns: [idCol(), fkCol('a_id', true)],
      foreignKeys: [{ name: 'b_a_fk', columns: ['a_id'], referencedTable: 'a', referencedColumns: ['id'], onDelete: 'CASCADE', onUpdate: 'NO ACTION' }],
    });
    const plan = planSqlServerCascades([a, b]);
    const downgraded = [...plan.values()].filter((p) => p.downgrades.length > 0);
    expect(downgraded).toHaveLength(1);
    expect(downgraded[0].downgrades[0].reason).toMatch(/ciclo/);
  });

  it('MySQL: recria tipos nativos, índices dentro do CREATE TABLE e mantém RESTRICT', () => {
    const sql = sqlOf(catalog, 'mysql').join('\n');
    expect(sql).toContain('`id` int unsigned NOT NULL AUTO_INCREMENT');
    expect(sql).toContain("`status` enum('ATIVO','INATIVO') NOT NULL DEFAULT 'ATIVO'");
    expect(sql).toContain('`atualizado_em` datetime NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP');
    expect(sql).toContain('UNIQUE KEY `ux_empresas_cnpj` (`cnpj`)');
    expect(sql).toContain('GENERATED ALWAYS AS ((case when (`deleted_at` is null) then 1 else NULL end)) STORED');
    expect(sql).toContain('ON DELETE CASCADE ON UPDATE RESTRICT');
  });

  it('Postgres: identity, boolean, jsonb, timestamptz, enum com CHECK', () => {
    const sql = sqlOf(catalog, 'postgres').join('\n');
    expect(sql).toContain('"id" integer NOT NULL GENERATED BY DEFAULT AS IDENTITY');
    expect(sql).toContain('"ativo" boolean NOT NULL DEFAULT TRUE');
    expect(sql).toContain('"dados" jsonb NULL');
    expect(sql).toContain('"criado_em" timestamptz(0) NOT NULL DEFAULT CURRENT_TIMESTAMP');
    expect(sql).toContain('"atualizado_em" timestamp(0) NULL');
    expect(sql).toContain('"foto" bytea NULL');
    expect(sql).toContain('CHECK ("status" IN (\'ATIVO\', \'INATIVO\'))');
    expect(sql).toContain('ON DELETE SET NULL ON UPDATE NO ACTION');
    expect(sql).toContain('ON UPDATE RESTRICT');
  });

  it('geração é determinística e independe da ordem de entrada', () => {
    const shuffled = sampleCatalog();
    shuffled.tables.reverse();
    for (const dialect of DIALECTS) {
      expect(renderDdlFile(shuffled, dialect)).toBe(renderDdlFile(catalog, dialect));
    }
  });
});

describe('expressões MySQL', () => {
  it('normaliza escapes e introdutores de charset do information_schema', () => {
    expect(normalizeMysqlExpression("(`situacao` = _utf8mb4\\'ATIVO\\')")).toBe("(`situacao` = 'ATIVO')");
  });

  it('reconhece CASE WHEN ... THEN 1 ELSE NULL END com AND', () => {
    expect(
      parseNonNullWhen("(case when ((`deleted_at` is null) and (`situacao` = _utf8mb4\\'ATIVO\\') and (`ativo` = 1)) then 1 else NULL end)"),
    ).toEqual({
      nonNullWhen: [
        { column: 'deleted_at', op: 'isNull' },
        { column: 'situacao', op: 'eq', value: 'ATIVO' },
        { column: 'ativo', op: 'eq', value: 1 },
      ],
      value: 1,
    });
  });

  it('recusa formas que não sabe traduzir para filtro', () => {
    expect(parseNonNullWhen('(case when ((`a` is null) or (`b` = 1)) then 1 else NULL end)')).toBeNull();
    expect(parseNonNullWhen('(`a` + 1)')).toBeNull();
  });
});

describe('diff banco x catálogo', () => {
  it('lista tabela/coluna/índice/FK/migration a mais, a menos ou diferente', () => {
    const expected = sampleCatalog();
    const actual = sampleCatalog();
    const empresas = actual.tables.find((t) => t.name === 'empresas')!;
    empresas.columns.find((c) => c.name === 'nome')!.nullable = true;
    empresas.indexes.push({ name: 'idx_extra', unique: false, columns: ['nome'] });
    actual.tables.find((t) => t.name === 'usuarios')!.foreignKeys = [];
    actual.tables = actual.tables.filter((t) => t.name !== 'pedidos');
    actual.migrations = [...actual.migrations, '20260202000000_nova.ts'];

    const diffs = diffCatalogs(expected, actual);
    const keys = diffs.map((d) => `${d.object}:${d.change}:${d.table ?? ''}.${d.name}`);
    expect(keys).toEqual(
      expect.arrayContaining([
        'column:different:empresas.nome',
        'index:onlyInDatabase:empresas.idx_extra',
        'foreignKey:onlyInCatalog:usuarios.usuarios_empresa_id_foreign',
        'table:onlyInCatalog:pedidos.pedidos',
        'migration:onlyInDatabase:.20260202000000_nova',
      ]),
    );
    expect(diffs.find((d) => d.name === 'nome')!.detail).toContain('nullable');
    expect(diffCatalogs(expected, sampleCatalog())).toEqual([]);
  });
});

describe('salvaguardas do db:schema:create', () => {
  it('normaliza o cliente de destino', () => {
    expect(normalizeClient('sqlserver')).toBe('mssql');
    expect(normalizeClient('MSSQL')).toBe('mssql');
    expect(normalizeClient('postgresql')).toBe('postgres');
    expect(normalizeClient('mysql2')).toBe('mysql');
    expect(normalizeClient('oracle')).toBeNull();
  });

  it('detecta quando o destino é o próprio banco atual', () => {
    const source = { host: '127.0.0.1', port: 3306, database: 'base_instalada_auth' };
    expect(isSameDatabase({ dialect: 'mysql', host: 'localhost', port: 3306, database: 'BASE_INSTALADA_AUTH' }, source)).toBe(true);
    expect(isSameDatabase({ dialect: 'mysql', host: 'localhost', port: 3306, database: 'outro' }, source)).toBe(false);
    expect(isSameDatabase({ dialect: 'mssql', host: 'localhost', port: 3306, database: 'base_instalada_auth' }, source)).toBe(false);
  });

  it('escapa "?" para o Knex não tratar como binding em mssql/pg', () => {
    expect(escapeForKnexRaw("DEFAULT (N'?')", 'mssql')).toBe("DEFAULT (N'\\?')");
    expect(escapeForKnexRaw("DEFAULT '?'", 'mysql')).toBe("DEFAULT '?'");
  });
});
