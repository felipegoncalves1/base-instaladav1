// Gera as entidades (Domain) e os mapeamentos Fluent API (Data/Map) a partir do catálogo de schema do Node:
//   catalog.json  (tipos, nulos, defaults, enums, comentários)
//   generated/mssql.sql  (DDL SQL Server exato: índices filtrados, FKs, CHECKs, colunas computadas)
//
// Uso (na pasta backend-dotnet):  node tools/catalog-to-ef/generate.mjs --catalog <catalog.json> --mssql <mssql.sql>
//
// Foi usado para o mapeamento inicial (fase 1). Depois disso, as entidades e os mapeamentos são código normal: edite à
// mão; rodar de novo SOBRESCREVE os arquivos gerados (as regras de negócio ficam em arquivos parciais separados).
// Somente leitura sobre os arquivos de origem.
// APOSENTADO na B15 parte 2 (ADR-043): o backend Node (backend/) foi desligado e as entidades e os mapeamentos evoluem à mão desde o B01 (rodar de novo apagaria o que as histórias
// acrescentaram). Sem os caminhos explícitos dos arquivos de
// origem, o script só explica e sai (código 2) — veja tools/README.md.

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, '..', '..');
const arg = (name, fallback) => {
  const i = process.argv.indexOf(`--${name}`);
  return i > 0 ? process.argv[i + 1] : fallback;
};
const catalogPath = arg('catalog');
const mssqlPath = arg('mssql');
if (!catalogPath || !mssqlPath) {
  console.error('Aposentado (B15 parte 2, ADR-043): o mapeamento EF é mantido à mão e pelas migrations; veja tools/README.md.');
  process.exit(2);
}

const catalog = JSON.parse(fs.readFileSync(catalogPath, 'utf8'));
let mssql = fs.readFileSync(mssqlPath, 'utf8').replace(/\r\n/g, '\n');

// ── Migrations do Node ainda não aplicadas (pending/): só o que ainda não está no catálogo ──────────────────────────
// OPCIONAL: usado na fase 1 com o banco fora do ar; as migrations foram aplicadas em 27/11 (batch 24) e o overlay apagado.
// Para usar de novo: tools/catalog-to-ef/pending/catalog-overlay.json ({ addColumns, addTables }) + mssql-overlay.sql.
const pendingDir = path.join(here, 'pending');
const hasOverlay = fs.existsSync(path.join(pendingDir, 'catalog-overlay.json'));
const overlay = hasOverlay ? JSON.parse(fs.readFileSync(path.join(pendingDir, 'catalog-overlay.json'), 'utf8')) : { addColumns: {}, addTables: [] };
const overlaySql = hasOverlay ? fs.readFileSync(path.join(pendingDir, 'mssql-overlay.sql'), 'utf8').replace(/\r\n/g, '\n') : '';
const pendingApplied = [];
for (const [tableName, columns] of Object.entries(overlay.addColumns)) {
  const table = catalog.tables.find((t) => t.name === tableName);
  for (const col of columns) {
    if (table.columns.some((c) => c.name === col.name)) continue;
    table.columns.push(col);
    pendingApplied.push(`${tableName}.${col.name}`);
  }
}
for (const table of overlay.addTables) {
  if (catalog.tables.some((t) => t.name === table.name)) continue;
  catalog.tables.push(table);
  pendingApplied.push(table.name);
}
catalog.tables.sort((a, b) => (a.name < b.name ? -1 : a.name > b.name ? 1 : 0));
// Junta ao mssql.sql os comandos do overlay que ainda não existem nele (tabelas, FKs e índices por nome).
for (const statement of overlaySql.split(/;\n/).map((s) => s.replace(/^(--.*\n|\n)+/, '').trim()).filter(Boolean)) {
  const name = /CREATE TABLE \[dbo\]\.\[(\w+)\]|ADD CONSTRAINT \[([^\]]+)\]|INDEX \[([^\]]+)\]/.exec(statement);
  const addColumn = /^ALTER TABLE \[dbo\]\.\[(\w+)\] ADD (\[(\w+)\] .*)$/.exec(statement);
  if (addColumn) {
    // Coluna acrescentada: vira uma linha do CREATE TABLE da tabela (a conferência de tipo usa essas linhas).
    const block = new RegExp(`CREATE TABLE \\[dbo\\]\\.\\[${addColumn[1]}\\] \\(\\n[\\s\\S]*?\\n\\);`).exec(mssql)?.[0] ?? '';
    if (block.includes(`\n    [${addColumn[3]}] `)) continue;
    mssql = mssql.replace(new RegExp(`(CREATE TABLE \\[dbo\\]\\.\\[${addColumn[1]}\\] \\(\\n)`), `$1    ${addColumn[2]},\n`);
    continue;
  }
  const key = name?.[1] ?? name?.[2] ?? name?.[3];
  if (key && mssql.includes(`[${key}]`) && !statement.startsWith('CREATE TABLE')) continue;
  if (name?.[1] && mssql.includes(`CREATE TABLE [dbo].[${name[1]}]`)) continue;
  mssql += `\n${statement};\n`;
}

