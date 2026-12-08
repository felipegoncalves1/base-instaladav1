using System.Text.Json;
using Techub.BaseInstalada.DataLoad.Conversion;
using Techub.BaseInstalada.DataLoad.Planning;
using Techub.BaseInstalada.DataLoad.Report;
using Techub.BaseInstalada.DataLoad.Schema;
using Techub.BaseInstalada.DataLoad.Source;

namespace Techub.BaseInstalada.DataLoad.Tests;

/// <summary>
/// Esquema com os casos de linhas órfãs: FK obrigatória em três níveis (business_units ← projetos/ciclos ← histórico), FK anulável (ciclo → projeto),
/// FK para a própria tabela (ciclo_substituto_id) e FK anulável que um CHECK exige preenchida (user_project_access.projeto_id com o escopo).
/// </summary>
internal static class OrphanSchema
{
    private static ColumnSchema Id() => new("id", "int", false, IsIdentity: true);

    private static ColumnSchema Int(string name, bool nullable = false) => new(name, "int", nullable);

    private static ForeignKeySchema Fk(string table, string column, string principal) =>
        new($"{table}_{column}_foreign", [column], principal, ["id"], string.Equals(table, principal, StringComparison.Ordinal));

    public static IReadOnlyList<TableSchema> Tables() =>
    [
        new TableSchema("business_units", [Id(), new ColumnSchema("code", "nvarchar(10)", false)], ["id"], [], [], []),
        new TableSchema("projetos", [Id(), Int("business_unit_id")], ["id"], [Fk("projetos", "business_unit_id", "business_units")], [], []),
        new TableSchema("base_instalada_ciclos",
            [Id(), Int("business_unit_id"), Int("projeto_id", true), Int("ciclo_substituto_id", true), new ColumnSchema("ciclo_codigo", "nvarchar(50)", false)],
            ["id"],
            [
                Fk("base_instalada_ciclos", "business_unit_id", "business_units"), Fk("base_instalada_ciclos", "projeto_id", "projetos"),
                Fk("base_instalada_ciclos", "ciclo_substituto_id", "base_instalada_ciclos"),
            ],
            [], []),
        new TableSchema("ciclo_status_history", [Id(), Int("ciclo_id"), new ColumnSchema("motivo", "nvarchar(500)", true)], ["id"],
            [Fk("ciclo_status_history", "ciclo_id", "base_instalada_ciclos")], [], []),
        new TableSchema("user_project_access", [Id(), Int("projeto_id", true), new ColumnSchema("access_type", "nvarchar(18)", false)], ["id"],
            [Fk("user_project_access", "projeto_id", "projetos")], [],
            [
                new CheckSchema("CK_user_project_access_access_type", "[access_type] IN (N'GLOBAL_BU', N'PROJECT_RESTRICTED')"),
                new CheckSchema("chk_user_project_access_scope",
                    "((([access_type] = N'GLOBAL_BU') and ([projeto_id] is null)) or (([access_type] = N'PROJECT_RESTRICTED') and ([projeto_id] is not null)))"),
            ]),
    ];

    private static SourceColumn SInt(string name, bool nullable = false) => new(name, "int", "int unsigned", nullable);

    /// <summary>
    /// A origem com as órfãs:
    /// projeto 2 → BU 99 (inexistente: pulado);
    /// ciclo 11 → projeto 2 (pulado: anulado, cascata); ciclo 12 → BU 99 (pulado); ciclo 13 → projeto 3 (inexistente: anulado) e substituto 12
    /// (pulado: anulado, cascata); ciclo 14 → substituto 999 (inexistente: anulado);
    /// histórico 101 → ciclo 12 (pulado: pulado, cascata) e 102 → ciclo 500 (inexistente: pulado);
    /// acesso 3 → projeto 2 (pulado) e 4 → projeto 77 (inexistente): anulável, mas o CHECK do escopo exige o projeto — pulados.
    /// </summary>
    public static MemorySource Source() => new MemorySource()
        .Add("business_units", [SInt("id"), new SourceColumn("code", "varchar", "varchar(10)", false, 10)], [1u, "BU1"], [2u, "BU2"])
        .Add("projetos", [SInt("id"), SInt("business_unit_id")], [1u, 1u], [2u, 99u])
        .Add("base_instalada_ciclos",
            [SInt("id"), SInt("business_unit_id"), SInt("projeto_id", true), SInt("ciclo_substituto_id", true), new SourceColumn("ciclo_codigo", "varchar", "varchar(50)", false, 50)],
            [10u, 1u, 1u, 11u, "BI-2026-000010"],
            [11u, 1u, 2u, null, "BI-2026-000011"],
            [12u, 99u, 1u, null, "BI-2026-000099"],
            [13u, 1u, 3u, 12u, "BI-2026-000013"],
            [14u, 1u, null, 999u, "BI-2026-000014"])
        .Add("ciclo_status_history", [SInt("id"), SInt("ciclo_id"), new SourceColumn("motivo", "varchar", "varchar(500)", true, 500)],
            [100u, 10u, "ok"], [101u, 12u, "Fulano de Tal, CPF 123.456.789-00"], [102u, 500u, null], [103u, 11u, null])
        .Add("user_project_access", [SInt("id"), SInt("projeto_id", true), new SourceColumn("access_type", "enum", "enum('GLOBAL_BU','PROJECT_RESTRICTED')", false, 18)],
            [1u, null, "GLOBAL_BU"], [2u, 1u, "PROJECT_RESTRICTED"], [3u, 2u, "PROJECT_RESTRICTED"], [4u, 77u, "PROJECT_RESTRICTED"]);
}

