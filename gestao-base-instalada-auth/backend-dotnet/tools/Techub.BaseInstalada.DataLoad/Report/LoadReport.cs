using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.DataLoad.Conversion;
using Techub.BaseInstalada.DataLoad.Planning;

namespace Techub.BaseInstalada.DataLoad.Report;

/// <summary>Resultado final da execução (vira o código de saída do processo).</summary>
public static class Outcomes
{
    /// <summary>Concluído (dry-run sem erros, ou carga gravada e validada).</summary>
    public const string Ok = "ok";

    /// <summary>Há erros nos dados/estrutura: nada foi gravado (dry-run: o execute recusaria).</summary>
    public const string Bloqueado = "bloqueado";

    /// <summary>O destino não está pronto (migrations, tabelas) ou já tem linhas sem <c>--truncate-target</c>: nada foi gravado.</summary>
    public const string Recusado = "recusado";

    /// <summary>Falha durante a cópia ou validação que não bateu.</summary>
    public const string Falhou = "falhou";

    public static int ExitCode(string outcome) => outcome switch
    {
        Ok => 0,
        Bloqueado => 1,
        Recusado => 2,
        _ => 4,
    };
}

/// <summary>Um achado contado (sem valores — só tabela, coluna, tipo, quantidade e até 10 chaves primárias de exemplo).</summary>
public sealed record IssueReport(string? Column, string Kind, Severity Severity, long Count, IReadOnlyList<string> SampleKeys, string? Detail);

/// <summary>
/// Órfãs de uma FK (valor que não existe entre as linhas mantidas do pai — pai inexistente na origem ou pulado em cascata): a ação
/// (<c>pular_linha</c>/<c>anular_coluna</c>), linhas puladas e anuladas (com <c>--skip-orphans</c>; sem ela, as que seriam — e são erro), quantas por
/// pai pulado, os valores de chave ausentes (quantos distintos e até 20) e até 10 chaves primárias das linhas. Só ids, nunca outros valores.
/// </summary>
public sealed record OrphanReport(string ForeignKey, IReadOnlyList<string> Columns, string PrincipalTable, IReadOnlyList<string> PrincipalColumns,
    string Action, string? NullingForbiddenBy, Severity Severity, long SkippedRows, long NulledRows, long ParentSkippedRows, long MissingKeyCount,
    IReadOnlyList<string> MissingKeys, IReadOnlyList<string> SampleRows)
{
    [JsonIgnore]
    public long Rows => SkippedRows + NulledRows;
}

/// <summary>
/// Validação de uma tabela depois da carga: contagens, somas das colunas-chave e o hash do conteúdo. A origem é a <b>filtrada</b>: a contagem e as
/// somas do MySQL menos as linhas órfãs puladas (<see cref="OrphanRowsSkipped"/>) e os valores de FK anulados (<see cref="OrphanValuesNulled"/>); o hash
/// é o das linhas gravadas (já sem as puladas e com as FKs anuladas) × o lido de volta do destino.
/// </summary>
public sealed record ValidationReport(long SourceCount, long TargetCount, IReadOnlyDictionary<string, long> SourceSums,
    IReadOnlyDictionary<string, long> TargetSums, string LoadedHash, string TargetHash, long OrphanRowsSkipped = 0, long OrphanValuesNulled = 0)
{
    public bool Ok => SourceCount == TargetCount
                      && SourceSums.Count == TargetSums.Count && SourceSums.All(s => TargetSums.TryGetValue(s.Key, out var t) && t == s.Value)
                      && LoadedHash == TargetHash;
}

/// <summary>Uma tabela no relatório.</summary>
public sealed class TableReport
{
    public required int Order { get; init; }
    public required string Name { get; init; }
    public long? SourceRows { get; set; }
    public long? TargetRowsBefore { get; set; }
    public long? CopiedRows { get; set; }
    public bool IdentityReseeded { get; set; }
    public List<string> SkippedGeneratedColumns { get; init; } = [];
    public List<string> DeferredColumns { get; init; } = [];
    public List<string> UncheckedUniqueIndexes { get; init; } = [];
    public List<IssueReport> Issues { get; init; } = [];

