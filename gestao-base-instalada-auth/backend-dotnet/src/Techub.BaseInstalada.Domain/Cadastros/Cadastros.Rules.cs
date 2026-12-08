using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Cadastros;

/// <summary>Situações do catálogo de equipamentos (<c>status</c> de fabricantes, tecnologias, tipos e modelos de ativo).</summary>
public static class CadastroStatus
{
    public const string Ativo = "ATIVO";
    public const string Inativo = "INATIVO";

    public static readonly IReadOnlyList<string> All = [Ativo, Inativo];

    public static bool IsValid(string? status) => status is not null && All.Contains(status);
}

/// <summary>
/// Cadastro do catálogo com a forma simples — Fabricante, Tecnologia de Equipamento e Tipo de Ativo têm os mesmos campos e as mesmas regras
/// (CAT-01): nome único na empresa pela forma normalizada, Código de Terceiros opcional e a situação, que muda só pela inativação e pela reativação.
/// </summary>
public interface ICadastroSimples : IBusinessUnitScoped, ISoftDelete, IAudited
{
    int Id { get; }

    string Nome { get; set; }

    string? CodigoTerceiros { get; set; }

    string Status { get; set; }
}

public partial class Fabricante : ICadastroSimples;

public partial class Tecnologia : ICadastroSimples;

public partial class TipoAtivo : ICadastroSimples;

/// <summary>Regras comuns do catálogo de equipamentos (Épico 3 — CAT-01, CAT-02 e CAT-05).</summary>
public static partial class CatalogoRegras
{
    /// <summary>Nome dos quatro cadastros: até 120 (CAT-01/CAT-02; a coluna passa a 120 na conversão da CAT-05).</summary>
    public const int NomeMaxLength = 120;

    /// <summary>Código de Terceiros de Fabricante, Tecnologia e Tipo de Ativo.</summary>
    public const int CodigoTerceirosMaxLength = 120;

    /// <summary>Part Number do Modelo (CAT-02).</summary>
    public const int PartNumberMaxLength = 60;

    /// <summary>Código do Produto do Modelo (o antigo Código de Terceiros do Modelo, CAT-02): o limite do Novo OE.</summary>
    public const int CodigoProdutoMaxLength = 40;

    /// <summary>Descrição do Modelo (CAT-02).</summary>
    public const int DescricaoMaxLength = 500;

    /// <summary>Justificativa da inativação e da reativação.</summary>
    public const int JustificativaMaxLength = 1000;

    /// <summary>
    /// Forma normalizada do nome (CAT-01): sem os espaços das pontas, com os espaços internos reduzidos a um e sem diferenciar maiúsculas — e, como
    /// a comparação do índice único no banco (collation <c>_CI_AI</c>, a mesma regra do B02/B03), sem diferenciar acentos. É a mesma forma da
    /// coluna computada <c>nome_normalizado</c> (só o caractere espaço conta como espaço, como o <c>LTRIM</c>/<c>RTRIM</c>/<c>REPLACE</c> do SQL).
    /// </summary>
    public static string ChaveNome(string? nome)
    {
        if (string.IsNullOrEmpty(nome)) return string.Empty;
        return SemAcentoMaiusculo(EspacosInternos().Replace(nome.Trim(' '), " "));
    }

    /// <summary>
    /// Chave do Part Number e do Código do Produto (CAT-02): sem os espaços das pontas e sem diferenciar maiúsculas (nem acentos, como o índice
    /// único do banco), com a pontuação interna.
    /// </summary>
    public static string ChaveCodigo(string? codigo)
    {
        if (string.IsNullOrEmpty(codigo)) return string.Empty;
        return SemAcentoMaiusculo(codigo.Trim(' '));
    }

    /// <summary>O <c>(x || '').trim() || null</c>: texto aparado ou nulo.</summary>
    public static string? TextoOuNulo(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>Os dois códigos (Código de Terceiros) são compatíveis na réplica: vazio de um dos lados não impede; preenchidos, a mesma chave.</summary>
    public static bool CodigosCompativeis(string? origem, string? destino) =>
        TextoOuNulo(origem) is not { } o || TextoOuNulo(destino) is not { } d || ChaveCodigo(o) == ChaveCodigo(d);

    private static string SemAcentoMaiusculo(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) builder.Append(c);
        return builder.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant();
    }

    [GeneratedRegex(" {2,}")]
    private static partial Regex EspacosInternos();
}

public static class CadastroSimplesRules
{
    /// <summary>Preenche o cadastro novo (nome já aparado; código de terceiros vazio = nulo), sempre Ativo.</summary>
    public static T Preencher<T>(this T cadastro, int businessUnitId, string nome, string? codigoTerceiros) where T : ICadastroSimples
    {
        cadastro.BusinessUnitId = businessUnitId;
        cadastro.Nome = nome;
        cadastro.CodigoTerceiros = TextoOuNulo(codigoTerceiros);
        cadastro.Status = CadastroStatus.Ativo;
        return cadastro;
    }

    /// <summary>Inativação (CAT-01): só o Ativo passa a Inativo, sem excluir (o cadastro continua nas consultas). Falso = transição não permitida.</summary>
    public static bool Inativar(this ICadastroSimples cadastro)
    {
        if (cadastro.Status != CadastroStatus.Ativo) return false;
        cadastro.Status = CadastroStatus.Inativo;
        return true;
    }

    /// <summary>Reativação (CAT-01): só o Inativo volta a Ativo. Falso = transição não permitida.</summary>
    public static bool Reativar(this ICadastroSimples cadastro)
    {
        if (cadastro.Status != CadastroStatus.Inativo) return false;
        cadastro.Status = CadastroStatus.Ativo;
        return true;
    }

    /// <summary>O <c>(x || '').trim() || null</c> do Node.</summary>
    public static string? TextoOuNulo(string? value) => CatalogoRegras.TextoOuNulo(value);
}

/// <summary>Regras do Modelo (CAT-02). O Código do Produto é a coluna <c>codigo_terceiros</c> (o nome técnico continua, como no B01/B02).</summary>
public partial class ModeloAtivo
{
    /// <summary>Novo Modelo, sempre Ativo, com os textos já conferidos (aparados; vazio = nulo).</summary>
    public static ModeloAtivo Create(int businessUnitId, int fabricanteId, int? tecnologiaId, int tipoAtivoId, string nome,
        string? partNumber, string? codigoProduto, string? descricao) => new()
    {
        BusinessUnitId = businessUnitId,
        FabricanteId = fabricanteId,
        TecnologiaId = tecnologiaId,
        TipoAtivoId = tipoAtivoId,
        Nome = nome,
        PartNumber = CatalogoRegras.TextoOuNulo(partNumber),
        CodigoTerceiros = CatalogoRegras.TextoOuNulo(codigoProduto),
        Descricao = CatalogoRegras.TextoOuNulo(descricao),
        Status = CadastroStatus.Ativo,
    };

    /// <summary>Inativação (CAT-02): só o Ativo passa a Inativo, sem excluir. Falso = transição não permitida.</summary>
    public bool Inativar()
    {
        if (Status != CadastroStatus.Ativo) return false;
        Status = CadastroStatus.Inativo;
        return true;
    }

    /// <summary>Reativação (CAT-02): só o Inativo volta a Ativo. Falso = transição não permitida.</summary>
    public bool Reativar()
    {
        if (Status != CadastroStatus.Inativo) return false;
        Status = CadastroStatus.Ativo;
        return true;
    }
}
