using System.Globalization;
using System.Text;

namespace Techub.BaseInstalada.Domain.Filiais;

/// <summary>Situações da filial (<c>filiais.status</c>): Ativa e Inativa na tela.</summary>
public static class FilialStatus
{
    public const string Ativo = "ATIVO";
    public const string Inativo = "INATIVO";

    public static readonly IReadOnlyList<string> All = [Ativo, Inativo];

    public static bool IsValid(string? status) => status is not null && All.Contains(status);
}

/// <summary>Ações de situação da filial (FIL-01): inativar (só a Ativa) e reativar (só a Inativa).</summary>
public static class FilialAcao
{
    public const string Inativar = "INATIVAR";
    public const string Reativar = "REATIVAR";

    /// <summary>A ação que cabe na situação atual (a que não cabe não aparece na tela e é recusada pela rota).</summary>
    public static IReadOnlyList<string> Possiveis(string status) => status switch
    {
        FilialStatus.Ativo => [Inativar],
        FilialStatus.Inativo => [Reativar],
        _ => [],
    };
}

/// <summary>
/// Regras da filial no modelo do Novo OE (bloco B02, FIL-01): Código da Filial no ERP (coluna <c>codigo</c>, até 30, único na empresa sem
/// diferenciar maiúsculas, inclusive entre inativas), Descrição (coluna <c>nome</c>, até 120), campos fiscais da Base Instalada, situação que
/// muda só pela inativação e pela reativação (com justificativa) e nenhuma exclusão. Os nomes técnicos das colunas continuam os de antes; os
/// tamanhos das colunas também (50/200): a regra de 30/120 é da aplicação, para a conversão das filiais atuais poder listar o que não cabe.
/// </summary>
public partial class Filial
{
    public const int CodigoMaxLength = 30;
    public const int DescricaoMaxLength = 120;
    public const int CodigoTerceirosMaxLength = 100;
    public const int InscricaoEstadualMaxLength = 50;
    public const int CidadeMaxLength = 100;
    public const int JustificativaMaxLength = 1000;

    /// <summary>As 27 unidades federativas.</summary>
    public static readonly IReadOnlyList<string> Ufs =
    [
        "AC", "AL", "AP", "AM", "BA", "CE", "DF", "ES", "GO", "MA", "MT", "MS", "MG", "PA", "PB", "PR", "PE", "PI", "RJ", "RN", "RS", "RO", "RR",
        "SC", "SP", "SE", "TO",
    ];

    public static bool UfValida(string? uf) => uf is not null && Ufs.Contains(uf);

    public bool IsAtiva => Status == FilialStatus.Ativo;

    /// <summary>Inativa a filial (só a Ativa). Falso = transição não permitida.</summary>
    public bool Inativar()
    {
        if (Status != FilialStatus.Ativo) return false;
        Status = FilialStatus.Inativo;
        return true;
    }

    /// <summary>Reativa a filial (só a Inativa). Falso = transição não permitida.</summary>
    public bool Reativar()
    {
        if (Status != FilialStatus.Inativo) return false;
        Status = FilialStatus.Ativo;
        return true;
    }

    /// <summary>
    /// Chave de comparação do código na empresa: sem diferenciar maiúsculas — e, como o índice único do SQL Server com a collation
    /// <c>_CI_AI</c> do banco, sem acento e sem os espaços à direita. A unicidade e o relatório da conversão comparam por ela.
    /// </summary>
    public static string ChaveCodigo(string? codigo)
    {
        if (string.IsNullOrEmpty(codigo)) return string.Empty;
        var decomposed = codigo.TrimEnd(' ').Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) builder.Append(c);
        return builder.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant();
    }

    /// <summary>O <c>x?.trim() || null</c>: texto aparado ou nulo.</summary>
    public static string? TextoOuNulo(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>UF aparada e em maiúsculas; vazia = nula.</summary>
    public static string? UfOuNulo(string? value)
    {
        var uf = value?.Trim().ToUpperInvariant();
        return string.IsNullOrEmpty(uf) ? null : uf;
    }
}
