namespace Techub.BaseInstalada.Application.Lookups;

/// <summary>Opção de autocomplete: <c>{ id, label, meta }</c> (LookupController do Node).</summary>
public sealed record LookupItemDto<TMeta>(int Id, string Label, TMeta Meta);

/// <summary><c>meta: {}</c> das listas estáticas.</summary>
public sealed record EmptyMeta;

/// <summary>
/// Listas estáticas controladas do LookupController do Node (<c>areas</c>, <c>cargos</c>, <c>departamentos</c>): id = posição + 1,
/// <c>meta</c> vazio. Só autenticação, sem BU ativa (decisão do ADR-014).
/// </summary>
public static class StaticLookups
{
    public static readonly IReadOnlyList<string> Areas =
        ["Operações", "Gestão de Ativos", "Comercial", "Pré-vendas", "Backoffice", "TI", "Administração", "Diretoria", "Financeiro", "Compras", "RH", "Auditoria", "Outro"];

    public static readonly IReadOnlyList<string> Cargos =
        ["Estagiário", "Assistente", "Analista", "Especialista", "Coordenador", "Supervisor", "Gestor", "Gerente", "Diretor", "Administrador", "Outro"];

    public static readonly IReadOnlyList<string> Departamentos =
        ["Operações", "Comercial", "TI", "Backoffice", "Financeiro", "Compras", "RH", "Administração", "Auditoria", "Outro"];

    public static IReadOnlyList<LookupItemDto<EmptyMeta>> Items(IReadOnlyList<string> names) =>
        names.Select((nome, i) => new LookupItemDto<EmptyMeta>(i + 1, nome, new EmptyMeta())).ToList();
}

/// <summary>Parâmetros comuns dos lookups (<c>resolveSearch</c>/<c>resolvePageSize</c> do LookupController do Node).</summary>
public static class LookupParams
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;

    /// <summary>Busca sem espaços nas pontas; vazia = sem busca.</summary>
    public static string? ResolveSearch(string? raw) => raw?.Trim() is { Length: > 0 } search ? search : null;

    /// <summary>
    /// <c>Math.min(isNaN(n) || n &lt; 1 ? 20 : n, 50)</c> com <c>n = parseInt(raw ?? '20', 10)</c>: lê os dígitos iniciais
    /// ("12abc" → 12); sem dígitos, zero ou negativo = 20; acima de 50 = 50.
    /// </summary>
    public static int ResolvePageSize(string? raw)
    {
        var text = (raw ?? "20").AsSpan().TrimStart();
        var negative = false;
        if (text.Length > 0 && text[0] is '+' or '-')
        {
            negative = text[0] == '-';
            text = text[1..];
        }
        var digits = 0;
        while (digits < text.Length && char.IsAsciiDigit(text[digits])) digits++;
        if (digits == 0) return DefaultPageSize;
        var significant = text[..digits].TrimStart('0');
        if (negative || significant.Length == 0) return DefaultPageSize; // n < 1
        if (significant.Length > 9) return MaxPageSize;
        return Math.Min(int.Parse(significant, System.Globalization.CultureInfo.InvariantCulture), MaxPageSize);
    }
}
