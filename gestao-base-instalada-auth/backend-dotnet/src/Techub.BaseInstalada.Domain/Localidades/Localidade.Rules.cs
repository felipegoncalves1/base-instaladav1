using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Localidades;

/// <summary>Situações da localidade (<c>localidades.status</c>).</summary>
public static class LocalidadeStatus
{
    public const string Ativo = "ATIVO";
    public const string Inativo = "INATIVO";

    public static readonly IReadOnlyList<string> All = [Ativo, Inativo];

    public static bool IsValid(string? status) => status is not null && All.Contains(status);
}

/// <summary>Tipos de localidade (<c>localidades.tipo_localidade</c>, enum do banco); o padrão é UNIDADE.</summary>
public static class LocalidadeTipo
{
    public const string Unidade = "UNIDADE";

    public static readonly IReadOnlyList<string> All = ["MATRIZ", "FILIAL", "CD", "LOJA", "ESCRITORIO", Unidade, "OUTRO"];

    public static bool IsValid(string? tipo) => tipo is not null && All.Contains(tipo);
}

/// <summary>Regras da localidade (LocalidadesService do Node).</summary>
public partial class Localidade
{
    /// <summary>Exclusão lógica: <c>deleted_at</c> e situação INATIVO (deleteLocalidade do Node).</summary>
    public void Excluir(DateTime now)
    {
        Status = LocalidadeStatus.Inativo;
        this.MarkAsDeleted(now);
    }

    /// <summary>O <c>x?.trim() || null</c> do Node.</summary>
    public static string? TextoOuNulo(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>O <c>x?.replace(/\D/g, '') || null</c> do Node (CEP e telefone só com dígitos).</summary>
    public static string? DigitosOuNulo(string? value)
    {
        if (value is null) return null;
        var digits = new string(value.Where(char.IsAsciiDigit).ToArray());
        return digits.Length == 0 ? null : digits;
    }

    /// <summary>O <c>x?.trim().toUpperCase() || null</c> do Node (UF).</summary>
    public static string? UfOuNulo(string? value)
    {
        var uf = value?.Trim().ToUpperInvariant();
        return string.IsNullOrEmpty(uf) ? null : uf;
    }
}
