namespace Techub.Core.Domain.ValueObjects;

/// <summary>
/// CNPJ numérico e alfanumérico (Receita Federal, IN RFB 2.229/2024). Formato: 12 caracteres [A-Z0-9] (raiz + ordem) e
/// 2 dígitos verificadores [0-9]. O DV usa o módulo 11 com o valor de cada caractere = código ASCII − 48
/// ('0'…'9' → 0…9, 'A' → 17 … 'Z' → 42), pesos 5..2,9..2 (1º DV) e 6..2,9..2 (2º DV). CNPJs só numéricos continuam
/// válidos. Mesmo algoritmo e mesma normalização do utilitário de CNPJ do antigo backend Node (desligado na B15 parte 2).
/// </summary>
public sealed class Cnpj : ValueObject
{
    public const string FormatMessage = "CNPJ inválido. Informe 14 caracteres: 12 letras ou números e 2 dígitos finais.";
    public const string CheckDigitsMessage = "CNPJ inválido: os dígitos verificadores não conferem.";

    private static readonly int[] FirstWeights = [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
    private static readonly int[] SecondWeights = [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];

    /// <summary>Valor normalizado (sem pontuação, maiúsculas), ex.: <c>12ABC34501DE35</c>.</summary>
    public string Value { get; }

    private Cnpj(string value) => Value = value;

    /// <summary>CNPJ com formato e dígitos verificadores válidos; nulo caso contrário.</summary>
    public static Cnpj? TryCreate(string? value)
    {
        var normalized = Normalize(value);
        return IsValid(normalized) ? new Cnpj(normalized) : null;
    }

    /// <summary>Como <see cref="TryCreate"/>, mas lança <see cref="ArgumentException"/> com a mensagem do motivo.</summary>
    public static Cnpj Create(string? value) =>
        TryCreate(value) ?? throw new ArgumentException(IsFormatValid(value) ? CheckDigitsMessage : FormatMessage, nameof(value));

    /// <summary>Remove a pontuação (. - / e espaços) e põe em maiúsculas ("12.abc.345/01de-35" → "12ABC34501DE35").</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var buffer = new char[value.Length];
        var length = 0;
        foreach (var c in value)
        {
            if (c is '.' or '-' or '/' || char.IsWhiteSpace(c)) continue;
            buffer[length++] = char.ToUpperInvariant(c);
        }
        return new string(buffer, 0, length);
    }

    /// <summary>12 letras (A-Z) ou números e 2 dígitos finais (não confere o DV).</summary>
    public static bool IsFormatValid(string? value)
    {
        var cnpj = Normalize(value);
        if (cnpj.Length != 14) return false;
        for (var i = 0; i < 12; i++)
            if (!char.IsAsciiDigit(cnpj[i]) && cnpj[i] is not (>= 'A' and <= 'Z')) return false;
        return char.IsAsciiDigit(cnpj[12]) && char.IsAsciiDigit(cnpj[13]);
    }

    /// <summary>Formato e dígitos verificadores; recusa sequências repetidas ("00000000000000").</summary>
    public static bool IsValid(string? value)
    {
        var cnpj = Normalize(value);
        if (!IsFormatValid(cnpj) || cnpj.All(c => c == cnpj[0])) return false;
        return cnpj.EndsWith(ComputeCheckDigits(cnpj[..12]), StringComparison.Ordinal);
    }

    /// <summary>"12ABC34501DE35" → "12.ABC.345/01DE-35"; valores fora do formato voltam como vieram.</summary>
    public static string? Format(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        var c = Normalize(value);
        return IsFormatValid(c) ? $"{c[..2]}.{c[2..5]}.{c[5..8]}/{c[8..12]}-{c[12..]}" : value;
    }

    /// <summary>Os dois dígitos verificadores dos 12 primeiros caracteres (também útil para gerar CNPJs de teste).</summary>
    public static string ComputeCheckDigits(string base12)
    {
        var root = Normalize(base12);
        if (root.Length != 12) throw new ArgumentException("Informe os 12 primeiros caracteres do CNPJ.", nameof(base12));
        var first = CheckDigit(root, FirstWeights);
        var second = CheckDigit(root + (char)('0' + first), SecondWeights);
        return $"{first}{second}";
    }

    public string Formatted => Format(Value)!;

    public override string ToString() => Value;

    protected override IEnumerable<object?> GetEqualityComponents() { yield return Value; }

    private static int CheckDigit(string chars, int[] weights)
    {
        var sum = 0;
        for (var i = 0; i < weights.Length; i++) sum += (chars[i] - 48) * weights[i];
        var remainder = sum % 11;
        return remainder < 2 ? 0 : 11 - remainder;
    }
}
