using System.Text.Json.Nodes;
using MySqlConnector;
using Techub.BaseInstalada.DataLoad.Conversion;
using Techub.BaseInstalada.DataLoad.Planning;
using Techub.BaseInstalada.DataLoad.Schema;
using Techub.BaseInstalada.DataLoad.Source;

namespace Techub.BaseInstalada.DataLoad.Tests;

/// <summary>Ordem pelas FKs do modelo real, plano de cópia contra o catálogo do MySQL e as conversões de tipo.</summary>
public sealed class SchemaAndConversionTests
{
    private static readonly Lazy<IReadOnlyList<TableSchema>> Model = new(EfSchemaReader.ReadBaseInstalada);

    [Fact]
    public void Ordem_pelas_FKs_do_modelo_do_EF_cada_tabela_depois_das_que_ela_referencia()
    {
        var order = LoadOrder.Sort(Model.Value);
        Assert.Equal(41, order.Count);
        var position = order.Select((t, i) => (t.Name, i)).ToDictionary(x => x.Name, x => x.i);
        foreach (var table in order)
            foreach (var fk in table.ForeignKeys.Where(f => !f.IsSelfReference))
                Assert.True(position[fk.PrincipalTable] < position[table.Name], $"{table.Name} antes de {fk.PrincipalTable}");
        Assert.True(position["ativos"] < position["base_instalada_ciclos"]);
        Assert.True(position["base_instalada_ciclos"] < position["ciclo_status_history"]);
        Assert.True(position["users"] < position["user_business_units"] && position["roles"] < position["user_business_units"]);
        Assert.Equal(order.Select(t => t.Name), LoadOrder.Sort(Model.Value.Reverse().ToList()).Select(t => t.Name)); // sempre a mesma

        // A FK para a própria tabela não entra na ordem: a coluna é gravada depois.
        var ciclos = order.Single(t => t.Name == "base_instalada_ciclos");
        Assert.Equal(["ciclo_substituto_id"], ciclos.DeferredColumns);
        Assert.Empty(order.Where(t => t.Name != "base_instalada_ciclos").SelectMany(t => t.DeferredColumns));
    }

    [Fact]
    public void Modelo_identidades_computadas_checks_e_colunas_chave()
    {
        var tables = Model.Value.ToDictionary(t => t.Name);
        Assert.True(tables["ativos"].HasIdentity);
        Assert.False(tables["user_preferences"].HasIdentity);              // chave = user_id
        Assert.Equal(["user_id", "table_key"], tables["user_table_preferences"].PrimaryKey);
        Assert.DoesNotContain(tables["ativos"].CopyColumns, c => c.Name == "active_unique_key"); // computada: o SQL Server calcula
        Assert.Equal(17, Model.Value.Sum(t => t.Columns.Count(c => c.IsComputed)));
        Assert.Equal(TargetKind.Bit, tables["base_instalada_ciclos"].Column("monitoramento")!.Kind);
        Assert.Equal((14, 2), tables["base_instalada_ciclos"].Column("valor_amortizacao")!.DecimalPrecision);
        Assert.Equal(0, tables["base_instalada_ciclos"].Column("created_at")!.DateTimePrecision);
        var rules = ColumnRules.FromChecks(tables["users"].Checks);
        Assert.Equal(["PENDENTE", "ATIVO", "BLOQUEADO", "INATIVO"], rules["status"].AllowedValues);
        Assert.True(ColumnRules.FromChecks(tables["audit_logs"].Checks)["old_values"].MustBeJson);
        Assert.Contains("ciclo_substituto_id", tables["base_instalada_ciclos"].KeyColumns);
        Assert.DoesNotContain("ciclo_codigo", tables["base_instalada_ciclos"].KeyColumns);
        Assert.Equal(56, Model.Value.Sum(t => t.ForeignKeys.Count));
    }