// ── Nomes das classes e módulos (pasta/namespace) por tabela ────────────────────────────────────────────────────────
const TABLES = {
  approval_requests: ['ApprovalRequest', 'Acesso'],
  approval_tokens: ['ApprovalToken', 'Acesso'],
  ativos: ['Ativo', 'Ativos'],
  attachments: ['Attachment', 'Anexos'],
  audit_logs: ['AuditLog', 'Auditoria'],
  base_instalada_ciclos: ['BaseInstaladaCiclo', 'Ciclos'],
  business_units: ['BusinessUnit', 'Acesso'],
  ciclo_status_history: ['CicloStatusHistory', 'Ciclos'],
  cliente_contratos: ['ClienteContrato', 'Clientes'],
  cliente_projetos: ['ClienteProjeto', 'Clientes'],
  clientes: ['Cliente', 'Clientes'],
  contratos: ['Contrato', 'Contratos'],
  domain_events: ['DomainEvent', 'Eventos'],
  email_logs: ['EmailLog', 'Configuracoes'],
  escopo_contratado_itens: ['EscopoContratadoItem', 'Integracoes'],
  fabricantes: ['Fabricante', 'Cadastros'],
  filiais: ['Filial', 'Filiais'],
  integration_imports: ['IntegrationImport', 'Integracoes'],
  integration_logs: ['IntegrationLog', 'Integracoes'],
  localidades: ['Localidade', 'Localidades'],
  modelos_ativo: ['ModeloAtivo', 'Cadastros'],
  password_reset_tokens: ['PasswordResetToken', 'Acesso'],
  permissions: ['Permission', 'Acesso'],
  projetos: ['Projeto', 'Projetos'],
  refresh_tokens: ['RefreshToken', 'Acesso'],
  role_permissions: ['RolePermission', 'Acesso'],
  roles: ['Role', 'Acesso'],
  system_configs: ['SystemConfig', 'Configuracoes'],
  tecnologias: ['Tecnologia', 'Cadastros'],
  tipos_ativo: ['TipoAtivo', 'Cadastros'],
  user_business_units: ['UserBusinessUnit', 'Acesso'],
  user_favorites: ['UserFavorite', 'Acesso'],
  user_preferences: ['UserPreference', 'Acesso'],
  user_profile_photos: ['UserProfilePhoto', 'Acesso'],
  user_project_access: ['UserProjectAccess', 'Acesso'],
  user_saved_filters: ['UserSavedFilter', 'Acesso'],
  user_table_preferences: ['UserTablePreference', 'Acesso'],
  users: ['User', 'Acesso'],
  webhook_deliveries: ['WebhookDelivery', 'Webhooks'],
  webhook_delivery_attempts: ['WebhookDeliveryAttempt', 'Webhooks'],
  webhook_subscriptions: ['WebhookSubscription', 'Webhooks'],
};

