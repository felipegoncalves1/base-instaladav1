using System.Text.Json.Serialization;

namespace Techub.Core.Application.Results;

/// <summary>
/// Página de uma listagem no formato devolvido pelos services do Node: <c>{ data, total, page, pageSize }</c>. Os nomes
/// JSON são fixos (independem da política de nomes da Api) porque fazem parte do contrato com o front.
/// </summary>
public sealed record PagedResult<T>(
    [property: JsonPropertyName("data")] IReadOnlyList<T> Data,
    [property: JsonPropertyName("total")] int Total,
    [property: JsonPropertyName("page")] int Page,
    [property: JsonPropertyName("pageSize")] int PageSize);

/// <summary>Regras de paginação dos services do Node: página mínima 1; tamanho padrão e teto configuráveis.</summary>
public static class Paging
{
    /// <summary>Página informada se maior que zero; senão 1.</summary>
    public static int ResolvePage(int? page) => page is > 0 ? page.Value : 1;

    /// <summary>Tamanho informado se maior que zero (senão <paramref name="defaultSize"/>), limitado a <paramref name="maxSize"/>.</summary>
    public static int ResolvePageSize(int? pageSize, int defaultSize = 10, int maxSize = 100) =>
        Math.Min(pageSize is > 0 ? pageSize.Value : defaultSize, maxSize);

    public static int Offset(int page, int pageSize) => (page - 1) * pageSize;
}