/// <summary>Linhas órfãs (FK apontando para pai inexistente ou pulado): erro sem <c>--skip-orphans</c>; com ela, cascata, anulação, self-FK, relatório e validação.</summary>
public sealed class OrphanTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DataLoadRunner Runner(MemorySource source, MemoryTarget target) => new(source, target, target.Schema, SampleSchema.Migrations);

    private static MemoryTarget Target() => new(OrphanSchema.Tables()) { EnforceForeignKeys = true };

    private static OrphanReport Orphan(LoadReport report, string fk) => report.Tables.SelectMany(t => t.Orphans).Single(o => o.ForeignKey == fk);

    [Fact]
    public async Task Sem_skip_orphans_qualquer_orfa_e_erro_o_dry_run_bloqueia_e_o_execute_recusa_sem_gravar_nada()
    {
        var dry = await Runner(OrphanSchema.Source(), Target()).RunAsync(new DataLoadOptions(DataLoadMode.DryRun), Ct);
        Assert.Equal(Outcomes.Bloqueado, dry.Outcome);
        Assert.Equal(1, Outcomes.ExitCode(dry.Outcome));
        Assert.All(dry.Tables.SelectMany(t => t.Orphans), o => Assert.Equal(Severity.Erro, o.Severity));
        Assert.Equal(1 + 1 + 2 + 2 + 2 + 2, dry.ErrorCount); // projeto, ciclo (BU), ciclo (projeto), ciclo (substituto), histórico, acesso
        Assert.Contains(dry.Messages, m => m.Contains("sem --skip-orphans é erro", StringComparison.Ordinal));
        Assert.Contains("o --execute recusaria", string.Join("\n", dry.Messages));

        // Antes, o execute gravava tabela a tabela e quebrava no meio, na FK do SQL Server: agora recusa na conferência.
        var target = Target();
        var execute = await Runner(OrphanSchema.Source(), target).RunAsync(new DataLoadOptions(DataLoadMode.Execute), Ct);
        Assert.Equal(Outcomes.Bloqueado, execute.Outcome);
        Assert.Equal(["state"], target.Calls);
        Assert.Empty(target.Rows);
    }

    [Fact]
    public async Task Cascata_pai_pulado_deixa_o_filho_orfao_e_ele_tambem_e_pulado()
    {
        var report = await Runner(OrphanSchema.Source(), Target()).RunAsync(new DataLoadOptions(DataLoadMode.DryRun, SkipOrphans: true), Ct);
        Assert.Equal(Outcomes.Ok, report.Outcome);
        Assert.Equal(0, report.ErrorCount);

        var projetos = Orphan(report, "projetos_business_unit_id_foreign");
        Assert.Equal((OrphanActions.PularLinha, 1L, 0L, 0L), (projetos.Action, projetos.SkippedRows, projetos.NulledRows, projetos.ParentSkippedRows));
        Assert.Equal(["99"], projetos.MissingKeys);

        var cicloBu = Orphan(report, "base_instalada_ciclos_business_unit_id_foreign");
        Assert.Equal(1, cicloBu.SkippedRows);
        Assert.Equal(["99"], cicloBu.MissingKeys);

        // O ciclo 12 existe na origem, mas foi pulado (BU 99): o histórico 101 que aponta para ele também é pulado.
        var history = Orphan(report, "ciclo_status_history_ciclo_id_foreign");
        Assert.Equal((OrphanActions.PularLinha, 2L, 1L), (history.Action, history.SkippedRows, history.ParentSkippedRows));
        Assert.Equal(["12", "500"], history.MissingKeys);
        Assert.Equal(["id=101", "id=102"], history.SampleRows);
        Assert.Equal(Severity.Aviso, history.Severity);

        Assert.Equal([0L, 1L, 1L, 2L, 2L], report.Tables.Select(t => t.SkippedOrphanRows));
        Assert.Equal(6, report.OrphanRowsSkipped);
        Assert.Equal(4, report.OrphanValuesNulled);
    }

    [Fact]
    public async Task FK_anulavel_orfa_fica_com_a_coluna_nula_e_aviso_e_a_obrigatoria_pula_a_linha()
    {
        var target = Target();
        var report = await Runner(OrphanSchema.Source(), target).RunAsync(new DataLoadOptions(DataLoadMode.Execute, SkipOrphans: true), Ct);
        Assert.True(report.Outcome == Outcomes.Ok, report.ToText());

        var projeto = Orphan(report, "base_instalada_ciclos_projeto_id_foreign");
        Assert.Equal((OrphanActions.AnularColuna, 0L, 2L, 1L, Severity.Aviso),
            (projeto.Action, projeto.SkippedRows, projeto.NulledRows, projeto.ParentSkippedRows, projeto.Severity));
        Assert.Equal(["2", "3"], projeto.MissingKeys);

        // O destino só recebeu as linhas mantidas, com as FKs anuladas (o dublê confere as FKs como o SQL Server).
        Assert.Equal([1], target.Rows["projetos"].Select(r => r["id"]));
        var ciclos = target.Rows["base_instalada_ciclos"].ToDictionary(r => (int)r["id"]!);
        Assert.Equal([10, 11, 13, 14], ciclos.Keys);
        Assert.Equal(1, ciclos[10]["projeto_id"]);
        Assert.Null(ciclos[11]["projeto_id"]); // projeto 2 pulado
        Assert.Null(ciclos[13]["projeto_id"]); // projeto 3 inexistente
        Assert.Equal([100, 103], target.Rows["ciclo_status_history"].Select(r => r["id"]));
        Assert.Equal(4, report.Tables.Single(t => t.Name == "base_instalada_ciclos").CopiedRows);
    }

    [Fact]
    public async Task FK_para_a_propria_tabela_orfa_e_anulada_quando_o_ciclo_referenciado_foi_pulado_ou_nao_existe()
    {
        var target = Target();
        var report = await Runner(OrphanSchema.Source(), target).RunAsync(new DataLoadOptions(DataLoadMode.Execute, SkipOrphans: true), Ct);
        Assert.True(report.Outcome == Outcomes.Ok, report.ToText());

        var self = Orphan(report, "base_instalada_ciclos_ciclo_substituto_id_foreign");
        Assert.Equal((OrphanActions.AnularColuna, 0L, 2L, 1L), (self.Action, self.SkippedRows, self.NulledRows, self.ParentSkippedRows));
        Assert.Equal(["12", "999"], self.MissingKeys); // 12 pulado (cascata), 999 inexistente
        Assert.Equal(["id=13", "id=14"], self.SampleRows);

        var ciclos = target.Rows["base_instalada_ciclos"].ToDictionary(r => (int)r["id"]!);
        Assert.Equal(11, ciclos[10]["ciclo_substituto_id"]); // válido: gravado no fim, como antes
        Assert.Null(ciclos[13]["ciclo_substituto_id"]);
        Assert.Null(ciclos[14]["ciclo_substituto_id"]);
        Assert.Contains("FK para a própria tabela, gravada no fim: anula a coluna", report.ToText());

        // A SEQUENCE é calculada sobre os ciclos mantidos (o 12, pulado, tinha o maior sufixo): origem e destino batem.
        Assert.Equal((15L, 15L), (report.Sequence!.FromSource, report.Sequence.AppliedOnTarget!.Value));
    }

    [Fact]
    public async Task FK_anulavel_que_um_CHECK_exige_preenchida_pula_a_linha_em_vez_de_anular()
    {
        var target = Target();
        var report = await Runner(OrphanSchema.Source(), target).RunAsync(new DataLoadOptions(DataLoadMode.Execute, SkipOrphans: true), Ct);
        Assert.True(report.Outcome == Outcomes.Ok, report.ToText());

        var access = Orphan(report, "user_project_access_projeto_id_foreign");
        Assert.Equal((OrphanActions.PularLinha, "chk_user_project_access_scope", 2L, 0L, 1L),
            (access.Action, access.NullingForbiddenBy, access.SkippedRows, access.NulledRows, access.ParentSkippedRows));
        Assert.Equal(["2", "77"], access.MissingKeys);
        Assert.Equal([1, 2], target.Rows["user_project_access"].Select(r => r["id"])); // PROJECT_RESTRICTED sem projeto não vira linha (nem GLOBAL_BU)
        Assert.Contains("anulável, mas o CHECK chk_user_project_access_scope a exige preenchida: pula a linha", report.ToText());
    }

    [Fact]
    public async Task Validacao_compara_o_destino_com_a_origem_filtrada()
    {
        var source = OrphanSchema.Source();
        var target = Target();
        var report = await Runner(source, target).RunAsync(new DataLoadOptions(DataLoadMode.Execute, SkipOrphans: true), Ct);
        Assert.True(report.Outcome == Outcomes.Ok, report.ToText());
        Assert.All(report.Tables, t => Assert.True(t.Validation!.Ok, t.Name));

        // Ciclos: a origem tem 5 linhas e as somas brutas id=60, bu=103, projeto=7, substituto=1022; a filtrada tira o ciclo 12 e as 4 FKs anuladas.
        var raw = await source.AggregateAsync("base_instalada_ciclos", ["id", "business_unit_id", "projeto_id", "ciclo_substituto_id"], Ct);
        Assert.Equal((5L, 60L, 103L, 7L, 1022L), (raw.Count, raw.Sums["id"], raw.Sums["business_unit_id"], raw.Sums["projeto_id"], raw.Sums["ciclo_substituto_id"]));
        var ciclos = report.Tables.Single(t => t.Name == "base_instalada_ciclos").Validation!;
        Assert.Equal((4L, 4L, 1L, 4L), (ciclos.SourceCount, ciclos.TargetCount, ciclos.OrphanRowsSkipped, ciclos.OrphanValuesNulled));
        Assert.Equal(new Dictionary<string, long> { ["id"] = 48, ["business_unit_id"] = 4, ["projeto_id"] = 1, ["ciclo_substituto_id"] = 11 }, ciclos.SourceSums);
        Assert.Equal(ciclos.SourceSums, ciclos.TargetSums);
        Assert.Equal(ciclos.LoadedHash, ciclos.TargetHash);
        Assert.StartsWith("4:", ciclos.LoadedHash, StringComparison.Ordinal); // hash só das linhas mantidas

        var history = report.Tables.Single(t => t.Name == "ciclo_status_history").Validation!;
        Assert.Equal((2L, 2L, 2L, 0L), (history.SourceCount, history.TargetCount, history.OrphanRowsSkipped, history.OrphanValuesNulled));
        Assert.Contains(report.Messages, m => m.Contains("origem filtrada: sem as 6 linha(s) órfã(s) pulada(s) e com 4 valor(es) de FK anulado(s)", StringComparison.Ordinal));

        // A validação filtrada continua acusando conteúdo que não chegou igual.
        var corrupted = new MemoryTarget(OrphanSchema.Tables())
        {
            Corrupt = (table, column, value) => table == "base_instalada_ciclos" && column == "projeto_id" && value is null ? 2 : value,
        };
        var diverge = await Runner(OrphanSchema.Source(), corrupted).RunAsync(new DataLoadOptions(DataLoadMode.Execute, SkipOrphans: true), Ct);
        Assert.Equal(Outcomes.Falhou, diverge.Outcome);
        var text = diverge.ToText();
        Assert.Contains("DIVERGE", text);
        Assert.Contains("origem 4 (filtrada: sem 1 órfã(s) pulada(s), 4 FK(s) anulada(s))", text);
    }

    [Fact]
    public async Task Relatorio_por_FK_com_ate_20_valores_ausentes_totais_e_sem_dados_pessoais()
    {
        var source = OrphanSchema.Source();
        for (var i = 0u; i < 25; i++) source.Tables["ciclo_status_history"].Rows.Add([200u + i, 1000u + i, "nota pessoal de beltrano@empresa.com.br"]);

        var report = await Runner(source, Target()).RunAsync(new DataLoadOptions(DataLoadMode.DryRun, SkipOrphans: true), Ct);
        Assert.Equal(Outcomes.Ok, report.Outcome);
        var history = Orphan(report, "ciclo_status_history_ciclo_id_foreign");
        Assert.Equal((27L, 27L), (history.SkippedRows, history.MissingKeyCount));
        Assert.Equal(OrphanTally.MaxMissingKeys, history.MissingKeys.Count);
        Assert.Equal(["12", "500", "1000", "1001"], history.MissingKeys.Take(4));
        Assert.Equal(OrphanTally.MaxSampleRows, history.SampleRows.Count);
        Assert.Equal(27 + 6 - 2, report.OrphanRowsSkipped);
        Assert.Equal(4, report.OrphanValuesNulled);
        Assert.Equal(27 + 1 + 1 + 2 + 2 + 2, report.WarningCount);

        var text = report.ToText();
        Assert.Contains("Modo: dry-run (--skip-orphans)", text);
        Assert.Contains("Órfãs (--skip-orphans): 31 linha(s) pulada(s) e 4 valor(es) de FK anulado(s).", text);
        Assert.Contains("aviso órfãs ciclo_status_history_ciclo_id_foreign (ciclo_id → base_instalada_ciclos.id, coluna obrigatória: pula a linha): " +
                        "27 pulada(s), 0 anulada(s); 1 por pai pulado (cascata); 27 valor(es) ausente(s) no pai: 12, 500, 1000", text);
        Assert.Contains("1017 …", text); // o 20º valor e a indicação de que há mais
        Assert.Contains("linhas órfãs: 27 linha(s) pulada(s) na tabela", text);

        var json = report.ToJson();
        foreach (var output in new[] { text, json })
        {
            Assert.DoesNotContain("Fulano", output);
            Assert.DoesNotContain("beltrano", output);
            Assert.DoesNotContain("BU1", output);
        }
        using var parsed = JsonDocument.Parse(json);
        var root = parsed.RootElement;
        Assert.True(root.GetProperty("skip_orphans").GetBoolean());
        Assert.Equal(31, root.GetProperty("orphan_rows_skipped").GetInt64());
        Assert.Equal(4, root.GetProperty("orphan_values_nulled").GetInt64());
        var table = root.GetProperty("tables").EnumerateArray().Single(t => t.GetProperty("name").GetString() == "ciclo_status_history");
        Assert.Equal(27, table.GetProperty("skipped_orphan_rows").GetInt64());
        var orphan = table.GetProperty("orphans")[0];
        Assert.Equal("ciclo_status_history_ciclo_id_foreign", orphan.GetProperty("foreign_key").GetString());
        Assert.Equal("pular_linha", orphan.GetProperty("action").GetString());
        Assert.Equal("Aviso", orphan.GetProperty("severity").GetString());
        Assert.Equal(27, orphan.GetProperty("skipped_rows").GetInt64());
        Assert.Equal(0, orphan.GetProperty("nulled_rows").GetInt64());
        Assert.Equal(20, orphan.GetProperty("missing_keys").GetArrayLength());
        Assert.Equal(27, orphan.GetProperty("missing_key_count").GetInt64());

        // Sem a opção, o mesmo relatório como erro e no condicional.
        var blocked = await Runner(source, Target()).RunAsync(new DataLoadOptions(DataLoadMode.DryRun), Ct);
        var blockedText = blocked.ToText();
        Assert.Contains("Órfãs (ERRO — sem --skip-orphans nada é gravado): 31 linha(s) seriam puladas e 4 valor(es) de FK seriam anulados com --skip-orphans.", blockedText);
        Assert.Contains("ERRO  órfãs ciclo_status_history_ciclo_id_foreign", blockedText);
        Assert.Contains("27 seriam puladas, 0 seriam anuladas com --skip-orphans", blockedText);
    }

    [Fact]
    public async Task Sem_orfas_nada_muda_e_a_opcao_e_inofensiva()
    {
        var source = OrphanSchema.Source();
        source.Tables["projetos"].Rows.RemoveAt(1);                       // projeto 2
        source.Tables["base_instalada_ciclos"].Rows.Clear();
        source.Tables["base_instalada_ciclos"].Rows.Add([10u, 1u, 1u, 11u, "BI-2026-000010"]);
        source.Tables["base_instalada_ciclos"].Rows.Add([11u, 2u, null, null, "BI-2026-000011"]);
        source.Tables["ciclo_status_history"].Rows.RemoveAll(r => (uint)r[1]! is not (10u or 11u));
        source.Tables["user_project_access"].Rows.RemoveAll(r => (uint)r[0]! > 2);

        foreach (var skip in new[] { false, true })
        {
            var target = Target();
            var report = await Runner(source, target).RunAsync(new DataLoadOptions(DataLoadMode.Execute, SkipOrphans: skip), Ct);
            Assert.True(report.Outcome == Outcomes.Ok, report.ToText());
            Assert.False(report.HasOrphans);
            Assert.Equal(0, report.OrphanRowsSkipped);
            Assert.All(report.Tables, t => Assert.Equal(t.SourceRows, t.CopiedRows));
            Assert.DoesNotContain("Órfãs (", report.ToText());
            Assert.DoesNotContain("órfãs ", report.ToText());
        }
    }
}