    /// <summary>Linhas órfãs puladas (distintas; sem <c>--skip-orphans</c>, as que seriam puladas).</summary>
    public long SkippedOrphanRows { get; set; }

    /// <summary>Órfãs por FK (só as FKs com órfãs).</summary>
    public List<OrphanReport> Orphans { get; init; } = [];

    public ValidationReport? Validation { get; set; }
    public string? Error { get; set; }
}

/// <summary>SEQUENCE do código do ciclo: o número calculado da origem e o aplicado no destino.</summary>
public sealed record SequenceReport(long FromSource, long? AppliedOnTarget, long? CurrentValue)
{
    public bool Matches => AppliedOnTarget is null || AppliedOnTarget == FromSource;
}

/// <summary>
/// Relatório da carga (texto e JSON): modo, resultado, mensagens, tabelas (ordem, linhas, achados, órfãs por FK, validação), os totais de órfãs e a
/// SEQUENCE. Sem dados pessoais: nenhum valor das linhas, só nomes de tabelas/colunas, contagens, somas de ids, chaves primárias de exemplo e os ids
/// ausentes das FKs órfãs. Sem connection strings.
/// </summary>
public sealed class LoadReport
{
    public required string Mode { get; init; }
    public bool TruncateTarget { get; init; }
    public bool SkipOrphans { get; init; }
    public DateTime StartedAtUtc { get; init; }
    public DateTime? FinishedAtUtc { get; set; }
    public string Outcome { get; set; } = Outcomes.Ok;
    public List<string> Messages { get; } = [];
    public List<string> SkippedSourceTables { get; } = [];
    public List<string> IgnoredSourceTables { get; } = [];
    public List<TableReport> Tables { get; } = [];
    public SequenceReport? Sequence { get; set; }

    /// <summary>Total de linhas órfãs puladas (sem <c>--skip-orphans</c>: as que seriam puladas — e são erro).</summary>
    public long OrphanRowsSkipped => Tables.Sum(t => t.SkippedOrphanRows);

    /// <summary>Total de valores de FK anulados (sem <c>--skip-orphans</c>: os que seriam anulados — e são erro).</summary>
    public long OrphanValuesNulled => Tables.Sum(t => t.Orphans.Sum(o => o.NulledRows));

    [JsonIgnore]
    public bool HasOrphans => Tables.Any(t => t.Orphans.Count > 0);

    [JsonIgnore]
    public int ErrorCount => Count(Severity.Erro);

    [JsonIgnore]
    public int WarningCount => Count(Severity.Aviso);

