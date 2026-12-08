using Techub.BaseInstalada.Application.Clientes;
using Techub.Core.Api.Responses;

namespace Techub.BaseInstalada.Api.Hosting;

/// <summary>
/// Retirada da Localidade (bloco B08 — CLI-07): a tela e a rota <c>/api/v1/localidades</c> existem só até a conversão das Localidades (para a correção
/// da origem dos impedimentos do relatório). Concluída a conversão (marca <c>CLIENTES_CONVERSAO_CLI07</c>), a rota deixa de existir para todos:
/// 404 "Rota não encontrada.", como uma rota desconhecida — antes da autenticação e da permissão (o módulo <c>localidades</c> sai do catálogo junto).
/// </summary>
public static class LocalidadesRetiradas
{
    public const string Prefixo = "/api/v1/localidades";

    public static IApplicationBuilder UseLocalidadesRetiradas(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (context.Request.Path.StartsWithSegments(Prefixo, StringComparison.OrdinalIgnoreCase)
            && await context.RequestServices.GetRequiredService<LocalidadeConversaoService>().ExecutadaAsync(context.RequestAborted))
        {
            await ApiResponseWriter.WriteErrorAsync(context, StatusCodes.Status404NotFound, LocalidadeConversaoMessages.LocalidadesRetiradas,
                ApiErrorCodes.RouteNotFound);
            return;
        }
        await next(context);
    });
}
