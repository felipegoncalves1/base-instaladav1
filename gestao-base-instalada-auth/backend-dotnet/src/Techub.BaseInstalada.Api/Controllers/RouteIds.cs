using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// As duas leituras de id de rota do Node: <c>parseId</c> (Cadastros e Projetos: <c>parseInt</c>; NaN ou ≤ 0 = 400 "ID
/// inválido.") e <c>Number(req.params.id)</c> (Clientes e Contratos: inválido nunca casa = "não encontrado").
/// </summary>
internal static class RouteIds
{
    public const string InvalidIdMessage = "ID inválido.";

    /// <summary>Erro do <c>parseId</c>: 400 VALIDATION_ERROR sem campo.</summary>
    public static Error InvalidId { get; } = Error.Validation(InvalidIdMessage);

    /// <summary><c>parseInt(raw, 10)</c> maior que zero ("12abc" → 12); senão nulo.</summary>
    public static int? ParsePositive(string raw) => NodeCompat.ParseInt(raw) is > 0 and var id ? id : null;

    /// <summary><c>Number(raw)</c>; inválido vira 0 (nunca existe → "não encontrado", como o NaN do Node).</summary>
    public static int Number(string raw) => NodeCompat.ToNumber(raw) ?? 0;
}