    [Fact]
    public void Acao_para_as_orfas_nas_FKs_do_modelo_real()
    {
        var tables = Model.Value.ToDictionary(t => t.Name);
        (string, string?) Action(string table, string fk) => OrphanResolver.ActionFor(tables[table], tables[table].ForeignKeys.Single(f => f.Name == fk));

        // As órfãs achadas no MySQL (1.188 linhas): todas em FK obrigatória (ou exigida pelo CHECK) — puladas com --skip-orphans.
        Assert.Equal((OrphanActions.PularLinha, null), Action("ciclo_status_history", "ciclo_status_history_ciclo_id_foreign"));
        Assert.Equal((OrphanActions.PularLinha, null), Action("cliente_contratos", "cliente_contratos_cliente_id_foreign"));
        Assert.Equal((OrphanActions.PularLinha, null), Action("cliente_contratos", "cliente_contratos_contrato_id_foreign"));
        Assert.Equal((OrphanActions.PularLinha, "chk_user_project_access_scope"), Action("user_project_access", "user_project_access_projeto_id_foreign"));
        // Anuláveis: a coluna é anulada; a FK para a própria tabela também.
        Assert.Equal((OrphanActions.AnularColuna, null), Action("ativos", "ativos_fabricante_id_foreign"));
        Assert.Equal((OrphanActions.AnularColuna, null), Action("base_instalada_ciclos", "base_instalada_ciclos_ciclo_substituto_id_foreign"));

        // Todas as FKs do modelo apontam para colunas que o registro acompanha (uma chave por tabela referenciada).
        var registry = new ReferenceRegistry(Model.Value);
        Assert.All(Model.Value.SelectMany(t => t.ForeignKeys), fk => Assert.NotNull(registry.Find(fk.PrincipalTable, fk.PrincipalColumns)));
        Assert.All(Model.Value, t => Assert.True(registry.Of(t.Name).Count <= 1, t.Name));
    }

    [Fact]
    public void KeySet_compara_inteiros_de_qualquer_tipo_e_texto_pela_collation()
    {
        var keys = new KeySet();
        Assert.True(keys.Add([12]));
        Assert.False(keys.Add([12L]));                           // int e long: o mesmo id
        Assert.True(keys.Contains([(short)12]));
        Assert.False(keys.Contains([13]));
        Assert.True(keys.Add(["Ação "]));
        Assert.True(keys.Contains(["acao"]));                    // sem caixa/acento, espaço à direita (como a FK no SQL Server)
        Assert.True(keys.Add([1, 2]));
        Assert.True(keys.Contains([1L, 2L]));
        Assert.False(keys.Contains([2, 1]));
        Assert.Equal(3, keys.Count);
        Assert.Equal("12|7", KeySet.Format([12, 7L]));
        Assert.Equal("(valor não numérico omitido)", KeySet.Format(["fulano@empresa.com"])); // nunca o texto no relatório
    }

    [Fact]
    public void Ciclo_entre_tabelas_e_recusado()
    {
        var a = new TableSchema("a", [new ColumnSchema("id", "int", false), new ColumnSchema("b_id", "int", true)], ["id"],
            [new ForeignKeySchema("fk_a_b", ["b_id"], "b", ["id"], false)], [], []);
        var b = new TableSchema("b", [new ColumnSchema("id", "int", false), new ColumnSchema("a_id", "int", true)], ["id"],
            [new ForeignKeySchema("fk_b_a", ["a_id"], "a", ["id"], false)], [], []);
        Assert.Contains("Ciclo de FKs", Assert.Throws<InvalidOperationException>(() => LoadOrder.Sort([a, b])).Message);
    }

    /// <summary>As tabelas do MySQL como o catálogo do Node as descreve (cópia local <c>Schema/catalog.snapshot.json</c> do Data.Tests, tirada do catálogo do Node de 27/11).</summary>
    private static IReadOnlyList<SourceTable> CatalogTables()
    {
        var catalog = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Schema", "catalog.snapshot.json")))!;
        return catalog["tables"]!.AsArray().Select(t => new SourceTable(t!["name"]!.GetValue<string>(), t["columns"]!.AsArray().Select(c =>
        {
            var native = c!["nativeType"]!.GetValue<string>();
            var dataType = native.Split('(', ' ')[0];
            long? length = c["length"]?.GetValue<long>() ?? dataType switch { "text" => 65535, "mediumtext" => 16777215, "longtext" => 4294967295, _ => null };
            if (dataType == "enum") length = new SourceColumn("x", "enum", native, true).EnumValues.Max(v => v.Length);
            return new SourceColumn(c["name"]!.GetValue<string>(), dataType, native, c["nullable"]!.GetValue<bool>(), length,
                c["precision"]?.GetValue<int>(), c["scale"]?.GetValue<int>(), c["generated"] is not null);
        }).ToList())).ToList();
    }

