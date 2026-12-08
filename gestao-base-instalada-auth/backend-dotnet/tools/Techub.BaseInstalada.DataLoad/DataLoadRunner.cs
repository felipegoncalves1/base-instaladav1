using System.Runtime.CompilerServices;
using Techub.BaseInstalada.DataLoad.Conversion;
using Techub.BaseInstalada.DataLoad.Planning;
using Techub.BaseInstalada.DataLoad.Report;
using Techub.BaseInstalada.DataLoad.Schema;
using Techub.BaseInstalada.DataLoad.Source;
using Techub.BaseInstalada.DataLoad.Target;

namespace Techub.BaseInstalada.DataLoad;

/// <summary>
/// A carga, de ponta a ponta, sobre as portas <see cref="ISourceDatabase"/>/<see cref="ITargetDatabase"/> (testável com dublês em memória):
/// <list type="number">
/// <item>ordem das tabelas pelas FKs do modelo (<see cref="LoadOrder"/>), tabelas de controle do Knex de fora;</item>
/// <item>situação do destino: migrations do EF aplicadas, SEQUENCE, tabelas/colunas do modelo e linhas existentes;</item>
/// <item>plano por tabela (colunas origem × destino, tipos — <see cref="TablePlanner"/>) e a conferência de TODAS as linhas da origem: conversões,
/// valores que não cabem, datas zero, JSON, listas dos CHECKs, duplicidades prováveis nos índices únicos (<see cref="TableAnalysis"/>) e as linhas
/// órfãs — FK cujo valor não existe entre as linhas mantidas do pai, em cascata (<see cref="OrphanResolver"/>): sem <c>--skip-orphans</c>, erro; com
/// ela, linha pulada (FK obrigatória) ou coluna anulada (FK anulável), com aviso;</item>
/// <item><c>--dry-run</c>: relatório e fim (nada gravado);</item>
/// <item><c>--execute</c>: recusa se o destino não está pronto, se já tem linhas sem <c>--truncate-target</c> ou se houve qualquer erro; senão apaga (se
/// pedido), copia tabela a tabela numa transação cada (ids preservados, órfãs puladas/anuladas, FK para a própria tabela depois), reinicia as
/// identidades, ajusta a SEQUENCE do código do ciclo e valida cada tabela contra a origem filtrada (contagem, somas das colunas-chave e hash do
/// conteúdo).</item>
/// </list>
/// </summary>
public sealed class DataLoadRunner(
    ISourceDatabase source,
    ITargetDatabase target,
    IReadOnlyList<TableSchema> schema,
    IReadOnlyList<string> expectedMigrations,
    TimeProvider? time = null,
    Action<string>? log = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public async Task<LoadReport> RunAsync(DataLoadOptions options, CancellationToken cancellationToken = default)
    {
        var report = new LoadReport
        {
            Mode = options.Mode == DataLoadMode.DryRun ? "dry-run" : "execute",
            TruncateTarget = options.TruncateTarget,
            SkipOrphans = options.SkipOrphans,
            StartedAtUtc = _time.GetUtcNow().UtcDateTime,
        };
        try
        {
            await RunCoreAsync(report, options, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            report.Outcome = Outcomes.Falhou;
            report.Messages.Add($"Falha inesperada: {ex.GetType().Name}: {ex.Message}");
        }
        report.FinishedAtUtc = _time.GetUtcNow().UtcDateTime;
        return report;
    }

    private async Task RunCoreAsync(LoadReport report, DataLoadOptions options, CancellationToken cancellationToken)
    {
        var order = LoadOrder.Sort(schema);
        var schemaNames = order.Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var sourceTables = await source.ReadSchemaAsync(cancellationToken);
        report.SkippedSourceTables.AddRange(sourceTables.Where(t => MySqlSourceDatabase.IsKnexControlTable(t.Name)).Select(t => t.Name));
        report.IgnoredSourceTables.AddRange(sourceTables.Where(t => !MySqlSourceDatabase.IsKnexControlTable(t.Name) && !schemaNames.Contains(t.Name))
            .Select(t => t.Name));
        var sourceByName = sourceTables.Where(t => !MySqlSourceDatabase.IsKnexControlTable(t.Name))
            .ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);

        var state = await target.ReadStateAsync(order, cancellationToken);
        var refusals = Refusals(state, expectedMigrations);
        report.Messages.AddRange(refusals.Select(r => "Destino não está pronto: " + r));

        // 1ª passada: plano e conferência de todas as linhas (nada é gravado). As chaves mantidas de cada tabela referenciada ficam no registro, para
        // conferir as FKs dos filhos (que vêm depois, pela ordem da carga) — em cascata.
        var references = new ReferenceRegistry(order);
        var orphanSeverity = options.SkipOrphans ? Severity.Aviso : Severity.Erro;
        var plans = new List<(TablePlan Plan, TableReport Report)>();
        TableAnalysis? cicloAnalysis = null;
        var position = 0;
        foreach (var table in order)
        {
            var plan = TablePlanner.Plan(table, sourceByName.GetValueOrDefault(table.Name));
            var tableReport = new TableReport
            {
                Order = ++position,
                Name = table.Name,
                TargetRowsBefore = state.RowCounts.TryGetValue(table.Name, out var before) ? before : null,
                SkippedGeneratedColumns = [.. plan.SkippedGeneratedColumns],
                DeferredColumns = [.. table.DeferredColumns],
            };
            tableReport.Issues.AddRange(plan.Issues.Select(i => new IssueReport(i.Column, i.Kind, i.Severity, 1, [], i.Message)));
            report.Tables.Add(tableReport);
            plans.Add((plan, tableReport));
            if (plan.Source is null) continue;

            tableReport.SourceRows = await source.CountAsync(table.Name, cancellationToken);
            log?.Invoke($"Conferindo {table.Name} ({tableReport.SourceRows} linhas)...");
            var orphans = new OrphanResolver(plan, references, record: true);
            var analysis = NewAnalysis(plan, orphans);
            await foreach (var row in ReadSourceAsync(plan, cancellationToken)) analysis.Convert(row);
            orphans.Complete();
            tableReport.UncheckedUniqueIndexes.AddRange(analysis.UncheckedUniqueIndexes);
            tableReport.Issues.AddRange(analysis.Issues.Select(i => new IssueReport(i.Column, i.Kind, i.Severity, i.Count, [.. i.SampleKeys], i.Detail)));
            tableReport.SkippedOrphanRows = orphans.SkippedRows;
            tableReport.Orphans.AddRange(orphans.Tallies.Where(t => t.Rows > 0).Select(t => ToReport(t, orphanSeverity)));
            if (table.Name.Equals(CicloCodigoSequencePlan.CicloTable, StringComparison.OrdinalIgnoreCase)) cicloAnalysis = analysis;
        }
        // Só os ciclos que vão para o destino (o AdjustSql calcula sobre eles; um ciclo órfão pulado não conta).
        var nextFromSource = CicloCodigoSequencePlan.NextValue(cicloAnalysis?.CollectedValues ?? []);
        report.Sequence = new SequenceReport(nextFromSource, null, null);

        if (report.HasOrphans)
            report.Messages.Add(options.SkipOrphans
                ? $"--skip-orphans: {report.OrphanRowsSkipped} linha(s) órfã(s) pulada(s) (FK obrigatória sem a linha do pai, inclusive em cascata) e " +
                  $"{report.OrphanValuesNulled} valor(es) de FK anulado(s) (coluna anulável); a validação compara o destino com a origem filtrada."
                : $"Linhas órfãs (FK apontando para linha do pai inexistente na origem ou pulada em cascata): {report.OrphanRowsSkipped} linha(s) a " +
                  $"pular e {report.OrphanValuesNulled} valor(es) de FK a anular — sem --skip-orphans é erro (o --execute recusa sem gravar). Veja as " +
                  "órfãs de cada tabela; para carregar sem elas, use --skip-orphans.");

        var blocked = report.Tables.Any(t => t.Issues.Any(i => i.Severity == Severity.Erro) || t.Orphans.Any(o => o.Severity == Severity.Erro));
        var nonEmpty = state.RowCounts.Where(c => c.Value > 0).OrderBy(c => c.Key, StringComparer.Ordinal).ToList();
        var nonEmptyText = $"{nonEmpty.Count} tabela(s), {nonEmpty.Sum(c => c.Value)} linha(s): {string.Join(", ", nonEmpty.Select(c => $"{c.Key}={c.Value}"))}";

        if (options.Mode == DataLoadMode.DryRun)
        {
            if (nonEmpty.Count > 0)
                report.Messages.Add(options.TruncateTarget
                    ? $"O destino tem linhas ({nonEmptyText}): o --execute --truncate-target as apagaria antes de copiar."
                    : $"O destino tem linhas ({nonEmptyText}): o --execute recusaria (use --truncate-target para apagar antes).");
            report.Outcome = refusals.Count > 0 ? Outcomes.Recusado : blocked ? Outcomes.Bloqueado : Outcomes.Ok;
            report.Messages.Add(blocked
                ? "Dry-run: há erros nos dados (veja as tabelas) — o --execute recusaria. Nada foi gravado."
                : "Dry-run: nada foi gravado.");
            return;
        }

        if (refusals.Count > 0)
        {
            report.Outcome = Outcomes.Recusado;
            report.Messages.Add("Nada foi gravado.");
            return;
        }
        if (nonEmpty.Count > 0 && !options.TruncateTarget)
        {
            report.Outcome = Outcomes.Recusado;
            report.Messages.Add($"O destino já tem linhas ({nonEmptyText}): recusado, nada foi gravado. Para apagar antes, use --truncate-target (confira o banco!).");
            return;
        }
        if (blocked)
        {
            report.Outcome = Outcomes.Bloqueado;
            report.Messages.Add("Há erros nos dados ou na estrutura (veja as tabelas): nada foi gravado.");
            return;
        }

        if (nonEmpty.Count > 0)
        {
            log?.Invoke("Apagando as linhas do destino (--truncate-target)...");
            await target.DeleteAllAsync(order.Select(t => t.Name).Reverse().ToList(), cancellationToken);
            report.Messages.Add($"--truncate-target: apagadas as linhas do destino ({nonEmptyText}).");
        }

        // 2ª passada: cópia, tabela a tabela — as mesmas órfãs puladas/anuladas (as chaves mantidas já estão completas no registro).
        var loaded = new Dictionary<string, (RowHasher Hash, OrphanResolver Orphans)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (plan, tableReport) in plans)
        {
            var orphans = new OrphanResolver(plan, references, record: false);
            var analysis = NewAnalysis(plan, orphans);
            var deferred = new List<DeferredValue>();
            var request = new TableLoadRequest(plan.Target.Name, plan.SourcedColumns.Select(c => c.Target.Name).ToList(), plan.Target.PrimaryKey,
                options.BatchSize, () => deferred);
            log?.Invoke($"Copiando {plan.Target.Name}...");
            try
            {
                tableReport.CopiedRows = await target.LoadTableAsync(request, ConvertForLoadAsync(plan, analysis, deferred, cancellationToken), cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                tableReport.Error = $"{ex.GetType().Name}: {ex.Message}";
                report.Outcome = Outcomes.Falhou;
                report.Messages.Add($"Falha ao copiar {plan.Target.Name} (a tabela foi desfeita; as anteriores ficaram gravadas). Corrija e rode de novo com --execute --truncate-target.");
                return;
            }
            loaded[plan.Target.Name] = (analysis.Hash, orphans);
        }

        foreach (var (plan, tableReport) in plans.Where(p => p.Plan.Target.HasIdentity))
        {
            await target.ReseedIdentityAsync(plan.Target.Name, cancellationToken);
            tableReport.IdentityReseeded = true;
        }

        var adjustment = await target.AdjustCicloSequenceAsync(cancellationToken);
        report.Sequence = new SequenceReport(nextFromSource, adjustment.Next, adjustment.CurrentValue);
        var ok = report.Sequence.Matches;
        if (!report.Sequence.Matches)
            report.Messages.Add($"A SEQUENCE do código do ciclo foi reiniciada em {adjustment.Next}, mas a origem indica {nextFromSource}: confira.");

        foreach (var (plan, tableReport) in plans)
        {
            log?.Invoke($"Validando {plan.Target.Name}...");
            var sourced = plan.SourcedColumns.Select(c => c.Target.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var keys = plan.Target.KeyColumns.Where(sourced.Contains).ToList();
            var (loadedHash, orphans) = loaded[plan.Target.Name];
            // Origem filtrada: a contagem e as somas do MySQL menos as linhas órfãs puladas e os valores de FK anulados.
            var sourceAggregates = await source.AggregateAsync(plan.Target.Name, keys.Select(k => plan.Source!.Column(k)!.Name).ToList(), cancellationToken);
            var expectedSums = Normalize(sourceAggregates.Sums, keys);
            foreach (var key in keys) expectedSums[key] -= orphans.RemovedSums.GetValueOrDefault(key);
            var targetAggregates = await target.AggregateAsync(plan.Target.Name, keys, cancellationToken);
            var targetHash = new RowHasher();
            var columns = plan.SourcedColumns.Select(c => c.Target.Name).ToList();
            await foreach (var row in target.ReadRowsAsync(plan.Target.Name, columns, plan.Target.PrimaryKey, cancellationToken))
                targetHash.Add(row);
            tableReport.Validation = new ValidationReport(sourceAggregates.Count - orphans.SkippedRows, targetAggregates.Count,
                expectedSums, Normalize(targetAggregates.Sums, keys), loadedHash.Value, targetHash.Value, orphans.SkippedRows, orphans.NulledValues);
            ok &= tableReport.Validation.Ok;
        }

        var filtered = report.HasOrphans
            ? $" (origem filtrada: sem as {report.OrphanRowsSkipped} linha(s) órfã(s) pulada(s) e com {report.OrphanValuesNulled} valor(es) de FK anulado(s))"
            : string.Empty;
        report.Outcome = ok ? Outcomes.Ok : Outcomes.Falhou;
        report.Messages.Add(ok
            ? $"Carga concluída e validada: contagens, somas das colunas-chave e conteúdo iguais em todas as tabelas{filtered}."
            : "A validação divergiu (veja as tabelas marcadas DIVERGE).");
    }

    /// <summary>Somas com os nomes das colunas do destino (a origem pode ter outra caixa).</summary>
    private static Dictionary<string, long> Normalize(IReadOnlyDictionary<string, long> sums, IReadOnlyList<string> keys)
    {
        var result = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var key in keys)
            result[key] = sums.FirstOrDefault(s => s.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
        return result;
    }

    private static TableAnalysis NewAnalysis(TablePlan plan, OrphanResolver orphans) => new(plan)
    {
        CollectColumn = plan.Target.Name.Equals(CicloCodigoSequencePlan.CicloTable, StringComparison.OrdinalIgnoreCase)
            ? CicloCodigoSequencePlan.CodigoColumn
            : null,
        Orphans = orphans,
    };

    private static OrphanReport ToReport(OrphanTally tally, Severity severity) => new(
        tally.ForeignKey.Name, tally.ForeignKey.Columns, tally.ForeignKey.PrincipalTable, tally.ForeignKey.PrincipalColumns, tally.Action,
        tally.NullingForbiddenBy, severity, tally.SkippedRows, tally.NulledRows, tally.ParentSkippedRows, tally.MissingKeyCount, [.. tally.MissingKeys],
        [.. tally.SampleRows]);

    private IAsyncEnumerable<object?[]> ReadSourceAsync(TablePlan plan, CancellationToken cancellationToken) =>
        source.ReadRowsAsync(plan.Target.Name, plan.SourcedColumns.Select(c => c.Source!.Name).ToList(),
            plan.OrderBy.Select(k => plan.Source!.Column(k)?.Name ?? k).ToList(), cancellationToken);

    private async IAsyncEnumerable<object?[]> ConvertForLoadAsync(TablePlan plan, TableAnalysis analysis, List<DeferredValue> deferred,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var raw in ReadSourceAsync(plan, cancellationToken))
        {
            var row = analysis.Convert(raw);
            if (row.Skipped) continue; // órfã (--skip-orphans): não vai para o destino
            if (row.HasError)
                throw new InvalidOperationException($"Valor que não converte em {plan.Target.Name} durante a cópia (a origem mudou desde a conferência?).");
            foreach (var (column, value) in row.Deferred) deferred.Add(new DeferredValue(row.KeyValues, column, value));
            yield return row.Values;
        }
    }

    /// <summary>Por que o destino não pode receber a carga (vazio = pronto).</summary>
    public static List<string> Refusals(TargetState state, IReadOnlyList<string> expectedMigrations)
    {
        var refusals = new List<string>();
        if (!state.MigrationsTableExists)
        {
            refusals.Add("sem a tabela __EFMigrationsHistory — crie o banco pelas migrations do EF (ou pelo script revisado) antes da carga.");
        }
        else
        {
            var missing = expectedMigrations.Except(state.AppliedMigrations, StringComparer.Ordinal).ToList();
            if (missing.Count > 0) refusals.Add($"migrations não aplicadas: {string.Join(", ", missing)}.");
            var unknown = state.AppliedMigrations.Except(expectedMigrations, StringComparer.Ordinal).ToList();
            if (unknown.Count > 0)
                refusals.Add($"migrations que esta ferramenta não conhece como base da carga: {string.Join(", ", unknown)}. A carga é feita num banco "
                             + "criado só até a migration de base (dotnet ef database update " + EfSchemaReader.BaseMigrationId
                             + "); as posteriores — com as conversões de dados — rodam depois da carga (dotnet ef database update).");
        }
        if (!state.SequenceExists) refusals.Add("SEQUENCE dbo.seq_base_instalada_ciclo_codigo ausente (migration AddCicloCodigoSequence).");
        if (state.MissingTables.Count > 0) refusals.Add($"tabelas do modelo ausentes: {string.Join(", ", state.MissingTables)}.");
        if (state.MissingColumns.Count > 0) refusals.Add($"colunas do modelo ausentes: {string.Join(", ", state.MissingColumns)}.");
        return refusals;
    }
}
