using Techub.BaseInstalada.DataLoad.Conversion;
using Techub.BaseInstalada.DataLoad.Schema;
using Techub.BaseInstalada.DataLoad.Source;

namespace Techub.BaseInstalada.DataLoad.Planning;

/// <summary>Achado de estrutura (tabela/coluna origem × destino), antes de ler os valores.</summary>
public sealed record PlanIssue(string? Column, string Kind, Severity Severity, string Message);

/// <summary>Uma coluna gravada no destino e de onde vem (nula = ausente na origem: o destino recebe NULL/padrão).</summary>
public sealed record ColumnPlan(ColumnSchema Target, SourceColumn? Source, ColumnRules Rules, bool Deferred);

/// <summary>
/// Plano de cópia de uma tabela: colunas do destino (sem as computadas) com a coluna da origem correspondente, as colunas geradas do MySQL que não são
/// copiadas (o SQL Server calcula), as colunas da origem sem destino e os achados de estrutura.
/// </summary>
public sealed class TablePlan
{
    public required TableSchema Target { get; init; }
    public SourceTable? Source { get; init; }
    public required IReadOnlyList<ColumnPlan> Columns { get; init; }
    public required IReadOnlyList<string> SkippedGeneratedColumns { get; init; }
    public required IReadOnlyList<string> IgnoredSourceColumns { get; init; }
    public required IReadOnlyList<PlanIssue> Issues { get; init; }

    public bool Blocked => Issues.Any(i => i.Severity == Severity.Erro);

    /// <summary>Colunas lidas da origem (as que existem lá), na ordem das <see cref="Columns"/>.</summary>
    public IReadOnlyList<ColumnPlan> SourcedColumns => Columns.Where(c => c.Source is not null).ToList();

    /// <summary>Ordem de leitura: a chave primária (o destino é lido na mesma ordem na validação, mas o hash não depende da ordem).</summary>
    public IReadOnlyList<string> OrderBy => Target.PrimaryKey;
}

/// <summary>Compara a tabela do destino (modelo do EF) com a da origem (MySQL) e monta o <see cref="TablePlan"/>.</summary>
public static class TablePlanner
{
    public static TablePlan Plan(TableSchema target, SourceTable? source)
    {
        var issues = new List<PlanIssue>();
        var rules = ColumnRules.FromChecks(target.Checks);
        var deferred = target.DeferredColumns.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (source is null)
        {
            issues.Add(new PlanIssue(null, "tabela_ausente_na_origem", Severity.Erro,
                $"A tabela {target.Name} existe no destino (migrations) e não na origem: aplique no MySQL as migrations do Node que faltam ou confira o banco."));
            return new TablePlan
            {
                Target = target, Source = null, Issues = issues, SkippedGeneratedColumns = [], IgnoredSourceColumns = [],
                Columns = target.CopyColumns.Select(c => new ColumnPlan(c, null, rules.GetValueOrDefault(c.Name) ?? ColumnRules.None,
                    deferred.Contains(c.Name))).ToList(),
            };
        }

        var columns = new List<ColumnPlan>();
        foreach (var column in target.CopyColumns)
        {
            var sourceColumn = source.Column(column.Name);
            if (sourceColumn is null)
            {
                issues.Add(column.IsNullable || column.HasDefault
                    ? new PlanIssue(column.Name, "coluna_ausente_na_origem", Severity.Aviso,
                        $"{column.Name} não existe na origem: o destino recebe {(column.IsNullable ? "NULL" : "o valor padrão")}.")
                    : new PlanIssue(column.Name, "coluna_obrigatoria_ausente_na_origem", Severity.Erro,
                        $"{column.Name} é obrigatória no destino e não existe na origem."));
            }
            else if (Compatibility(sourceColumn, column) is { } problem)
            {
                issues.Add(problem);
            }
            columns.Add(new ColumnPlan(column, sourceColumn, rules.GetValueOrDefault(column.Name) ?? ColumnRules.None, deferred.Contains(column.Name)));
        }

        var skipped = new List<string>();
        var ignored = new List<string>();
        foreach (var sourceColumn in source.Columns)
        {
            var targetColumn = target.Column(sourceColumn.Name);
            if (targetColumn is { IsComputed: false }) continue;
            if (sourceColumn.IsGenerated || targetColumn is { IsComputed: true })
            {
                skipped.Add(sourceColumn.Name);
                continue;
            }
            ignored.Add(sourceColumn.Name);
            issues.Add(new PlanIssue(sourceColumn.Name, "coluna_da_origem_sem_destino", Severity.Aviso,
                $"{sourceColumn.Name} existe na origem e não no destino: não é copiada."));
        }
        return new TablePlan
        {
            Target = target, Source = source, Columns = columns, SkippedGeneratedColumns = skipped, IgnoredSourceColumns = ignored, Issues = issues,
        };
    }

