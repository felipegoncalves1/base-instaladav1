using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Errors;
using Techub.Core.Api.Export;
using Techub.Core.Api.Http;
using Techub.Core.Api.Import;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Export;
using Techub.Core.Application.Import;

namespace Techub.Core.Api;

public static class TechubApiExtensions
{
    /// <summary>
    /// Serviços HTTP comuns: controllers com o JSON do contrato, envelope para erro de leitura do corpo, tratamento de
    /// exceções, contexto da requisição e autorização por permissão. Devolve o <see cref="IMvcBuilder"/> para a aplicação
    /// acrescentar partes.
    /// </summary>
    public static IMvcBuilder AddTechubApi(this IServiceCollection services, TimeSpan utcOffset)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<IRequestContext, HttpRequestContext>();
        services.AddSingleton(new ContentTypeGuardOptions());
        services.AddSingleton(TrustProxySetting.None); // a aplicação troca pelo TRUST_PROXY
        services.AddSingleton<RateLimitStore>();
        services.AddExceptionHandler<ApiExceptionHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ApiAuthorizationResultHandler>();
        services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(o => TechubJson.Configure(o.SerializerOptions, utcOffset));

        return services
            .AddControllers()
            .AddJsonOptions(o => TechubJson.Configure(o.JsonSerializerOptions, utcOffset))
            .ConfigureApiBehaviorOptions(o =>
            {
                // Corpo ilegível (JSON malformado ou tipo errado): o envelope do errorHandler do Node.
                o.InvalidModelStateResponseFactory = context => new BadRequestObjectResult(
                    ApiResponseWriter.Failure(context.HttpContext, StatusCodes.Status400BadRequest, "Payload JSON inválido.", ApiErrorCodes.InvalidJson));
            });
    }

    /// <summary>
    /// Exportação de listagens para .xlsx: <see cref="ISpreadsheetWriter"/> com ClosedXML e o
    /// <see cref="SpreadsheetExporter"/> (coleta paginada com limite de 10.000 linhas). Exige um <c>IClock</c> registrado.
    /// <paramref name="creator"/> vai nas propriedades da planilha.
    /// </summary>
    public static IServiceCollection AddTechubSpreadsheetExport(this IServiceCollection services, string creator)
    {
        services.AddSingleton(new SpreadsheetWriterOptions { Creator = creator });
        services.AddSingleton<ISpreadsheetWriter, ClosedXmlSpreadsheetWriter>();
        services.AddSingleton<SpreadsheetExporter>();
        return services;
    }

    /// <summary>
    /// Importação de planilhas: <see cref="ISpreadsheetReader"/> com ClosedXML para .xlsx (o CSV é lido pelo
    /// <see cref="CsvSheetReader"/> do Core.Application, sem dependência).
    /// </summary>
    public static IServiceCollection AddTechubSpreadsheetImport(this IServiceCollection services)
    {
        services.AddSingleton<ISpreadsheetReader, ClosedXmlSpreadsheetReader>();
        return services;
    }

    /// <summary>
    /// Pipeline comum, no início: correlação, tratamento de exceções, 404/405 no envelope ("Rota não encontrada."),
    /// cabeçalhos de segurança e guarda de Content-Type. Depois dele, a aplicação liga CORS, autenticação e autorização.
    /// </summary>
    public static IApplicationBuilder UseTechubApi(this IApplicationBuilder app)
    {
        app.UseMiddleware<RequestContextMiddleware>();
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            // Só chega aqui se nenhum IExceptionHandler tratou (não deve acontecer).
            ExceptionHandler = context => ApiResponseWriter.WriteErrorAsync(context, StatusCodes.Status500InternalServerError,
                ApiExceptionHandler.GenericMessage, ApiErrorCodes.InternalError),
        });
        app.UseStatusCodePages(async statusContext =>
        {
            var context = statusContext.HttpContext;
            if (context.Response.StatusCode is StatusCodes.Status404NotFound or StatusCodes.Status405MethodNotAllowed)
            {
                context.Response.Headers.Remove("Allow");
                await ApiResponseWriter.WriteErrorAsync(context, StatusCodes.Status404NotFound, "Rota não encontrada.", ApiErrorCodes.RouteNotFound);
            }
        });
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseMiddleware<ContentTypeGuardMiddleware>();
        return app;
    }
}