    [Fact]
    public void Plano_contra_o_catalogo_do_MySQL_sem_erros_de_estrutura_e_com_as_17_colunas_geradas_fora()
    {
        var source = CatalogTables().ToDictionary(t => t.Name);
        var plans = LoadOrder.Sort(Model.Value).Select(t => TablePlanner.Plan(t, source.GetValueOrDefault(t.Name))).ToList();
        Assert.Empty(plans.SelectMany(p => p.Issues).Where(i => i.Severity == Severity.Erro).Select(i => i.Message));
        Assert.Empty(plans.SelectMany(p => p.IgnoredSourceColumns));
        Assert.Equal(17, plans.Sum(p => p.SkippedGeneratedColumns.Count));
        Assert.Contains("active_unique_key", plans.Single(p => p.Target.Name == "ativos").SkippedGeneratedColumns);
        Assert.Contains("active_fav_key", plans.Single(p => p.Target.Name == "user_favorites").SkippedGeneratedColumns);
        Assert.All(plans, p => Assert.Equal(p.Target.CopyColumns.Count, p.SourcedColumns.Count)); // todas as colunas do destino vêm da origem
    }

    [Fact]
    public void Plano_acusa_tabela_e_coluna_obrigatoria_ausentes_tipo_incompativel_e_coluna_sem_destino()
    {
        var target = SampleSchema.Tables().Single(t => t.Name == "business_units");
        Assert.True(TablePlanner.Plan(target, null).Blocked);

        var plan = TablePlanner.Plan(target, new SourceTable("business_units",
        [
            new SourceColumn("id", "int", "int unsigned", false), new SourceColumn("name", "blob", "blob", false),
            new SourceColumn("legado", "varchar", "varchar(10)", true, 10),
        ]));
        Assert.True(plan.Blocked);
        Assert.Contains(plan.Issues, i => i is { Column: "code", Kind: "coluna_obrigatoria_ausente_na_origem", Severity: Severity.Erro });
        Assert.Contains(plan.Issues, i => i is { Column: "name", Kind: "tipo_incompativel", Severity: Severity.Erro });
        Assert.Contains(plan.Issues, i => i is { Column: "legado", Kind: "coluna_da_origem_sem_destino", Severity: Severity.Aviso });
        Assert.Equal(["legado"], plan.IgnoredSourceColumns);

        Assert.Null(TablePlanner.Compatibility(new SourceColumn("x", "tinyint", "tinyint(1)", false), new ColumnSchema("x", "bit", false)));
        Assert.Equal(Severity.Aviso, TablePlanner.Compatibility(new SourceColumn("x", "varchar", "varchar(300)", false, 300),
            new ColumnSchema("x", "nvarchar(255)", false))!.Severity);
        Assert.Null(TablePlanner.Compatibility(new SourceColumn("x", "json", "json", true), new ColumnSchema("x", "nvarchar(max)", true)));
        Assert.Null(TablePlanner.Compatibility(new SourceColumn("x", "mediumblob", "mediumblob", false), new ColumnSchema("x", "varbinary(max)", false)));
    }

    private static readonly ColumnSchema Bit = new("b", "bit", false);
    private static readonly ColumnSchema IntColumn = new("i", "int", false);