    private static readonly string[] IntegerTypes = ["tinyint", "smallint", "mediumint", "int", "integer", "bigint", "year", "bit"];
    private static readonly string[] TextTypes = ["char", "varchar", "tinytext", "text", "mediumtext", "longtext", "enum", "set", "json"];
    private static readonly string[] BinaryTypes = ["binary", "varbinary", "tinyblob", "blob", "mediumblob", "longblob"];

    /// <summary>Tipo da origem × tipo do destino: nulo = compatível; aviso = convertido (valores conferidos um a um); erro = não converte.</summary>
    public static PlanIssue? Compatibility(SourceColumn source, ColumnSchema target)
    {
        var type = source.DataType.ToLowerInvariant();
        string Desc() => $"{source.Name}: {source.ColumnType} → {target.StoreType}";
        PlanIssue Warn(string message) => new(source.Name, "conversao_de_tipo", Severity.Aviso, $"{Desc()} ({message}).");
        PlanIssue Fail() => new(source.Name, "tipo_incompativel", Severity.Erro, $"{Desc()}: tipos incompatíveis.");

        switch (target.Kind)
        {
            case TargetKind.Bit:
                if (source.IsBooleanTinyInt || type == "bit") return null;
                return IntegerTypes.Contains(type) ? Warn("valores diferentes de 0 e 1 viram 1") : Fail();
            case TargetKind.Int or TargetKind.BigInt or TargetKind.SmallInt:
                // int unsigned → int é a regra do catálogo (ADR-003): a faixa é conferida valor a valor (acima de 2³¹−1 = erro no relatório).
                if (IntegerTypes.Contains(type)) return null;
                return type == "decimal" && source.Scale is 0 ? null : Fail();
            case TargetKind.Decimal:
                if (IntegerTypes.Contains(type)) return null;
                if (type is "float" or "double") return Warn("ponto flutuante na origem");
                if (type != "decimal") return Fail();
                var (precision, scale) = target.DecimalPrecision!.Value;
                if (source.Scale > scale) return Warn("escala maior na origem: arredondado");
                if (source.Precision - source.Scale > precision - scale) return Warn("parte inteira maior na origem: conferida valor a valor");
                return null;
            case TargetKind.Date:
                if (type == "date") return null;
                return type is "datetime" or "timestamp" ? Warn("a hora é descartada") : Fail();
            case TargetKind.DateTime2:
                return type is "datetime" or "timestamp" or "date" ? null : Fail();
            case TargetKind.NVarChar:
                if (TextTypes.Contains(type))
                    return target.MaxLength is { } max && source.MaxLength is { } length && length > max
                        ? Warn($"até {length} caracteres na origem e {max} no destino: conferido valor a valor")
                        : null;
                return IntegerTypes.Contains(type) || type is "decimal" or "float" or "double" or "date" or "datetime" or "timestamp"
                    ? Warn("gravado como texto")
                    : Fail();
            case TargetKind.VarBinary:
                return BinaryTypes.Contains(type) ? null : Fail();
            default:
                return null;
        }
    }
}