    private int Count(Severity severity) =>
        (int)Math.Min(int.MaxValue, Tables.Sum(t => t.Issues.Where(i => i.Severity == severity).Sum(i => i.Count)
                                                    + t.Orphans.Where(o => o.Severity == severity).Sum(o => o.Rows)));

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public string ToText()
    {
        var sb = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;
        sb.AppendLine("Carga MySQL → SQL Server — Base Instalada");
        sb.AppendLine(inv, $"Modo: {Mode}{(TruncateTarget ? " (--truncate-target)" : string.Empty)}{(SkipOrphans ? " (--skip-orphans)" : string.Empty)}");
        sb.AppendLine(inv, $"Início (UTC): {StartedAtUtc:yyyy-MM-dd HH:mm:ss}   Fim (UTC): {FinishedAtUtc:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine(inv, $"Resultado: {Outcome.ToUpperInvariant()}   Erros: {ErrorCount}   Avisos: {WarningCount}");
        if (HasOrphans && SkipOrphans)
            sb.AppendLine(inv, $"Órfãs (--skip-orphans): {OrphanRowsSkipped} linha(s) pulada(s) e {OrphanValuesNulled} valor(es) de FK anulado(s).");
        else if (HasOrphans)
            sb.AppendLine(inv,
                $"Órfãs (ERRO — sem --skip-orphans nada é gravado): {OrphanRowsSkipped} linha(s) seriam puladas e {OrphanValuesNulled} valor(es) de FK seriam anulados com --skip-orphans.");
        foreach (var message in Messages) sb.AppendLine(inv, $"- {message}");
        if (SkippedSourceTables.Count > 0) sb.AppendLine(inv, $"Tabelas de controle não copiadas: {string.Join(", ", SkippedSourceTables)}");
        if (IgnoredSourceTables.Count > 0) sb.AppendLine(inv, $"Tabelas da origem sem destino (ignoradas): {string.Join(", ", IgnoredSourceTables)}");
        if (Sequence is { } sequence)
            sb.AppendLine(string.Create(inv, $"SEQUENCE dbo.seq_base_instalada_ciclo_codigo: próximo número pela origem = {sequence.FromSource}") +
                (sequence.AppliedOnTarget is { } applied ? $"; reiniciada no destino em {applied} (current_value {sequence.CurrentValue})" : string.Empty) +
                (sequence.Matches ? string.Empty : "  ← DIVERGE"));
        sb.AppendLine();
        sb.AppendLine("Ordem  Tabela                          Origem    Destino antes  Órfãs puladas  Copiadas  Validação");
        foreach (var table in Tables)
        {
            var validation = table.Validation is null ? "-" : table.Validation.Ok ? "ok" : "DIVERGE";
            sb.AppendLine(inv,
                $"{table.Order,5}  {table.Name,-30}  {Num(table.SourceRows),8}  {Num(table.TargetRowsBefore),13}  {table.SkippedOrphanRows,13}  {Num(table.CopiedRows),8}  {validation}");
        }
        foreach (var table in Tables.Where(t => t.Issues.Count > 0 || t.Orphans.Count > 0 || t.Error is not null || t.SkippedGeneratedColumns.Count > 0
                                               || t.DeferredColumns.Count > 0 || t.UncheckedUniqueIndexes.Count > 0 || t.Validation is { Ok: false }))
        {
            sb.AppendLine();
            sb.AppendLine(inv, $"[{table.Name}]");
            if (table.SkippedGeneratedColumns.Count > 0)
                sb.AppendLine(inv, $"  colunas geradas não copiadas (o SQL Server calcula): {string.Join(", ", table.SkippedGeneratedColumns)}");
            if (table.DeferredColumns.Count > 0)
                sb.AppendLine(inv, $"  FK para a própria tabela gravada depois: {string.Join(", ", table.DeferredColumns)}");
            if (table.UncheckedUniqueIndexes.Count > 0)
                sb.AppendLine(inv, $"  índices únicos não conferidos antes (o banco confere na carga): {string.Join(", ", table.UncheckedUniqueIndexes)}");
            foreach (var issue in table.Issues.OrderByDescending(i => i.Severity).ThenBy(i => i.Column, StringComparer.Ordinal))
                sb.AppendLine(string.Create(inv, $"  {(issue.Severity == Severity.Erro ? "ERRO " : "aviso")} {issue.Column ?? "-"}: {issue.Kind} ×{issue.Count}") +
                    (issue.Detail is null ? string.Empty : $" — {issue.Detail}") +
                    (issue.SampleKeys.Count > 0 ? $" (ex.: {string.Join("; ", issue.SampleKeys)})" : string.Empty));
            if (table.Orphans.Count > 0)
                sb.AppendLine(inv, $"  linhas órfãs: {table.SkippedOrphanRows} linha(s) {(SkipOrphans ? "pulada(s)" : "seriam puladas")} na tabela");
            foreach (var orphan in table.Orphans)
                sb.AppendLine(OrphanLine(table.Name, orphan, SkipOrphans));
            if (table.Validation is { Ok: false } v)
                sb.AppendLine(inv,
                    $"  validação: origem {v.SourceCount}{Filtered(v)} × destino {v.TargetCount}; somas origem {Sums(v.SourceSums)} × destino {Sums(v.TargetSums)}; hash {v.LoadedHash} × {v.TargetHash}");
            if (table.Error is not null) sb.AppendLine(inv, $"  FALHA: {table.Error}");
        }
        return sb.ToString();

        static string Num(long? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "-";
        static string Sums(IReadOnlyDictionary<string, long> sums) => string.Join(",", sums.Select(s => $"{s.Key}={s.Value}"));
        static string Filtered(ValidationReport v) => v.OrphanRowsSkipped > 0 || v.OrphanValuesNulled > 0
            ? string.Create(CultureInfo.InvariantCulture, $" (filtrada: sem {v.OrphanRowsSkipped} órfã(s) pulada(s), {v.OrphanValuesNulled} FK(s) anulada(s))")
            : string.Empty;
    }

    /// <summary>
    /// "ERRO  órfãs fk_x (coluna → pai.id, coluna obrigatória: pula a linha): 20 pulada(s), 0 anulada(s); 3 por pai pulado (cascata); 15 valor(es)
    /// ausente(s): 3, 9, … (linhas: id=4; id=8)".
    /// </summary>
    private static string OrphanLine(string table, OrphanReport orphan, bool applied)
    {
        var inv = CultureInfo.InvariantCulture;
        var rule = orphan.Action == OrphanActions.PularLinha
            ? orphan.NullingForbiddenBy is { } check
                ? $"anulável, mas o CHECK {check} a exige preenchida: pula a linha"
                : "coluna obrigatória: pula a linha"
            : orphan.PrincipalTable.Equals(table, StringComparison.OrdinalIgnoreCase)
                ? "FK para a própria tabela, gravada no fim: anula a coluna"
                : "coluna anulável: anula a coluna";
        var counts = applied
            ? $"{orphan.SkippedRows} pulada(s), {orphan.NulledRows} anulada(s)"
            : $"{orphan.SkippedRows} seriam puladas, {orphan.NulledRows} seriam anuladas com --skip-orphans";
        return string.Create(inv,
                   $"  {(orphan.Severity == Severity.Erro ? "ERRO " : "aviso")} órfãs {orphan.ForeignKey} ({string.Join("+", orphan.Columns)} → {orphan.PrincipalTable}.{string.Join("+", orphan.PrincipalColumns)}, {rule}): {counts}") +
               (orphan.ParentSkippedRows > 0 ? string.Create(inv, $"; {orphan.ParentSkippedRows} por pai pulado (cascata)") : string.Empty) +
               string.Create(inv, $"; {orphan.MissingKeyCount} valor(es) ausente(s) no pai: {string.Join(", ", orphan.MissingKeys)}") +
               (orphan.MissingKeyCount > orphan.MissingKeys.Count ? " …" : string.Empty) +
               (orphan.SampleRows.Count > 0 ? $" (linhas: {string.Join("; ", orphan.SampleRows)})" : string.Empty);
    }

    /// <summary>Grava <c>dataload-&lt;modo&gt;-&lt;yyyyMMdd-HHmmss&gt;.txt</c> e <c>.json</c> na pasta e devolve os dois caminhos.</summary>
    public (string Text, string Json) Save(string directory)
    {
        Directory.CreateDirectory(directory);
        var stamp = StartedAtUtc.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var baseName = Path.Combine(directory, $"dataload-{Mode}-{stamp}");
        File.WriteAllText(baseName + ".txt", ToText(), new UTF8Encoding(false));
        File.WriteAllText(baseName + ".json", ToJson(), new UTF8Encoding(false));
        return (baseName + ".txt", baseName + ".json");
    }
}
