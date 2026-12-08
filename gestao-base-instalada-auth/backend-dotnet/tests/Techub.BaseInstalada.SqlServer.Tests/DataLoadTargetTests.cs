using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Techub.BaseInstalada.DataLoad;
using Techub.BaseInstalada.DataLoad.Conversion;
using Techub.BaseInstalada.DataLoad.Report;
using Techub.BaseInstalada.DataLoad.Schema;
using Techub.BaseInstalada.DataLoad.Source;
using Techub.BaseInstalada.DataLoad.Target;
using Techub.BaseInstalada.Domain.Acesso;

namespace Techub.BaseInstalada.SqlServer.Tests;

/// <summary>
/// A gravação da ferramenta de carga num SQL Server real (banco dedicado próprio, criado das migrations e apagado no fim), com a origem em memória nos
/// tipos do MySqlConnector: SqlBulkCopy com os ids da origem (KeepIdentity), FKs e CHECKs conferidos (continuam confiáveis), colunas computadas
/// calculadas pelo banco, FK para a própria tabela gravada depois, DBCC CHECKIDENT, SEQUENCE, validação lendo de volta e as recusas/truncate.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class DataLoadTargetTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Carga_grava_com_os_ids_constraints_confiaveis_reseed_sequence_e_valida_no_SQL_Server()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(cancellationToken: Ct, targetMigration: EfSchemaReader.BaseMigrationId);
        var schema = EfSchemaReader.ReadBaseInstalada();
        var source = new SchemaSource(schema);
        var at = new MySqlDateTime(2026, 11, 30, 22, 30, 0, 0);
        source.Row("business_units", new() { ["id"] = 10u, ["name"] = "Unidade Alfa", ["code"] = "BU-A", ["created_at"] = at, ["updated_at"] = at });
        source.Row("business_units", new() { ["id"] = 20u, ["name"] = "Unidade Beta", ["code"] = "BU-B", ["created_at"] = at, ["updated_at"] = at });
        source.Row("users", new() { ["id"] = 7u, ["name"] = "Ana", ["email"] = "ana@techub.test", ["login"] = "ana", ["auth_type"] = "local", ["status"] = "ATIVO" });
        source.Row("fabricantes", new() { ["id"] = 3u, ["business_unit_id"] = 10u, ["nome"] = "Dell", ["status"] = "ATIVO" });
        source.Row("fabricantes", new() { ["id"] = 4u, ["business_unit_id"] = 10u, ["nome"] = "DELL", ["status"] = "ATIVO", ["deleted_at"] = at }); // excluído
        source.Row("ativos", new() { ["id"] = 100u, ["business_unit_id"] = 10u, ["descricao"] = "Notebook ação 😀", ["fabricante_id"] = 3u, ["status"] = "ATIVO" });
        source.Row("ativos", new() { ["id"] = 101u, ["business_unit_id"] = 10u, ["descricao"] = "Monitor", ["status"] = "ATIVO" });
        // O ciclo 50 aponta para o 60 (que vem depois): a FK para a própria tabela é gravada no fim.
        source.Row("base_instalada_ciclos", new()
        {
            ["id"] = 50u, ["business_unit_id"] = 10u, ["ativo_id"] = 100u, ["ciclo_codigo"] = "BI-2026-000040", ["status"] = "ENCERRADO", ["situacao"] = "ENCERRADO",
            ["monitoramento"] = (sbyte)1, ["valor_amortizacao"] = 1500.00m, ["ciclo_substituto_id"] = 60u, ["data_inicio"] = new MySqlDateTime(2026, 1, 2, 0, 0, 0, 0),
        });
        source.Row("base_instalada_ciclos", new()
        {
            ["id"] = 60u, ["business_unit_id"] = 10u, ["ativo_id"] = 101u, ["ciclo_codigo"] = "BI-2026-000041", ["status"] = "ATIVO", ["situacao"] = "ATIVO",
            ["data_inicio"] = new MySqlDateTime(2026, 11, 30, 0, 0, 0, 0),
        });

        LoadReport report;
        await using (var target = await SqlServerTargetDatabase.OpenAsync(db.ConnectionString, 120, Ct))
            report = await new DataLoadRunner(source, target, schema, EfSchemaReader.ReadMigrations()).RunAsync(new DataLoadOptions(DataLoadMode.Execute), Ct);
        Assert.True(report.Outcome == Outcomes.Ok, report.ToText());
        Assert.All(report.Tables, t => Assert.True(t.Validation!.Ok, t.Name)); // contagem, somas e conteúdo lidos de volta do SQL Server
        Assert.Equal((42L, 42L), (report.Sequence!.FromSource, report.Sequence.AppliedOnTarget!.Value));

        // O ciclo lido por SQL: o banco está no esquema da migration de base (sem as colunas que o modelo do EF ganhou depois — bloco B11).
        Assert.Equal("60|1|1500.00|2026-01-02", await Scalar<string>(db, """
            SELECT CONCAT([ciclo_substituto_id], N'|', CAST([monitoramento] AS int), N'|', CONVERT(nvarchar(20), [valor_amortizacao]), N'|',
                          CONVERT(nvarchar(10), [data_inicio], 23))
            FROM [dbo].[base_instalada_ciclos] WHERE [id] = 50
            """));
        Assert.Equal("Notebook ação 😀", await db.WithDbAsync(c => c.Ativos.IgnoreQueryFilters().Where(a => a.Id == 100).Select(a => a.Descricao).SingleAsync(Ct)));
        Assert.Equal(new DateTime(2026, 11, 30, 22, 30, 0), await db.WithDbAsync(c => c.BusinessUnits.IgnoreQueryFilters().Where(b => b.Id == 10)
            .Select(b => b.CreatedAt).SingleAsync(Ct))); // horário de parede de São Paulo, sem conversão

        // Identidade continua depois do maior id copiado; SEQUENCE no maior sufixo + 1. (O banco está no esquema da migration de base: a BU
        // nova entra por SQL, sem as colunas do bloco B01.)
        Assert.Equal(21, await Scalar<int>(db, "INSERT INTO [dbo].[business_units] ([name], [code]) OUTPUT INSERTED.[id] VALUES (N'Nova', N'BU-N')"));
        Assert.Equal(42L, await Scalar<long>(db, "SELECT NEXT VALUE FOR [dbo].[seq_base_instalada_ciclo_codigo]"));

        // Constraints conferidas pelo SqlBulkCopy (CheckConstraints): continuam confiáveis para o otimizador.
        Assert.Equal(0, await Scalar<int>(db, "SELECT COUNT(*) FROM sys.foreign_keys WHERE is_not_trusted = 1"));
        Assert.Equal(0, await Scalar<int>(db, "SELECT COUNT(*) FROM sys.check_constraints WHERE is_not_trusted = 1"));
        // Colunas computadas calculadas pelo banco (não copiadas): só o fabricante não excluído tem a chave.
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[fabricantes] WHERE [active_unique_key] = 1"));

        // Destino com linhas: recusa sem --truncate-target; com ele, apaga na ordem inversa das FKs e copia de novo.
        await using (var target = await SqlServerTargetDatabase.OpenAsync(db.ConnectionString, 120, Ct))
        {
            var refused = await new DataLoadRunner(source, target, schema, EfSchemaReader.ReadMigrations()).RunAsync(new DataLoadOptions(DataLoadMode.Execute), Ct);
            Assert.Equal(Outcomes.Recusado, refused.Outcome);
            var again = await new DataLoadRunner(source, target, schema, EfSchemaReader.ReadMigrations())
                .RunAsync(new DataLoadOptions(DataLoadMode.Execute, TruncateTarget: true), Ct);
            Assert.True(again.Outcome == Outcomes.Ok, again.ToText());
        }
        Assert.Equal(2, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[business_units]")); // a "Nova" foi apagada pelo truncate

        // Caminho de recarga (README): depois da carga, as migrations posteriores à de base. Os códigos "BU-A"/"BU-B" estão no relatório de
        // tamanhos e formatos (hífen): a conversão das BUs (EMP-05) não roda — códigos e início da vigência como estavam, sem a marca.
        await db.MigrateAsync(cancellationToken: Ct);
        var bu = await db.WithDbAsync(c => c.BusinessUnits.SingleAsync(b => b.Id == 10, Ct));
        Assert.Equal(("BU-A", EmpresaStatus.Ativa, (DateTime?)null), (bu.Code, bu.Status, bu.DataInicioVigencia));
        Assert.Equal(0, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[system_configs] WHERE [config_key] = N'EMPRESAS_CONVERSAO_BU'"));
        // A carga recusa o banco que já passou da base.
        await using (var target = await SqlServerTargetDatabase.OpenAsync(db.ConnectionString, 120, Ct))
        {
            var depois = await new DataLoadRunner(source, target, schema, EfSchemaReader.ReadMigrations())
                .RunAsync(new DataLoadOptions(DataLoadMode.DryRun), Ct);
            Assert.Contains(depois.Messages, m => m.Contains("B01_EmpresasAdminGlobal", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Recarga_carga_na_base_e_a_migration_B01_converte_as_BUs_concede_o_master_e_tira_o_modulo_do_catalogo()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(cancellationToken: Ct, targetMigration: EfSchemaReader.BaseMigrationId);
        var schema = EfSchemaReader.ReadBaseInstalada();
        var source = new SchemaSource(schema);
        var junho = new MySqlDateTime(2026, 6, 1, 9, 30, 0, 0);
        source.Row("business_units", new() { ["id"] = 1u, ["name"] = "Empresa Um", ["code"] = "EMP01", ["created_at"] = junho, ["updated_at"] = junho });
        source.Row("business_units", new() { ["id"] = 2u, ["name"] = "Empresa Dois", ["code"] = "emp02", ["created_at"] = junho, ["updated_at"] = junho });
        source.Row("business_units", new() { ["id"] = 3u, ["name"] = "Excluída", ["code"] = "x-1", ["created_at"] = junho, ["updated_at"] = junho, ["deleted_at"] = junho });
        source.Row("users", new() { ["id"] = 7u, ["name"] = "Master", ["email"] = "master@techub.test", ["login"] = "master", ["auth_type"] = "local", ["status"] = "ATIVO" });
        source.Row("users", new() { ["id"] = 8u, ["name"] = "Ana", ["email"] = "ana@techub.test", ["login"] = "ana", ["auth_type"] = "local", ["status"] = "ATIVO" });
        source.Row("roles", new() { ["id"] = 1UL, ["name"] = "Administrador" });
        source.Row("permissions", new() { ["id"] = 21u, ["module_name"] = "business_units" });
        source.Row("permissions", new() { ["id"] = 26u, ["module_name"] = "clientes" });
        source.Row("role_permissions", new() { ["id"] = 1u, ["role_id"] = 1UL, ["permission_id"] = 21u, ["can_read"] = (sbyte)1 });
        source.Row("role_permissions", new() { ["id"] = 2u, ["role_id"] = 1UL, ["permission_id"] = 26u, ["can_read"] = (sbyte)1 });
        source.Row("clientes", new() { ["id"] = 50u, ["business_unit_id"] = 2u, ["razao_social"] = "Cliente da BU 2", ["status"] = "ATIVO" });

        await using (var target = await SqlServerTargetDatabase.OpenAsync(db.ConnectionString, 120, Ct))
        {
            var report = await new DataLoadRunner(source, target, schema, EfSchemaReader.ReadMigrations()).RunAsync(new DataLoadOptions(DataLoadMode.Execute), Ct);
            Assert.True(report.Outcome == Outcomes.Ok, report.ToText());
        }
        await db.MigrateAsync(cancellationToken: Ct);

        // EMP-05: "EMP01" Ativa com início 01/06/2026, sem razão social nem CNPJ; "emp02" → "EMP02"; a excluída continua como estava.
        var empresas = await db.WithDbAsync(c => c.BusinessUnits.IgnoreQueryFilters().OrderBy(b => b.Id).ToListAsync(Ct));
        Assert.Equal(("EMP01", EmpresaStatus.Ativa, (DateTime?)new DateTime(2026, 6, 1), (string?)null, (string?)null),
            (empresas[0].Code, empresas[0].Status, empresas[0].DataInicioVigencia, empresas[0].RazaoSocial, empresas[0].Cnpj));
        Assert.Equal(("EMP02", (DateTime?)new DateTime(2026, 6, 1)), (empresas[1].Code, empresas[1].DataInicioVigencia));
        Assert.Equal(("x-1", (DateTime?)null), (empresas[2].Code, empresas[2].DataInicioVigencia));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[system_configs] WHERE [config_key] = N'EMPRESAS_CONVERSAO_BU'"));
        Assert.Equal(2, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] = N'conversao_business_unit'"));
        // Nenhum registro ligado à BU muda.
        var cliente = await db.WithDbAsync(c => c.Clientes.IgnoreQueryFilters().SingleAsync(x => x.Id == 50, Ct));
        Assert.Equal((2, "Cliente da BU 2"), (cliente.BusinessUnitId, cliente.RazaoSocial));

        // AJ-USR-01: só a conta master recebe o privilégio, com a concessão na trilha.
        Assert.Equal([7], await db.WithDbAsync(c => c.Users.Where(u => u.IsGlobalAdmin).Select(u => u.Id).ToListAsync(Ct)));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[audit_logs] WHERE [action] = N'concessao_admin_global' AND [record_id] = 7"));

        // EMP-04: o módulo business_units sai do catálogo (exclusão lógica do módulo e das linhas dos perfis). FIL-01 (B02): o módulo filiais é
        // garantido no catálogo (aqui a origem não tinha), sem linha de perfil.
        // B03: projetos garantido; B05: os quatro módulos do catálogo de equipamentos garantidos; B07: o módulo novo vinculos_clientes, com o papel
        // Administrador (o da carga) com todas as ações; B10 (ABI-12): o módulo novo ativos_reversao_baixa, idem; B13 (ABI-02): solicitacoes_oe, idem.
        Assert.Equal(["ativos_reversao_baixa", "clientes", "fabricantes", "filiais", "modelos_ativo", "projetos", "solicitacoes_oe", "tecnologias", "tipos_ativo",
                "vinculos_clientes"],
            await db.WithDbAsync(c => c.Permissions.OrderBy(p => p.ModuleName).Select(p => p.ModuleName).ToListAsync(Ct)));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[role_permissions] rp JOIN [dbo].[permissions] p ON p.[id] = rp.[permission_id] "
                                              + "WHERE p.[module_name] = N'vinculos_clientes' AND rp.[role_id] = 1 AND rp.[can_create] = 1 AND rp.[can_delete] = 1"));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[role_permissions] rp JOIN [dbo].[permissions] p ON p.[id] = rp.[permission_id] "
                                              + "WHERE p.[module_name] = N'ativos_reversao_baixa' AND rp.[role_id] = 1 AND rp.[can_update] = 1"));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[role_permissions] rp JOIN [dbo].[permissions] p ON p.[id] = rp.[permission_id] "
                                              + "WHERE p.[module_name] = N'solicitacoes_oe' AND rp.[role_id] = 1 AND rp.[can_read] = 1 AND rp.[can_update] = 1"));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[system_configs] WHERE [config_key] = N'ATIVOS_CONVERSAO_ABI12'")); // sem pendência
        Assert.Equal(0, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[role_permissions] rp JOIN [dbo].[permissions] p ON p.[id] = rp.[permission_id] WHERE p.[module_name] = N'filiais'"));
        Assert.Equal(1, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[role_permissions] WHERE [deleted_at] IS NOT NULL AND [permission_id] = 21"));
    }

    [Fact]
    public async Task Valor_que_o_banco_recusa_desfaz_so_a_tabela_e_o_relatorio_aponta()
    {
        Assert.SkipUnless(SqlServerTestEnvironment.IsConfigured, SqlServerTestEnvironment.SkipReason);
        await using var db = await SqlServerTestDatabase.CreateAsync(cancellationToken: Ct, targetMigration: EfSchemaReader.BaseMigrationId);
        var schema = EfSchemaReader.ReadBaseInstalada();
        var source = new SchemaSource(schema);
        source.Row("business_units", new() { ["id"] = 1u, ["name"] = "Alfa", ["code"] = "A" });
        // Dois códigos que o MySQL (utf8mb4_0900_ai_ci, NO PAD) aceita como diferentes e o SQL Server iguala (espaço à direita): o índice único recusa.
        source.Row("business_units", new() { ["id"] = 2u, ["name"] = "Beta", ["code"] = "A " });

        LoadReport report;
        await using (var target = await SqlServerTargetDatabase.OpenAsync(db.ConnectionString, 120, Ct))
            report = await new DataLoadRunner(source, target, schema, EfSchemaReader.ReadMigrations()).RunAsync(new DataLoadOptions(DataLoadMode.Execute), Ct);
        Assert.Equal(Outcomes.Falhou, report.Outcome);
        var bus = report.Tables.Single(t => t.Name == "business_units");
        Assert.Contains(bus.Issues, i => i.Kind == IssueKinds.PossivelDuplicidade); // o dry-run já avisava
        Assert.Contains("business_units_code_unique", bus.Error);
        Assert.Equal(0, await Scalar<int>(db, "SELECT COUNT(*) FROM [dbo].[business_units]")); // a transação da tabela foi desfeita
    }

    private static async Task<T> Scalar<T>(SqlServerTestDatabase db, string sql)
    {
        await using var connection = new SqlConnection(db.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        return (T)Convert.ChangeType((await command.ExecuteScalarAsync())!, typeof(T), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Origem em memória com o esquema de TODAS as tabelas do modelo (colunas com os tipos do MySQL que o catálogo usa) — vazias, salvo as linhas
    /// acrescentadas por <see cref="Row"/>; as colunas obrigatórias não informadas recebem um valor válido (primeiro valor do CHECK, data, 0, "x").
    /// </summary>
    private sealed class SchemaSource(IReadOnlyList<TableSchema> schema) : ISourceDatabase
    {
        private readonly Dictionary<string, (SourceTable Table, TableSchema Schema, List<object?[]> Rows)> _tables =
            schema.ToDictionary(t => t.Name, t => (new SourceTable(t.Name, t.Columns.Select(ToSource(t)).ToList()), t, new List<object?[]>()),
                StringComparer.OrdinalIgnoreCase);

        private static Func<ColumnSchema, SourceColumn> ToSource(TableSchema table)
        {
            var rules = ColumnRules.FromChecks(table.Checks);
            return c => c.IsComputed
                ? new SourceColumn(c.Name, "tinyint", "tinyint", true, IsGenerated: true)
                : c.Kind switch
                {
                    TargetKind.Bit => new SourceColumn(c.Name, "tinyint", "tinyint(1)", c.IsNullable),
                    TargetKind.Int => new SourceColumn(c.Name, "int", "int unsigned", c.IsNullable),
                    TargetKind.BigInt => new SourceColumn(c.Name, "bigint", "bigint unsigned", c.IsNullable),
                    TargetKind.SmallInt => new SourceColumn(c.Name, "smallint", "smallint", c.IsNullable),
                    TargetKind.Decimal => new SourceColumn(c.Name, "decimal", c.StoreType, c.IsNullable, null, c.DecimalPrecision!.Value.Precision,
                        c.DecimalPrecision.Value.Scale),
                    TargetKind.Date => new SourceColumn(c.Name, "date", "date", c.IsNullable),
                    TargetKind.DateTime2 => new SourceColumn(c.Name, "timestamp", "timestamp", c.IsNullable),
                    TargetKind.NVarChar when c.MaxLength is { } n => new SourceColumn(c.Name, "varchar", $"varchar({n})", c.IsNullable, n),
                    TargetKind.NVarChar => rules.GetValueOrDefault(c.Name)?.MustBeJson == true
                        ? new SourceColumn(c.Name, "json", "json", c.IsNullable)
                        : new SourceColumn(c.Name, "text", "text", c.IsNullable, 65535),
                    TargetKind.VarBinary => new SourceColumn(c.Name, "mediumblob", "mediumblob", c.IsNullable),
                    _ => new SourceColumn(c.Name, "varchar", "varchar(255)", c.IsNullable, 255),
                };
        }

        public void Row(string table, Dictionary<string, object?> values)
        {
            var (source, target, rows) = _tables[table];
            var rules = ColumnRules.FromChecks(target.Checks);
            rows.Add(source.Columns.Select(column =>
            {
                if (values.TryGetValue(column.Name, out var value)) return value;
                var schemaColumn = target.Column(column.Name)!;
                if (schemaColumn.IsNullable || schemaColumn.IsComputed) return null;
                return schemaColumn.Kind switch
                {
                    TargetKind.Bit => (sbyte)0,
                    TargetKind.Int or TargetKind.BigInt or TargetKind.SmallInt => (object)0u,
                    TargetKind.Decimal => 0m,
                    TargetKind.Date => new MySqlDateTime(2026, 11, 30, 0, 0, 0, 0),
                    TargetKind.DateTime2 => new MySqlDateTime(2026, 11, 30, 12, 0, 0, 0),
                    TargetKind.VarBinary => new byte[] { 1 },
                    _ => rules.GetValueOrDefault(column.Name)?.AllowedValues?.FirstOrDefault() ?? "x",
                };
            }).ToArray());
        }

        public Task<IReadOnlyList<SourceTable>> ReadSchemaAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SourceTable>>(_tables.Values.Select(t => t.Table).ToList());

        public Task<long> CountAsync(string table, CancellationToken cancellationToken = default) => Task.FromResult((long)_tables[table].Rows.Count);

        public async IAsyncEnumerable<object?[]> ReadRowsAsync(string table, IReadOnlyList<string> columns, IReadOnlyList<string> orderBy,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var (source, _, rows) = _tables[table];
            var names = source.Columns.Select(c => c.Name).ToList();
            var positions = columns.Select(c => names.FindIndex(n => n.Equals(c, StringComparison.OrdinalIgnoreCase))).ToArray();
            foreach (var row in rows)
            {
                await Task.Yield();
                yield return positions.Select(p => row[p]).ToArray();
            }
        }

        public Task<TableAggregates> AggregateAsync(string table, IReadOnlyList<string> keyColumns, CancellationToken cancellationToken = default)
        {
            var (source, _, rows) = _tables[table];
            var names = source.Columns.Select(c => c.Name).ToList();
            var sums = keyColumns.ToDictionary(k => k, k =>
            {
                var p = names.FindIndex(n => n.Equals(k, StringComparison.OrdinalIgnoreCase));
                return rows.Where(r => r[p] is not null).Sum(r => Convert.ToInt64(r[p], CultureInfo.InvariantCulture));
            });
            return Task.FromResult(new TableAggregates(rows.Count, sums));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