// Dados operacionais de uma BU: filtro global + conferência na gravação (IBusinessUnitScoped). Tabelas de acesso
// (vínculos do usuário em todas as BUs) e trilhas com BU opcional ficam de fora de propósito.
const BU_SCOPED = new Set([
  'ativos', 'attachments', 'base_instalada_ciclos', 'ciclo_status_history', 'cliente_contratos', 'cliente_projetos',
  'clientes', 'contratos', 'escopo_contratado_itens', 'fabricantes', 'filiais', 'integration_imports', 'localidades',
  'modelos_ativo', 'projetos', 'tecnologias', 'tipos_ativo', 'webhook_deliveries', 'webhook_subscriptions',
]);

for (const t of catalog.tables) if (!TABLES[t.name]) throw new Error(`Tabela sem nome de classe: ${t.name}`);

// ── Tipos (mesmas regras do gerador mssql.ts do antigo backend Node) ─────────────────────────────────────────
function sqlType(col) {
  switch (col.type) {
    case 'boolean': return 'bit';
    case 'tinyint': return col.unsigned ? 'tinyint' : 'smallint';
    case 'smallint': return col.unsigned ? 'int' : 'smallint';
    case 'mediumint': case 'integer': return 'int';
    case 'bigint': return 'bigint';
    case 'decimal': return `decimal(${Math.min(col.precision ?? 18, 38)},${Math.min(col.scale ?? 0, 38)})`;
    case 'float': return 'real';
    case 'double': return 'float';
    case 'char': return (col.length ?? 1) <= 4000 ? `nchar(${col.length ?? 1})` : 'nvarchar(max)';
    case 'string': return (col.length ?? 255) <= 4000 ? `nvarchar(${col.length ?? 255})` : 'nvarchar(max)';
    case 'uuid': return 'uniqueidentifier';
    case 'enum': return `nvarchar(${Math.max(1, ...(col.values ?? []).map((v) => v.length))})`;
    case 'date': return 'date';
    case 'datetime': case 'timestamp': return `datetime2(${col.precision ?? 0})`;
    case 'time': return `time(${col.precision ?? 0})`;
    case 'year': return 'smallint';
    case 'binary': return `binary(${col.length ?? 1})`;
    case 'varbinary': return (col.length ?? 1) <= 8000 ? `varbinary(${col.length ?? 1})` : 'varbinary(max)';
    case 'tinyblob': return 'varbinary(255)';
    case 'blob': case 'mediumblob': case 'longblob': return 'varbinary(max)';
    default: return 'nvarchar(max)';
  }
}

function clrType(col) {
  const t = sqlType(col);
  const base = t.replace(/\(.*$/, '');
  const map = {
    bit: 'bool', tinyint: 'byte', smallint: 'short', int: 'int', bigint: 'long', decimal: 'decimal', real: 'float',
    float: 'double', nchar: 'string', nvarchar: 'string', uniqueidentifier: 'Guid', date: 'DateTime', datetime2: 'DateTime',
    time: 'TimeSpan', binary: 'byte[]', varbinary: 'byte[]',
  };
  const clr = map[base];
  if (!clr) throw new Error(`Tipo sem CLR: ${t}`);
  const isRef = clr === 'string' || clr === 'byte[]';
  return { clr, isRef, nullableClr: col.nullable ? `${clr}?` : clr };
}

const maxLength = (col) => {
  const m = /^n?(?:var)?char\((\d+)\)$/.exec(sqlType(col)) || /^(?:var)?binary\((\d+)\)$/.exec(sqlType(col));
  return m ? Number(m[1]) : null;
};

const pascal = (name) => name.split('_').filter(Boolean).map((p) => p[0].toUpperCase() + p.slice(1)).join('');
const cs = (s) => JSON.stringify(s); // literal C# válido (aspas, barras, \n, \uXXXX)
const xml = (s) => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

// ── Leitura do mssql.sql ─────────────────────────────────────────────────────────────────────────────────────────────
const tableBlocks = new Map();
for (const m of mssql.matchAll(/CREATE TABLE \[dbo\]\.\[(\w+)\] \(\n([\s\S]*?)\n\);/g)) tableBlocks.set(m[1], m[2].split('\n'));

function computedColumns(table) {
  const out = new Map();
  for (const line of tableBlocks.get(table) ?? []) {
    const m = /^\s*\[(\w+)\] AS \((.*)\)( PERSISTED)?(?: NOT NULL)?,?(?:\s--.*)?$/.exec(line);
    if (m) out.set(m[1], { expression: m[2], stored: Boolean(m[3]) });
  }
  return out;
}

function checkConstraints(table) {
  const out = [];
  for (const line of tableBlocks.get(table) ?? []) {
    const m = /^\s*CONSTRAINT \[([^\]]+)\] CHECK \((.*)\),?\s*$/.exec(line);
    if (m) out.push({ name: m[1], sql: m[2] });
  }
  return out;
}