    [Fact]
    public void Tinyint1_vira_bit_e_valor_diferente_de_0_ou_1_e_avisado()
    {
        Assert.Equal(new Converted(false), ValueConverter.Convert((sbyte)0, Bit));
        Assert.Equal(new Converted(true), ValueConverter.Convert((sbyte)1, Bit));
        Assert.Equal(new Converted(true, IssueKinds.BooleanoForaDe01, Severity.Aviso), ValueConverter.Convert((sbyte)2, Bit));
        Assert.Equal(new Converted(true), ValueConverter.Convert(true, Bit));
        Assert.True(ValueConverter.Convert("x", Bit).IsError);
        Assert.Equal(IssueKinds.NuloEmObrigatoria, ValueConverter.Convert(null, Bit).Issue);
        Assert.Equal(new Converted(null), ValueConverter.Convert(DBNull.Value, new ColumnSchema("b", "bit", true)));
    }

    [Fact]
    public void Inteiros_com_faixa_conferida_int_unsigned_e_bigint_unsigned()
    {
        Assert.Equal(new Converted(42), ValueConverter.Convert(42u, IntColumn));
        Assert.Equal(IssueKinds.InteiroForaDaFaixa, ValueConverter.Convert((uint)int.MaxValue + 1, IntColumn).Issue);
        Assert.Equal(new Converted(9L), ValueConverter.Convert(9ul, new ColumnSchema("r", "bigint", false)));
        Assert.Equal(IssueKinds.InteiroForaDaFaixa, ValueConverter.Convert(ulong.MaxValue, new ColumnSchema("r", "bigint", false)).Issue);
        Assert.Equal(new Converted((short)1), ValueConverter.Convert((sbyte)1, new ColumnSchema("s", "smallint", true)));
        Assert.Equal(IssueKinds.TipoNaoConvertivel, ValueConverter.Convert("12", IntColumn).Issue);
    }

