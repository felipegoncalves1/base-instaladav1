using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Techub.Core.Api.Errors;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Tratador global de erro (item 9 da etapa 8b): o Node ganhou em 30/11 o <c>asyncRouteErrors.ts</c>, que leva a exceção de qualquer handler
/// async ao <c>errorHandler</c> (500 "Erro interno no servidor. Tente novamente." <c>INTERNAL_ERROR</c>) em vez de derrubar o processo. No .NET
/// o <see cref="ApiExceptionHandler"/> já fazia isso: ação sem <c>[ErrorFallback]</c> responde a mensagem genérica, sem texto técnico.
/// </summary>
public sealed class ErroGlobalTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(int Status, JsonElement Body)> HandleAsync(Exception exception)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        Assert.True(await new ApiExceptionHandler(NullLogger<ApiExceptionHandler>.Instance).TryHandleAsync(context, exception, Ct));
        context.Response.Body.Position = 0;
        return (context.Response.StatusCode, (await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: Ct)).RootElement.Clone());
    }

    [Fact]
    public async Task Excecao_fora_de_tratamento_responde_o_500_generico_do_errorHandler_do_Node()
    {
        foreach (var exception in new Exception[]
                 {
                     new InvalidOperationException("Cannot read properties of undefined (reading 'trim')"),
                     new NullReferenceException(),
                     new FormatException("select * from users where id = NaN"),
                 })
        {
            var (status, body) = await HandleAsync(exception);
            Assert.Equal(500, status);
            Assert.Empty(body.AssertError("INTERNAL_ERROR", "Erro interno no servidor. Tente novamente.").GetProperty("details").EnumerateArray());
            Assert.DoesNotContain("select", body.GetRawText(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(ApiExceptionHandler.GenericMessage, body.GetProperty("message").GetString());
        }
    }
}
