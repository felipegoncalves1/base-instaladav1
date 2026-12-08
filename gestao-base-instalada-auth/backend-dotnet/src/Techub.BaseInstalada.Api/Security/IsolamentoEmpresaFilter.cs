using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Techub.BaseInstalada.Application.Acesso;
using Techub.Core.Domain.Exceptions;

namespace Techub.BaseInstalada.Api.Security;

/// <summary>
/// Rota por identificador de registro que pertence a uma empresa (CTX-06): o parâmetro <see cref="RouteParameter"/> é o id de
/// <see cref="Entity"/>. O registro de outra empresa responde como inexistente (404, pelo filtro global) e a tentativa vai para a trilha como violação
/// de isolamento (<see cref="IsolamentoEmpresaFilter"/>). Os testes de isolamento reprovam o build quando uma rota por identificador não tem este
/// atributo nem <see cref="SemIsolamentoEmpresaAttribute"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class IsolamentoEmpresaAttribute(Type entity, string routeParameter = "id") : Attribute
{
    public Type Entity { get; } = entity;

    public string RouteParameter { get; } = routeParameter;
}

/// <summary>Rota por identificador que não é de registro por empresa (usuários, perfis, empresas, dados da própria conta), com o motivo.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class SemIsolamentoEmpresaAttribute(string motivo) : Attribute
{
    public string Motivo { get; } = motivo;
}

/// <summary>
/// Registro das violações de isolamento (CTX-06/CTX-05): rota com <see cref="IsolamentoEmpresaAttribute"/> que respondeu 404 para um id que existe
/// em outra empresa, e gravação recusada pelo interceptor da empresa (<see cref="BusinessUnitIsolationException"/> — a resposta continua a do
/// tratador global). A trilha nunca derruba a requisição.
/// </summary>
public sealed class IsolamentoEmpresaFilter(IsolamentoEmpresaService isolamento, ILogger<IsolamentoEmpresaFilter> logger) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();
        try
        {
            var ct = context.HttpContext.RequestAborted;
            if (executed.Exception is BusinessUnitIsolationException isolation)
            {
                await isolamento.RegistrarAsync(isolation.Entity, null, 403, "Gravação de registro fora da empresa ativa recusada.", ct);
                return;
            }

            if ((executed.Result as IStatusCodeActionResult)?.StatusCode != StatusCodes.Status404NotFound) return;
            foreach (var attribute in context.ActionDescriptor.EndpointMetadata.OfType<IsolamentoEmpresaAttribute>())
            {
                if (!context.RouteData.Values.TryGetValue(attribute.RouteParameter, out var raw)
                    || !int.TryParse(Convert.ToString(raw, System.Globalization.CultureInfo.InvariantCulture), out var id) || id <= 0)
                    continue;
                if (await isolamento.RegistrarSeDeOutraEmpresaAsync(attribute.Entity, attribute.Entity.Name, id, StatusCodes.Status404NotFound, ct))
                    return;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Falha ao registrar a violação de isolamento.");
        }
    }
}