    [Fact]
    public void Decimal_exato_arredondamento_avisado_e_parte_inteira_que_nao_cabe_recusada()
    {
        var money = new ColumnSchema("v", "decimal(14,2)", true);
        var exact = ValueConverter.Convert(1500.00m, money);
        Assert.Equal((1500.00m, (string?)null), ((decimal)exact.Value!, exact.Issue));
        Assert.Equal("1500.00", ((decimal)exact.Value!).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(new Converted(10.13m, IssueKinds.DecimalArredondado, Severity.Aviso), ValueConverter.Convert(10.125m, money));
        Assert.Equal(IssueKinds.DecimalForaDaPrecisao, ValueConverter.Convert(1_000_000_000_000.00m, money).Issue); // 13 dígitos inteiros > 12
        Assert.Equal(new Converted(999_999_999_999.99m), ValueConverter.Convert(999_999_999_999.99m, money));
    }

    [Fact]
    public void Datas_zero_ou_invalidas_relatadas_hora_de_parede_copiada_como_esta_e_precisao_do_datetime2()
    {
        var nullable = new ColumnSchema("d", "datetime2(0)", true);
        var required = new ColumnSchema("d", "datetime2(0)", false);
        var zero = new MySqlDateTime(0, 0, 0, 0, 0, 0, 0);
        Assert.Equal(new Converted(null, IssueKinds.DataInvalidaGravadaNula, Severity.Aviso), ValueConverter.Convert(zero, nullable));
        Assert.Equal(IssueKinds.DataInvalidaObrigatoria, ValueConverter.Convert(zero, required).Issue);
        Assert.True(ValueConverter.Convert(zero, required).IsError);
        Assert.Equal(IssueKinds.DataInvalidaGravadaNula, ValueConverter.Convert(new MySqlDateTime(2026, 2, 30, 0, 0, 0, 0), nullable).Issue); // ALLOW_INVALID_DATES

        // 22h30 de São Paulo (sessão com time_zone '-03:00'): copiado sem conversão de fuso.
        var wall = ValueConverter.Convert(new MySqlDateTime(2026, 11, 30, 22, 30, 15, 0), required);
        Assert.Equal((new DateTime(2026, 11, 30, 22, 30, 15), DateTimeKind.Unspecified), ((DateTime)wall.Value!, ((DateTime)wall.Value!).Kind));
        Assert.Equal(new Converted(new DateTime(2026, 11, 30, 22, 30, 16), IssueKinds.FracaoDeSegundo, Severity.Aviso),
            ValueConverter.Convert(new DateTime(2026, 11, 30, 22, 30, 15, 500), required));
        var date = new ColumnSchema("dia", "date", false);
        Assert.Equal(new Converted(new DateTime(2026, 11, 30)), ValueConverter.Convert(new MySqlDateTime(2026, 11, 30, 0, 0, 0, 0), date));
        Assert.Equal(new Converted(new DateTime(2026, 11, 30), IssueKinds.HoraDescartada, Severity.Aviso),
            ValueConverter.Convert(new DateTime(2026, 11, 30, 10, 0, 0), date));
    }

    [Fact]
    public void Texto_em_UTF16_enum_pela_lista_do_CHECK_sem_caixa_e_JSON_valido()
    {
        var shortText = new ColumnSchema("t", "nvarchar(4)", true);
        Assert.Equal(new Converted("ação"), ValueConverter.Convert("ação", shortText));                 // acentos sem perda
        Assert.Equal(IssueKinds.TextoMaiorQueColuna, ValueConverter.Convert("ab😀😀", shortText).Issue); // 4 caracteres no MySQL, 6 unidades UTF-16
        Assert.Equal(new Converted("a😀"), ValueConverter.Convert("a😀", shortText));

        var status = new ColumnSchema("status", "nvarchar(20)", false);
        var rules = new ColumnRules(["ATIVO", "INATIVO"]);
        Assert.Equal(new Converted("ativo"), ValueConverter.Convert("ativo", status, rules)); // a collation _CI_AI aceita
        Assert.Equal(IssueKinds.ValorForaDaLista, ValueConverter.Convert("", status, rules).Issue); // o '' do enum em modo não estrito

        var json = new ColumnSchema("j", "nvarchar(max)", true);
        var mustBeJson = new ColumnRules(MustBeJson: true);
        Assert.Equal(new Converted("{\"a\": 1, \"b\": [1, 2]}"), ValueConverter.Convert("{\"a\": 1, \"b\": [1, 2]}", json, mustBeJson)); // texto do MySQL como está
        Assert.Equal(IssueKinds.JsonInvalido, ValueConverter.Convert("{nao json", json, mustBeJson).Issue);
        Assert.Equal(IssueKinds.JsonInvalido, ValueConverter.Convert("\"escalar\"", json, mustBeJson).Issue); // o ISJSON recusa escalar
        Assert.Equal(new Converted(null), ValueConverter.Convert(null, json, mustBeJson));

        Assert.Equal(new Converted("12.50"), ValueConverter.Convert(12.50m, new ColumnSchema("t", "nvarchar(10)", true)));
        var bytes = new byte[] { 1, 2, 3 };
        Assert.Same(bytes, ValueConverter.Convert(bytes, new ColumnSchema("c", "varbinary(max)", false)).Value);
        Assert.True(ValueConverter.Convert(bytes, shortText).IsError);
    }

    [Fact]
    public void JSON_das_assinaturas_gravado_em_dobro_e_copiado_como_esta()
    {
        // Etapa 10b (Node de 30/11, utils/storedJson.ts): as versões anteriores gravavam filter_json/headers_json/retry_strategy_json em dobro (texto
        // JSON dentro de texto). A carga não muda dados: as colunas (text no MySQL, nvarchar(max) sem CHECK ISJSON no destino) recebem o texto como
        // está — quem resolve as linhas antigas é a leitura tolerante dos dois backends (readStoredJson / WebhookStoredJson.Read).
        var table = Model.Value.Single(t => t.Name == "webhook_subscriptions");
        var rules = ColumnRules.FromChecks(table.Checks);
        const string emDobro = "\"{\\\"X-Token\\\":\\\"abc\\\"}\"";
        const string umaVez = "{\"delays\":[0,1000]}";
        foreach (var column in new[] { "filter_json", "headers_json", "retry_strategy_json" })
        {
            Assert.False(rules.TryGetValue(column, out var rule) && rule.MustBeJson);
            Assert.Equal(new Converted(emDobro), ValueConverter.Convert(emDobro, table.Column(column)!, rules.GetValueOrDefault(column)));
            Assert.Equal(new Converted(umaVez), ValueConverter.Convert(umaVez, table.Column(column)!, rules.GetValueOrDefault(column)));
            Assert.Equal(new Converted("{x"), ValueConverter.Convert("{x", table.Column(column)!, rules.GetValueOrDefault(column))); // nem o malformado é recusado
        }
    }

    [Fact]
    public void Indice_unico_com_filtro_e_a_comparacao_da_collation()
    {
        var index = new UniqueIndexSchema("ux_fabricantes_bu_nome_active", ["business_unit_id", "nome"], "[deleted_at] IS NULL");
        var tracker = UniqueIndexTracker.Create(index, ["id", "business_unit_id", "nome", "deleted_at"])!;
        Assert.Null(tracker.Add([1, 1, "Dell", null], "id=1"));
        Assert.Null(tracker.Add([2, 1, "DELL", new DateTime(2026, 1, 1)], "id=2")); // excluído: fora do filtro
        Assert.Null(tracker.Add([3, 2, "Dell", null], "id=3"));                    // outra BU
        Assert.Equal("id=1", tracker.Add([4, 1, "délL  ", null], "id=4"));        // sem caixa, sem acento, espaços à direita
        Assert.Null(tracker.Add([5, 1, "Dell Inc", null], "id=5"));

        // Sem filtro: dois NULL colidem no SQL Server (o MySQL aceita).
        var noFilter = UniqueIndexTracker.Create(new UniqueIndexSchema("u", ["x"], null), ["id", "x"])!;
        Assert.Null(noFilter.Add([1, null], "id=1"));
        Assert.Equal("id=1", noFilter.Add([2, null], "id=2"));

        // Filtro com igualdade de texto e de número.
        var active = UniqueIndexTracker.Create(new UniqueIndexSchema("ux", ["ativo_id"], "[deleted_at] IS NULL AND [situacao] = N'ATIVO'"),
            ["ativo_id", "situacao", "deleted_at"])!;
        Assert.Null(active.Add([7, "ATIVO", null], "id=1"));
        Assert.Null(active.Add([7, "ENCERRADO", null], "id=2"));
        Assert.Equal("id=1", active.Add([7, "ativo", null], "id=3"));
        var link = UniqueIndexTracker.Create(new UniqueIndexSchema("ux", ["c"], "[deleted_at] IS NULL AND [ativo] = 1"), ["c", "ativo", "deleted_at"])!;
        Assert.Null(link.Add([1, false, null], "id=1"));
        Assert.Null(link.Add([1, true, null], "id=2"));
        Assert.Equal("id=2", link.Add([1, true, null], "id=3"));

        Assert.Null(UniqueIndexTracker.Create(new UniqueIndexSchema("u", ["x"], "LEN([x]) > 2"), ["x"])); // filtro que não sabe avaliar: fora
        Assert.Null(UniqueIndexTracker.Create(new UniqueIndexSchema("u", ["y"], null), ["x"]));
    }

    [Fact]
    public void Hash_do_conteudo_nao_depende_da_ordem_e_normaliza_os_tipos()
    {
        var a = new RowHasher();
        a.Add([1, "x", 1500.00m, new DateTime(2026, 11, 30), true, null]);
        a.Add([2, "y", 10m, new DateTime(2026, 12, 1), false, new byte[] { 1 }]);
        var b = new RowHasher();
        b.Add([2L, "y", 10.00m, new DateTime(2026, 12, 1), false, new byte[] { 1 }]); // outra ordem; long × int; 10.00 × 10
        b.Add([1, "x", 1500m, new DateTime(2026, 11, 30), true, DBNull.Value]);
        Assert.Equal(a.Value, b.Value);
        var c = new RowHasher();
        c.Add([1, "x ", 1500m, new DateTime(2026, 11, 30), true, null]);
        Assert.NotEqual(RowHasherOf([1, "x", 1500m, new DateTime(2026, 11, 30), true, null]), c.Value); // espaço à direita conta
    }

    private static string RowHasherOf(object?[] row)
    {
        var h = new RowHasher();
        h.Add(row);
        return h.Value;
    }
}