function columnLine(table, column) {
  return (tableBlocks.get(table) ?? []).find((l) => l.trimStart().startsWith(`[${column}] `));
}

const foreignKeys = [];
for (const m of mssql.matchAll(/ALTER TABLE \[dbo\]\.\[(\w+)\] ADD CONSTRAINT \[([^\]]+)\] FOREIGN KEY \(([^)]*)\) REFERENCES \[dbo\]\.\[(\w+)\] \(([^)]*)\) ON DELETE (NO ACTION|CASCADE|SET NULL|SET DEFAULT) ON UPDATE (NO ACTION|CASCADE|SET NULL|SET DEFAULT);/g)) {
  const cols = (s) => [...s.matchAll(/\[(\w+)\]/g)].map((x) => x[1]);
  foreignKeys.push({ table: m[1], name: m[2], columns: cols(m[3]), parent: m[4], parentColumns: cols(m[5]), onDelete: m[6], onUpdate: m[7] });
}

const indexes = [];
for (const m of mssql.matchAll(/CREATE (UNIQUE )?NONCLUSTERED INDEX \[([^\]]+)\] ON \[dbo\]\.\[(\w+)\] \(([^)]*)\)(?: WHERE (.*))?;/g)) {
  const columns = m[4].split(',').map((c) => c.trim()).map((c) => ({ name: /\[(\w+)\]/.exec(c)[1], desc: /\sDESC$/.test(c) }));
  indexes.push({ unique: Boolean(m[1]), name: m[2], table: m[3], columns, filter: m[5] ?? null });
}

// ── Geração ──────────────────────────────────────────────────────────────────────────────────────────────────────────
const domainDir = path.join(root, 'src', 'Techub.BaseInstalada.Domain');
const dataDir = path.join(root, 'src', 'Techub.BaseInstalada.Data');
const written = [];
const write = (file, content) => {
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, content.replace(/\n/g, '\r\n'), 'utf8');
  written.push(path.relative(root, file));
};

const header = (source) =>
  `// Gerado a partir de ${source} (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.\n` +
  `// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.\n`;

function defaultLiteral(col, clr) {
  const d = col.default;
  if (!d || col.autoIncrement || d.kind === 'currentTimestamp' || d.kind === 'expression') return null;
  if (d.kind === 'string') return cs(d.value);
  if (d.kind === 'boolean') return d.value ? 'true' : 'false';
  if (d.kind === 'number') {
    if (clr === 'decimal') return `${d.value}m`;
    if (clr === 'long') return `${d.value}L`;
    if (clr === 'short') return `(short)${d.value}`;
    if (clr === 'double') return `${d.value}d`;
    if (clr === 'float') return `${d.value}f`;
    return d.value;
  }
  return null;
}

const dbSets = [];
const summary = { tables: 0, columns: 0, indexes: 0, foreignKeys: 0, checks: 0, computed: 0 };

