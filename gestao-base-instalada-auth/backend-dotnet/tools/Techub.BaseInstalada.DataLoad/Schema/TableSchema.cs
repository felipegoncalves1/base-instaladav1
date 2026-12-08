using System.Globalization;
using System.Text.RegularExpressions;

namespace Techub.BaseInstalada.DataLoad.Schema;

/// <summary>Tipo da coluna de destino (SQL Server), pelo tipo de armazenamento do modelo do EF.</summary>
public enum TargetKind
{
    Bit,
    Int,
    BigInt,
    SmallInt,
    Decimal,
    Date,
    DateTime2,
    NVarChar,
    VarBinary,
    Other,
}

/// <summary>Coluna da tabela de destino (modelo do EF): nome, tipo, nulo, identidade, computada e limites.</summary>
public sealed partial record ColumnSchema(string Name, string StoreType, bool IsNullable, bool IsIdentity = false, bool IsComputed = false,
    bool HasDefault = false)
{
    public TargetKind Kind => ParseKind(StoreType);

    /// <summary>nvarchar(n): n; nvarchar(max)/outros: nulo (sem limite de tamanho a conferir).</summary>
    public int? MaxLength => Kind == TargetKind.NVarChar && Args() is [var n] && int.TryParse(n, CultureInfo.InvariantCulture, out var length) ? length : null;

    /// <summary>decimal(p,s): (p, s).</summary>
    public (int Precision, int Scale)? DecimalPrecision =>
        Kind == TargetKind.Decimal && Args() is [var p, var s]
        && int.TryParse(p, CultureInfo.InvariantCulture, out var precision) && int.TryParse(s, CultureInfo.InvariantCulture, out var scale)
            ? (precision, scale)
            : Kind == TargetKind.Decimal ? (18, 0) : null;

    /// <summary>datetime2(n): n (padrão 7).</summary>
    public int DateTimePrecision => Kind == TargetKind.DateTime2 && Args() is [var n] && int.TryParse(n, CultureInfo.InvariantCulture, out var p) ? p : 7;

    private string[] Args()
    {
        var match = ArgsPattern().Match(StoreType);
        return match.Success ? match.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries) : [];
    }

    public static TargetKind ParseKind(string storeType)
    {
        var name = storeType.Split('(')[0].Trim().ToLowerInvariant();
        return name switch
        {
            "bit" => TargetKind.Bit,
            "int" => TargetKind.Int,
            "bigint" => TargetKind.BigInt,
            "smallint" or "tinyint" => TargetKind.SmallInt,
            "decimal" or "numeric" => TargetKind.Decimal,
            "date" => TargetKind.Date,
            "datetime2" or "datetime" => TargetKind.DateTime2,
            "nvarchar" or "nchar" => TargetKind.NVarChar,
            "varbinary" => TargetKind.VarBinary,
            _ => TargetKind.Other,
        };
    }

    [GeneratedRegex(@"\(([^)]*)\)")]
    private static partial Regex ArgsPattern();
}

/// <summary>FK da tabela (colunas → tabela principal). <see cref="IsSelfReference"/>: aponta para a própria tabela (gravada depois, em duas etapas).</summary>
public sealed record ForeignKeySchema(string Name, IReadOnlyList<string> Columns, string PrincipalTable, IReadOnlyList<string> PrincipalColumns,
    bool IsSelfReference);

/// <summary>Índice único (com o filtro do SQL Server, se houver: <c>[deleted_at] IS NULL</c>...).</summary>
public sealed record UniqueIndexSchema(string Name, IReadOnlyList<string> Columns, string? Filter);

/// <summary>CHECK da tabela (texto SQL do modelo).</summary>
public sealed record CheckSchema(string Name, string Sql);

/// <summary>Tabela de destino como o modelo do EF a descreve (a mesma estrutura das migrations aplicadas).</summary>
public sealed record TableSchema(string Name, IReadOnlyList<ColumnSchema> Columns, IReadOnlyList<string> PrimaryKey,
    IReadOnlyList<ForeignKeySchema> ForeignKeys, IReadOnlyList<UniqueIndexSchema> UniqueIndexes, IReadOnlyList<CheckSchema> Checks)
{
    public bool HasIdentity => Columns.Any(c => c.IsIdentity);

    /// <summary>Colunas gravadas na carga (as computadas — <c>active_unique_key</c>... — o SQL Server calcula).</summary>
    public IReadOnlyList<ColumnSchema> CopyColumns => Columns.Where(c => !c.IsComputed).ToList();

    public ColumnSchema? Column(string name) => Columns.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Colunas de FK para a própria tabela (nulas na carga e preenchidas depois, para a FK conferida não recusar a ordem das linhas).</summary>
    public IReadOnlyList<string> DeferredColumns => ForeignKeys.Where(f => f.IsSelfReference).SelectMany(f => f.Columns).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// Colunas-chave da validação: as inteiras da chave primária e das FKs (soma conferida na origem e no destino), sem as computadas.
    /// </summary>
    public IReadOnlyList<string> KeyColumns =>
        PrimaryKey.Concat(ForeignKeys.SelectMany(f => f.Columns))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(c => Column(c) is { IsComputed: false, Kind: TargetKind.Int or TargetKind.BigInt or TargetKind.SmallInt })
            .ToList();
}
