using System.Text.Json;
using Techub.BaseInstalada.DataLoad.Conversion;
using Techub.BaseInstalada.DataLoad.Planning;
using Techub.BaseInstalada.DataLoad.Report;

namespace Techub.BaseInstalada.DataLoad.Tests;

/// <summary>A carga de ponta a ponta sobre origem e destino em memória: recusas, truncate, cópia com ids, FK adiada, reseed, SEQUENCE, validação e relatório.</summary>
public sealed class RunnerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DataLoadRunner Runner(MemorySource source, MemoryTarget target) =>
        new(source, target, target.Schema, SampleSchema.Migrations);

    private static MemorySource ValidSource() => SampleSchema.Source(
        SampleSchema.Ciclo(10, "BI-2026-000007", substituto: 11, monitoramento: 1, json: "{\"a\": 1}"),
        SampleSchema.Ciclo(11, "BI-2025-000012", situacao: "ENCERRADO"),
        SampleSchema.Ciclo(12, "INT-TMP-0f8fad5b-d9cb-469f-a165-70867728950e", valor: null));

    [Fact]
    public async Task Dry_run_so_le_conta_confere_e_nao_grava_nada()
    {
        var target = new MemoryTarget(SampleSchema.Tables());
        var report = await Runner(ValidSource(), target).RunAsync(new DataLoadOptions(DataLoadMode.DryRun), Ct);

        Assert.Equal(Outcomes.Ok, report.Outcome);
        Assert.Equal(["state"], target.Calls); // nenhuma gravação
        Assert.Equal(["business_units", "base_instalada_ciclos", "user_preferences"], report.Tables.Select(t => t.Name));
        Assert.Equal([2L, 3L, 1L], report.Tables.Select(t => t.SourceRows!.Value));
        Assert.Equal(["knex_migrations"], report.SkippedSourceTables);
        Assert.Equal(["single_active_cycle_key"], report.Tables[1].SkippedGeneratedColumns);
        Assert.Equal(["ciclo_substituto_id"], report.Tables[1].DeferredColumns);
        Assert.Equal(13, report.Sequence!.FromSource); // maior sufixo "BI-…" (12) + 1; o INT-TMP fica de fora
        Assert.Contains("Dry-run: nada foi gravado.", report.Messages);
    }

    [Fact]
    public async Task Execute_copia_com_os_ids_FK_adiada_reseed_sequence_e_valida()
    {
        var target = new MemoryTarget(SampleSchema.Tables());
        var report = await Runner(ValidSource(), target).RunAsync(new DataLoadOptions(DataLoadMode.Execute, BatchSize: 2), Ct);

        Assert.Equal(Outcomes.Ok, report.Outcome);
        Assert.Equal(["state", "load:business_units", "load:base_instalada_ciclos", "load:user_preferences", "reseed:business_units",
            "reseed:base_instalada_ciclos", "sequence"], target.Calls); // user_preferences não tem identidade
        var ciclos = target.Rows["base_instalada_ciclos"];
        Assert.Equal([10, 11, 12], ciclos.Select(c => c["id"]));                      // ids da origem
        Assert.Equal(11, ciclos[0]["ciclo_substituto_id"]);                           // gravada depois (a linha 11 vem depois da 10)
        Assert.Equal((true, false), ((bool)ciclos[0]["monitoramento"]!, (bool)ciclos[1]["monitoramento"]!));
        Assert.Equal(1500.00m, ciclos[0]["valor_amortizacao"]);
        Assert.Null(ciclos[2]["valor_amortizacao"]);
        Assert.Equal(new DateTime(2026, 11, 30, 22, 30, 0), ciclos[0]["created_at"]); // horário de parede, sem conversão
        Assert.False(ciclos[0].ContainsKey("single_active_cycle_key"));                // computada: não copiada
        Assert.Equal((13L, 13L), (report.Sequence!.FromSource, report.Sequence.AppliedOnTarget!.Value));
        Assert.All(report.Tables, t => Assert.True(t.Validation!.Ok, t.Name));
        Assert.Equal(3, report.Tables[1].Validation!.TargetCount);
        Assert.Equal(10 + 11 + 12, report.Tables[1].Validation!.TargetSums["id"]);
        Assert.Equal(11, report.Tables[1].Validation!.TargetSums["ciclo_substituto_id"]);
        Assert.True(report.Tables[1].IdentityReseeded);
        Assert.False(report.Tables[2].IdentityReseeded);
    }

    [Fact]
    public async Task Destino_com_linhas_recusa_sem_truncate_e_com_truncate_apaga_na_ordem_inversa()
    {
        var target = new MemoryTarget(SampleSchema.Tables()).Seed("business_units", new Dictionary<string, object?> { ["id"] = 99, ["code"] = "X", ["name"] = "Y" });
        var refused = await Runner(ValidSource(), target).RunAsync(new DataLoadOptions(DataLoadMode.Execute), Ct);
        Assert.Equal(Outcomes.Recusado, refused.Outcome);
        Assert.Equal(2, Outcomes.ExitCode(refused.Outcome));
        Assert.Equal(["state"], target.Calls);
        Assert.Contains(refused.Messages, m => m.Contains("business_units=1", StringComparison.Ordinal) && m.Contains("--truncate-target", StringComparison.Ordinal));

        // O dry-run avisa o que o execute faria.
        var dry = await Runner(ValidSource(), target).RunAsync(new DataLoadOptions(DataLoadMode.DryRun), Ct);
        Assert.Contains(dry.Messages, m => m.Contains("o --execute recusaria", StringComparison.Ordinal));

        target.Calls.Clear();
        var report = await Runner(ValidSource(), target).RunAsync(new DataLoadOptions(DataLoadMode.Execute, TruncateTarget: true), Ct);
        Assert.Equal(Outcomes.Ok, report.Outcome);
        Assert.Equal("delete:user_preferences,base_instalada_ciclos,business_units", target.Calls[1]);
        Assert.Equal([1, 2], target.Rows["business_units"].Select(r => r["id"]));
    }

    [Fact]
    public async Task Destino_sem_as_migrations_ou_a_sequence_e_recusado_tambem_no_dry_run()
    {
        var target = new MemoryTarget(SampleSchema.Tables()) { Sequence = false };
        target.AppliedMigrations.RemoveAt(1);
        var dry = await Runner(ValidSource(), target).RunAsync(new DataLoadOptions(DataLoadMode.DryRun), Ct);
        Assert.Equal(Outcomes.Recusado, dry.Outcome);
        Assert.Contains(dry.Messages, m => m.Contains("20261129195149_AddCicloCodigoSequence", StringComparison.Ordinal));
        Assert.Contains(dry.Messages, m => m.Contains("SEQUENCE", StringComparison.Ordinal));

        var execute = await Runner(ValidSource(), target).RunAsync(new DataLoadOptions(DataLoadMode.Execute), Ct);
        Assert.Equal(Outcomes.Recusado, execute.Outcome);
        Assert.DoesNotContain(target.Calls, c => c.StartsWith("load:", StringComparison.Ordinal));

        var noHistory = new MemoryTarget(SampleSchema.Tables()) { MigrationsTable = false };
        Assert.Contains(DataLoadRunner.Refusals(await noHistory.ReadStateAsync(noHistory.Schema, Ct), SampleSchema.Migrations),
            r => r.Contains("__EFMigrationsHistory", StringComparison.Ordinal));
        var extra = new MemoryTarget(SampleSchema.Tables());
        extra.AppliedMigrations.Add("20270101000000_Futura");
        Assert.Contains(DataLoadRunner.Refusals(await extra.ReadStateAsync(extra.Schema, Ct), SampleSchema.Migrations),
            r => r.Contains("não conhece", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Erros_nos_dados_bloqueiam_o_execute_sem_gravar_e_o_relatorio_nao_traz_os_valores()
    {
        var source = SampleSchema.Source(
            SampleSchema.Ciclo(10, "BI-2026-000001"),
            SampleSchema.Ciclo(11, "BI-2026-000002", situacao: "RASCUNHO", json: "{nao json"),
            SampleSchema.Ciclo(12, "BI-2026-000003", createdAt: new MySqlConnector.MySqlDateTime(0, 0, 0, 0, 0, 0, 0)),
            SampleSchema.Ciclo(13, "bi-2026-000001 ")); // duplicado sob a collation: aviso
        source.Tables["business_units"].Rows.Add([3u, "BU-MUITO-LONGO-PARA-A-COLUNA", "fulano.de.tal@empresa.com.br"]);
        var target = new MemoryTarget(SampleSchema.Tables());

        var report = await Runner(source, target).RunAsync(new DataLoadOptions(DataLoadMode.Execute), Ct);
        Assert.Equal(Outcomes.Bloqueado, report.Outcome);
        Assert.Equal(1, Outcomes.ExitCode(report.Outcome));
        Assert.Equal(["state"], target.Calls);

        var ciclos = report.Tables.Single(t => t.Name == "base_instalada_ciclos").Issues;
        Assert.Contains(ciclos, i => i is { Column: "situacao", Kind: IssueKinds.ValorForaDaLista, Severity: Severity.Erro, Count: 1 } && i.SampleKeys.SequenceEqual(["id=11"]));
        Assert.Contains(ciclos, i => i is { Column: "metadata_json", Kind: IssueKinds.JsonInvalido, Count: 1 });
        Assert.Contains(ciclos, i => i is { Column: "created_at", Kind: IssueKinds.DataInvalidaGravadaNula, Severity: Severity.Aviso });
        Assert.Contains(ciclos, i => i is { Kind: IssueKinds.PossivelDuplicidade, Severity: Severity.Aviso } && i.SampleKeys.SequenceEqual(["id=13"])
                                      && i.Detail!.Contains("base_instalada_ciclos_ciclo_codigo_unique", StringComparison.Ordinal));
        var bus = report.Tables.Single(t => t.Name == "business_units").Issues;
        Assert.Contains(bus, i => i is { Column: "code", Kind: IssueKinds.TextoMaiorQueColuna } && i.SampleKeys.SequenceEqual(["id=3"]));

        var text = report.ToText();
        var json = report.ToJson();
        foreach (var output in new[] { text, json })
        {
            Assert.DoesNotContain("fulano.de.tal", output);       // nenhum valor das linhas
            Assert.DoesNotContain("BU-MUITO-LONGO", output);
            Assert.DoesNotContain("RASCUNHO", output);
            Assert.DoesNotContain("Server=", output);              // nenhuma connection string
        }
        Assert.Contains("BLOQUEADO", text);
        Assert.Contains("ERRO  situacao: valor_fora_da_lista_do_check ×1", text);
        using var parsed = JsonDocument.Parse(json);
        Assert.Equal("bloqueado", parsed.RootElement.GetProperty("outcome").GetString());
        Assert.Equal("Erro", parsed.RootElement.GetProperty("tables")[1].GetProperty("issues").EnumerateArray()
            .First(i => i.GetProperty("kind").GetString() == IssueKinds.ValorForaDaLista).GetProperty("severity").GetString());

        // O mesmo no dry-run: bloqueado (o execute recusaria).
        var dry = await Runner(source, new MemoryTarget(SampleSchema.Tables())).RunAsync(new DataLoadOptions(DataLoadMode.DryRun), Ct);
        Assert.Equal(Outcomes.Bloqueado, dry.Outcome);
    }

    [Fact]
    public async Task Tabela_ausente_na_origem_bloqueia()
    {
        var source = ValidSource();
        source.Tables.Remove("user_preferences");
        var report = await Runner(source, new MemoryTarget(SampleSchema.Tables())).RunAsync(new DataLoadOptions(DataLoadMode.DryRun), Ct);
        Assert.Equal(Outcomes.Bloqueado, report.Outcome);
        Assert.Contains(report.Tables.Single(t => t.Name == "user_preferences").Issues, i => i.Kind == "tabela_ausente_na_origem");
    }

    [Fact]
    public async Task Falha_na_copia_para_e_relata_sem_validar()
    {
        var target = new MemoryTarget(SampleSchema.Tables()) { FailOn = "base_instalada_ciclos" };
        var report = await Runner(ValidSource(), target).RunAsync(new DataLoadOptions(DataLoadMode.Execute), Ct);
        Assert.Equal(Outcomes.Falhou, report.Outcome);
        Assert.Equal(4, Outcomes.ExitCode(report.Outcome));
        Assert.Contains("FOREIGN KEY", report.Tables[1].Error);
        Assert.DoesNotContain(target.Calls, c => c.StartsWith("reseed:", StringComparison.Ordinal) || c == "sequence");
        Assert.Contains(report.Messages, m => m.Contains("--truncate-target", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Validacao_acusa_conteudo_que_nao_chegou_igual()
    {
        var target = new MemoryTarget(SampleSchema.Tables())
        {
            Corrupt = (table, column, value) => table == "business_units" && column == "name" && value is string s ? s.TrimEnd('a') : value,
        };
        var report = await Runner(ValidSource(), target).RunAsync(new DataLoadOptions(DataLoadMode.Execute), Ct);
        Assert.Equal(Outcomes.Falhou, report.Outcome);
        var validation = report.Tables.Single(t => t.Name == "business_units").Validation!;
        Assert.False(validation.Ok);
        Assert.Equal(validation.SourceCount, validation.TargetCount); // contagem igual, conteúdo diferente
        Assert.NotEqual(validation.LoadedHash, validation.TargetHash);
        Assert.Contains("DIVERGE", report.ToText());
    }

    [Fact]
    public void Relatorio_gravado_em_texto_e_JSON()
    {
        var report = new LoadReport { Mode = "dry-run", StartedAtUtc = new DateTime(2026, 11, 30, 18, 0, 0, DateTimeKind.Utc) };
        report.Tables.Add(new TableReport { Order = 1, Name = "clientes", SourceRows = 3, TargetRowsBefore = 0 });
        var directory = Path.Combine(Path.GetTempPath(), $"bi-dataload-{Guid.NewGuid():N}");
        try
        {
            var (text, json) = report.Save(directory);
            Assert.EndsWith("dataload-dry-run-20261130-180000.txt", text);
            Assert.Contains("clientes", File.ReadAllText(text));
            using var parsed = JsonDocument.Parse(File.ReadAllText(json));
            Assert.Equal("dry-run", parsed.RootElement.GetProperty("mode").GetString());
            Assert.Equal(3, parsed.RootElement.GetProperty("tables")[0].GetProperty("source_rows").GetInt64());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}

/// <summary>SEQUENCE do código do ciclo e as opções da linha de comando.</summary>
public sealed class SequenceAndOptionsTests
{
    [Fact]
    public void Proximo_numero_da_sequence_com_a_regra_do_script()
    {
        Assert.Equal(1, CicloCodigoSequencePlan.NextValue([]));
        Assert.Equal(1, CicloCodigoSequencePlan.NextValue(["INT-TMP-0f8fad5b-d9cb-469f-a165-70867728950e", null, "X-1"]));
        Assert.Equal(13, CicloCodigoSequencePlan.NextValue(["BI-2026-000007", "BI-2025-000012", "INT-TMP-99999"]));
        Assert.Equal(1000000, CicloCodigoSequencePlan.NextValue(["BI-2026-999999"]));     // não reinicia por ano; passa de 6 dígitos
        Assert.Equal(43, CicloCodigoSequencePlan.NextValue(["bi-2026-000042"]));          // LIKE sem caixa
        Assert.Equal(6, CicloCodigoSequencePlan.NextValue(["BI-2026-ABC", "BI-2026-5"])); // TRY_CAST nulo é ignorado
        Assert.Equal(1, CicloCodigoSequencePlan.NextValue(["BI-2026-"]));                 // sufixo vazio = TRY_CAST('') = 0
        Assert.Equal(8, CicloCodigoSequencePlan.NextValue(["BI-2026- 7 "]));              // espaços nas pontas
        Assert.Equal(1, CicloCodigoSequencePlan.NextValue(["BI-2026-99999999999999999999"])); // estoura bigint: nulo
        Assert.False(CicloCodigoSequencePlan.IsBiCode("BI-2026"));                        // sem o segundo "-"
        Assert.Null(CicloCodigoSequencePlan.TryCastBigint("1.0"));
        Assert.Equal(5, CicloCodigoSequencePlan.TryCastBigint("+5"));
    }

    [Fact]
    public void Script_da_ferramenta_usa_o_mesmo_calculo_do_docs_carga_ciclo_codigo_sql()
    {
        static string Normalize(string sql) => string.Join(' ', sql.Split((char[])[' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));
        var doc = Normalize(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Docs", "carga-ciclo-codigo.sql")));
        var tool = Normalize(CicloCodigoSequencePlan.AdjustSql);
        const string calculo =
            "SELECT ISNULL(MAX(TRY_CAST(CASE WHEN CHARINDEX(N'-', [ciclo_codigo]) > 0 THEN RIGHT([ciclo_codigo], CHARINDEX(N'-', REVERSE([ciclo_codigo])) - 1) END AS bigint)), 0) + 1 FROM [dbo].[base_instalada_ciclos] WHERE [ciclo_codigo] LIKE N'BI-%-%');";
        Assert.Contains(calculo, doc);
        Assert.Contains(calculo, tool);
        Assert.Contains("N'ALTER SEQUENCE [dbo].[seq_base_instalada_ciclo_codigo] RESTART WITH ' + CAST(@proximo AS nvarchar(20)) + N';'", tool);
    }

    [Fact]
    public void Opcoes_da_linha_de_comando()
    {
        var (options, error, help) = DataLoadOptions.Parse(["--dry-run"]);
        Assert.Equal((DataLoadMode.DryRun, false, 5000, 600, "dataload-reports", (string?)null, false),
            (options!.Mode, options.TruncateTarget, options.BatchSize, options.CommandTimeoutSeconds, options.ReportDirectory, error, help));
        (options, _, _) = DataLoadOptions.Parse(["--execute", "--truncate-target", "--batch-size", "1000", "--timeout", "30", "--report-dir", "rel"]);
        Assert.Equal((DataLoadMode.Execute, true, 1000, 30, "rel", false), (options!.Mode, options.TruncateTarget, options.BatchSize, options.CommandTimeoutSeconds,
            options.ReportDirectory, options.SkipOrphans));
        Assert.True(DataLoadOptions.Parse(["--dry-run", "--skip-orphans"]).Options!.SkipOrphans);
        Assert.True(DataLoadOptions.Parse(["--execute", "--truncate-target", "--skip-orphans"]).Options!.SkipOrphans);
        Assert.Contains("--skip-orphans", DataLoadOptions.Usage);
        Assert.True(DataLoadOptions.Parse(["--help"]).Help);
        Assert.Contains("--dry-run", DataLoadOptions.Parse([]).Error);
        Assert.Contains("não os dois", DataLoadOptions.Parse(["--dry-run", "--execute"]).Error);
        Assert.Contains("inteiro positivo", DataLoadOptions.Parse(["--execute", "--batch-size", "0"]).Error);
        Assert.Contains("desconhecido", DataLoadOptions.Parse(["--execute", "--connection", "Server=x"]).Error);
        Assert.Contains("BI_DATALOAD_MYSQL", DataLoadOptions.Usage);
    }

    /// <summary>
    /// Bloco B15 (ABI-15, critério "Script"): sem as variáveis de ambiente do banco, a ferramenta de importação para com a mensagem de configuração
    /// ausente — nenhuma credencial vem do código.
    /// </summary>
    [Fact]
    public void Sem_as_variaveis_de_ambiente_do_banco_para_com_a_mensagem_de_configuracao_ausente()
    {
        var ausentes = DataLoadOptions.VariaveisAusentes(_ => null);
        Assert.Equal([DataLoadOptions.MySqlVariable, DataLoadOptions.SqlServerVariable], ausentes);
        var mensagem = DataLoadOptions.ConfiguracaoAusente(ausentes);
        Assert.StartsWith("Configuração ausente: defina a(s) variável(is) de ambiente BI_DATALOAD_MYSQL, ConnectionStrings__BaseInstalada", mensagem);
        Assert.Equal([DataLoadOptions.SqlServerVariable],
            DataLoadOptions.VariaveisAusentes(v => v == DataLoadOptions.MySqlVariable ? "Server=origem" : " "));
        Assert.Empty(DataLoadOptions.VariaveisAusentes(_ => "definida"));
    }
}