for (const table of catalog.tables) {
  const [cls, module] = TABLES[table.name];
  const computed = computedColumns(table.name);
  const pk = table.primaryKey ?? [];
  const hasIdKey = pk.length === 1 && pk[0] === 'id';
  const idCol = hasIdKey ? table.columns.find((c) => c.name === 'id') : null;
  const has = (name, pred = () => true) => table.columns.some((c) => c.name === name && pred(c));
  const isDate = (c) => c.type === 'timestamp' || c.type === 'datetime';
  const audited = has('created_at', (c) => isDate(c) && !c.nullable) && has('updated_at', (c) => isDate(c) && !c.nullable);
  const softDelete = has('deleted_at', (c) => isDate(c) && c.nullable);
  const buScoped = BU_SCOPED.has(table.name);
  // Concorrência otimista (utils/concurrency.ts do Node): coluna version = token de concorrência do EF.
  const versioned = has('version', (c) => c.type === 'integer' && !c.nullable);
  if (buScoped && !has('business_unit_id', (c) => !c.nullable)) throw new Error(`${table.name}: BU obrigatória ausente`);

  const bases = [];
  if (hasIdKey) bases.push(`Entity<${clrType(idCol).clr}>`);
  if (buScoped) bases.push('IBusinessUnitScoped');
  if (audited) bases.push('IAudited');
  if (softDelete) bases.push('ISoftDelete');
  if (versioned) bases.push('IVersioned');

  // ── Entidade ──
  const props = [];
  for (const col of table.columns) {
    if (col.generated) continue;
    if (hasIdKey && col.name === 'id') continue;
    const { clr, isRef, nullableClr } = clrType(col);
    const name = pascal(col.name);
    if (name === cls) throw new Error(`${table.name}.${col.name}: propriedade com o nome da classe`);
    const literal = defaultLiteral(col, clr);
    let init = '';
    if (literal !== null) init = ` = ${literal};`;
    else if (!col.nullable && clr === 'string') init = ' = string.Empty;';
    else if (!col.nullable && clr === 'byte[]') init = ' = [];';
    const doc = col.comment ? `    /// <summary>${xml(col.comment)}</summary>\n` : '';
    props.push(`${doc}    public ${nullableClr} ${name} { get; set; }${init}`);
    if (isRef && col.nullable) { /* string?/byte[]? */ }
  }
  const tableDoc = `Tabela <c>${table.name}</c>.${table.comment ? ' ' + xml(table.comment) : ''}`;
  const entity = `${header('catalog.json')}using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.${module};

/// <summary>${tableDoc}</summary>
public partial class ${cls}${bases.length ? ' : ' + bases.join(', ') : ''}
{
${props.join('\n\n')}
}
`;
  write(path.join(domainDir, module, `${cls}.cs`), entity);

  // ── Mapeamento ──
  const lines = [];
  const tableOptions = [];
  if (table.comment) tableOptions.push(`t.HasComment(${cs(table.comment)});`);
  for (const check of checkConstraints(table.name)) {
    tableOptions.push(`t.HasCheckConstraint(${cs(check.name)}, ${cs(check.sql)});`);
    summary.checks++;
  }
  lines.push(tableOptions.length
    ? `builder.ToTable(${cs(table.name)}, t =>\n        {\n${tableOptions.map((o) => `            ${o}`).join('\n')}\n        });`
    : `builder.ToTable(${cs(table.name)});`);

  if (hasIdKey) lines.push(`builder.HasKey(x => x.Id).HasName(${cs(`PK_${table.name}`)});`);
  else if (pk.length === 1) lines.push(`builder.HasKey(x => x.${pascal(pk[0])}).HasName(${cs(`PK_${table.name}`)});`);
  else if (pk.length > 1) lines.push(`builder.HasKey(${pk.map((c) => cs(pascal(c))).join(', ')}).HasName(${cs(`PK_${table.name}`)});`);
  else throw new Error(`${table.name}: sem PK`);

  for (const col of table.columns) {
    summary.columns++;
    const type = sqlType(col);
    if (col.generated) {
      const comp = computed.get(col.name);
      if (!comp) throw new Error(`${table.name}.${col.name}: coluna gerada sem expressão no mssql.sql`);
      const { nullableClr } = clrType({ ...col, nullable: true });
      lines.push(`builder.Property<${nullableClr}>(${cs(col.name)})\n            .HasColumnName(${cs(col.name)})\n            .HasColumnType(${cs(type)})\n            .HasComputedColumnSql(${cs(comp.expression)}, stored: ${comp.stored});`);
      summary.computed++;
      continue;
    }
    const line = columnLine(table.name, col.name);
    if (!line || !line.includes(`] ${type}`)) throw new Error(`${table.name}.${col.name}: tipo ${type} diverge do mssql.sql: ${line}`);
    const { clr } = clrType(col);
    const prop = hasIdKey && col.name === 'id' ? 'Id' : pascal(col.name);
    const parts = [`builder.Property(x => x.${prop})`, `.HasColumnName(${cs(col.name)})`, `.HasColumnType(${cs(type)})`];
    const len = maxLength(col);
    if (len) parts.push(`.HasMaxLength(${len})`);
    if (col.type === 'decimal') parts.push(`.HasPrecision(${Math.min(col.precision ?? 18, 38)}, ${Math.min(col.scale ?? 0, 38)})`);
    parts.push(col.nullable ? '.IsRequired(false)' : '.IsRequired()');
    if (col.autoIncrement) parts.push('.UseIdentityColumn()');
    else if (pk.includes(col.name)) parts.push('.ValueGeneratedNever()');
    if (col.default && !col.autoIncrement) {
      if (col.default.kind === 'currentTimestamp') {
        parts.push(`.HasDefaultValueSql(${cs(col.type === 'date' ? 'CAST(SYSDATETIME() AS date)' : 'SYSDATETIME()')})`);
      } else if (col.default.kind === 'expression') {
        const expr = col.default.value.toLowerCase().replace(/\s+/g, '');
        if (expr === 'uuid()') parts.push(`.HasDefaultValueSql(${cs(col.type === 'uuid' ? 'NEWID()' : 'LOWER(CONVERT(nvarchar(36), NEWID()))')})`);
      } else {
        // Default do banco para cargas e SQL direto; o EF sempre envia o valor da entidade (inicializado com o mesmo default).
        parts.push(`.HasDefaultValue(${defaultLiteral(col, clr)})`, '.ValueGeneratedNever()');
      }
    }
    if (versioned && col.name === 'version') parts.push('.IsConcurrencyToken()');
    if (col.comment) parts.push(`.HasComment(${cs(col.comment)})`);
    lines.push(parts.join('\n            ') + ';');
  }

  const propOf = (column) => {
    const col = table.columns.find((c) => c.name === column);
    if (!col) throw new Error(`${table.name}: coluna ${column} inexistente`);
    if (col.generated) return column; // propriedade de sombra com o nome da coluna
    return hasIdKey && column === 'id' ? 'Id' : pascal(column);
  };

  for (const idx of indexes.filter((i) => i.table === table.name)) {
    summary.indexes++;
    const names = idx.columns.map((c) => cs(propOf(c.name))).join(', ');
    const parts = [`builder.HasIndex([${names}], ${cs(idx.name)})`];
    if (idx.unique) parts.push('.IsUnique()');
    if (idx.unique || idx.filter) parts.push(`.HasFilter(${idx.filter ? cs(idx.filter) : 'null'})`);
    if (idx.columns.some((c) => c.desc)) parts.push(`.IsDescending(${idx.columns.map((c) => String(c.desc)).join(', ')})`);
    lines.push(parts.join('\n            ') + ';');
  }

  const principals = new Set();
  for (const fk of foreignKeys.filter((f) => f.table === table.name)) {
    summary.foreignKeys++;
    if (fk.onUpdate !== 'NO ACTION') throw new Error(`${table.name}.${fk.name}: ON UPDATE ${fk.onUpdate} não suportado pelo EF`);
    if (fk.columns.length !== 1) throw new Error(`${table.name}.${fk.name}: FK composta não prevista`);
    const [parentCls, parentModule] = TABLES[fk.parent];
    if (parentModule !== module) principals.add(parentModule);
    const behavior = { 'NO ACTION': 'NoAction', CASCADE: 'Cascade', 'SET NULL': 'SetNull', 'SET DEFAULT': 'SetNull' }[fk.onDelete];
    const fkProp = propOf(fk.columns[0]);
    const parentTable = catalog.tables.find((t) => t.name === fk.parent);
    const parentPk = parentTable.primaryKey ?? [];
    const principalKey = parentPk.length === 1 && parentPk[0] === fk.parentColumns[0]
      ? '' : `\n            .HasPrincipalKey(${cs(pascal(fk.parentColumns[0]))})`;
    const oneToOne = pk.length === 1 && pk[0] === fk.columns[0];
    const rel = oneToOne
      ? `builder.HasOne<${parentCls}>().WithOne()\n            .HasForeignKey<${cls}>(x => x.${fkProp})`
      : `builder.HasOne<${parentCls}>().WithMany()\n            .HasForeignKey(x => x.${fkProp})`;
    lines.push(`${rel}${principalKey}\n            .HasConstraintName(${cs(fk.name)})\n            .OnDelete(DeleteBehavior.${behavior});`);
  }

  const usings = ['Microsoft.EntityFrameworkCore', 'Microsoft.EntityFrameworkCore.Metadata.Builders',
    `Techub.BaseInstalada.Domain.${module}`, ...[...principals].map((m) => `Techub.BaseInstalada.Domain.${m}`), 'Techub.Core.Data.Map'];
  const config = `${header('catalog.json + generated/mssql.sql')}${[...new Set(usings)].sort().map((u) => `using ${u};`).join('\n')}

namespace Techub.BaseInstalada.Data.Map.${module};

/// <summary>Mapeamento de <c>${table.name}</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class ${cls}Config : EntityConfig<${cls}>
{
    protected override void Map(EntityTypeBuilder<${cls}> builder)
    {
${lines.map((l) => `        ${l}`).join('\n\n')}
    }
}
`;
  write(path.join(dataDir, 'Map', module, `${cls}Config.cs`), config);
  dbSets.push({ cls, module, table: table.name });
  summary.tables++;
}

// Nome do DbSet = nome da tabela em PascalCase (ex.: cliente_projetos → ClienteProjetos); se coincidir com a classe, plural.
const DBSET_OVERRIDES = { user_project_access: 'UserProjectAccesses', ciclo_status_history: 'CicloStatusHistories' };
const dbSetName = (d) => DBSET_OVERRIDES[d.table] ?? pascal(d.table);

const contextSets = `${header('catalog.json')}using Microsoft.EntityFrameworkCore;
${[...new Set(dbSets.map((d) => d.module))].sort().map((m) => `using Techub.BaseInstalada.Domain.${m};`).join('\n')}

namespace Techub.BaseInstalada.Data;

public partial class BaseInstaladaDbContext
{
${dbSets.sort((a, b) => a.cls.localeCompare(b.cls)).map((d) => `    /// <summary>Tabela <c>${d.table}</c>.</summary>\n    public DbSet<${d.cls}> ${dbSetName(d)} => Set<${d.cls}>();`).join('\n\n')}
}
`;
write(path.join(dataDir, 'BaseInstaladaDbContext.DbSets.cs'), contextSets);

console.log(JSON.stringify({ summary, catalogSummary: catalog.summary, pendingMigrationsApplied: pendingApplied, files: written.length }, null, 2));
