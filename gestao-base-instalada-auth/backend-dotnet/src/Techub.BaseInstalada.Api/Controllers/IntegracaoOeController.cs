using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Integração com o Novo OE (bloco B13 — ABI-01): a rota de entrada das Solicitações de Conciliação, autenticada por <b>credencial técnica</b> (chave de
/// acesso, assinatura do corpo e carimbo de tempo — sem token de usuário e sem a empresa da sessão: a empresa vem do código do Tenant), e a configuração
/// da integração, única para a aplicação e só do administrador global (<c>[RequireGlobalAdmin]</c>: os demais, inclusive quem tem <c>integracoes</c>
/// alterar na empresa, recebem 403 <c>GLOBAL_ADMIN_REQUIRED</c> com a negação na trilha).
/// </summary>
[Route("api/v1/integracoes/oe")]
public sealed class IntegracaoOeController(
    SolicitacaoOeRecebimentoService recebimento,
    IntegracaoOeConfiguracaoService configuracao,
    SolicitacaoOeIntegracaoService middleware,
    IRequestContext request) : ApiControllerBase
{
    /// <summary>Bloco B14: o cabeçalho com o código do Tenant nas rotas do conflito de versão (o Nº se repete entre Tenants).</summary>
    public const string CabecalhoTenant = "X-Tenant-Id";

    // ── Bloco B14 (ABI-04 [proposta]): consulta e resultado da conciliação do conflito de versão, confirmação da entrega da resposta ao OE ────────

    /// <summary>
    /// GET /api/v1/integracoes/oe/solicitacoes/{numero} — com <c>X-Tenant-Id</c> e a credencial da rota de entrada (o conteúdo assinado é
    /// <c>"{carimbo}.{tenant}.GET {caminho}"</c>): a situação, a versão decidida, a decisão e o estado operacional dos ciclos envolvidos.
    /// </summary>
    [HttpGet("solicitacoes/{numero}")]
    [AllowAnonymous]
    [ErrorFallback(SolicitacaoOeMessages.IntegracaoErro)]
    public async Task<IActionResult> ConsultarSolicitacao(string numero, CancellationToken cancellationToken) =>
        Responder(await middleware.ConsultarAsync(numero, Chamada(string.Empty), cancellationToken));

    /// <summary>
    /// POST /api/v1/integracoes/oe/conciliacoes — com <c>X-Tenant-Id</c> (conteúdo assinado <c>"{carimbo}.{tenant}.{corpo}"</c>): o resultado da
    /// conciliação (<c>{ numeroSolicitacao, versaoDecidida, versaoVigenteOe, resultado: CONSISTENTE|NAO_CONSISTENTE, divergencias }</c>).
    /// </summary>
    [HttpPost("conciliacoes")]
    [AllowAnonymous]
    [ErrorFallback(SolicitacaoOeMessages.IntegracaoErro)]
    public async Task<IActionResult> Conciliar(CancellationToken cancellationToken) =>
        Responder(await middleware.ConciliarAsync(Chamada(await CorpoAsync(cancellationToken)), cancellationToken));

    /// <summary>
    /// POST /api/v1/integracoes/oe/entregas — a confirmação da entrega da resposta ao OE (<c>{ eventId, resultado: ENTREGUE|NAO_ACEITA, entregueEm }</c>,
    /// conteúdo assinado <c>"{carimbo}.{corpo}"</c>).
    /// </summary>
    [HttpPost("entregas")]
    [AllowAnonymous]
    [ErrorFallback(SolicitacaoOeMessages.IntegracaoErro)]
    public async Task<IActionResult> ConfirmarEntrega(CancellationToken cancellationToken) =>
        Responder(await middleware.ConfirmarEntregaAsync(Chamada(await CorpoAsync(cancellationToken)), cancellationToken));

    private async Task<string> CorpoAsync(CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    private SolicitacaoOeChamadaMiddleware Chamada(string corpo)
    {
        static string? Cabecalho(HttpRequest r, string nome) => r.Headers.TryGetValue(nome, out var valor) && valor.Count > 0 ? valor.ToString() : null;
        return new SolicitacaoOeChamadaMiddleware(Request.Method, $"{Request.Path}{Request.QueryString}", corpo,
            Cabecalho(Request, IntegracaoOeCabecalhos.ChaveAcesso), Cabecalho(Request, IntegracaoOeCabecalhos.Assinatura),
            Cabecalho(Request, IntegracaoOeCabecalhos.CarimboTempo), Cabecalho(Request, CabecalhoTenant), request.CorrelationId);
    }

    private IActionResult Responder(SolicitacaoOeRespostaMiddleware resposta) =>
        resposta.Erro is { } erro ? Failure(erro) : Success(resposta.Data, resposta.Mensagem, resposta.Status);

    /// <summary>
    /// POST /api/v1/integracoes/oe/solicitacoes — recebimento da Solicitação de Conciliação. Cabeçalhos <c>x-oe-access-key</c>, <c>x-oe-timestamp</c>
    /// (segundos Unix ou ISO 8601 com fuso; até 5 minutos) e <c>x-oe-signature</c> (<c>sha256=</c> + HMAC-SHA256 de <c>"{timestamp}.{corpo}"</c> com o
    /// segredo de assinatura). 201 gravada (a repetição devolve a mesma resposta); 409 <c>SOLICITACAO_JA_DECIDIDA</c> (conflito de versão, com a versão
    /// decidida); 400 <c>ESTRUTURA_INVALIDA</c> (a lista dos erros); 422 <c>EMPRESA_NAO_ENCONTRADA</c>/<c>EMPRESA_NAO_ATIVA</c>; 401
    /// <c>CREDENCIAL_INTEGRACAO_INVALIDA</c>; 503 <c>INTEGRACAO_OE_DESABILITADA</c>.
    /// </summary>
    [HttpPost("solicitacoes")]
    [AllowAnonymous]
    [ErrorFallback(SolicitacaoOeMessages.RecebimentoErro)]
    public async Task<IActionResult> ReceberSolicitacao(CancellationToken cancellationToken)
    {
        // O corpo bruto: a assinatura confere os bytes como chegaram (nada de leitura pelo MVC antes).
        string corpo;
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false))
            corpo = await reader.ReadToEndAsync(cancellationToken);

        static string? Cabecalho(HttpRequest r, string nome) => r.Headers.TryGetValue(nome, out var valor) && valor.Count > 0 ? valor.ToString() : null;
        var chamada = new SolicitacaoOeChamada(corpo, Cabecalho(Request, IntegracaoOeCabecalhos.ChaveAcesso), Cabecalho(Request, IntegracaoOeCabecalhos.Assinatura),
            Cabecalho(Request, IntegracaoOeCabecalhos.CarimboTempo), request.CorrelationId);
        var resposta = await recebimento.ReceberAsync(chamada, cancellationToken);
        return resposta.Erro is { } erro ? Failure(erro) : Success(resposta.Data, SolicitacaoOeMessages.Recebida, resposta.Status);
    }

    /// <summary>GET /api/v1/integracoes/oe/configuracao — a configuração (sem a chave e o segredo).</summary>
    [HttpGet("configuracao")]
    [RequireGlobalAdmin]
    [ErrorFallback("Erro ao carregar a configuração da integração com o OE.")]
    public async Task<IActionResult> GetConfiguracao(CancellationToken cancellationToken) =>
        Success(await configuracao.GetAsync(cancellationToken), SolicitacaoOeMessages.ConfiguracaoCarregada);

    /// <summary>
    /// PUT /api/v1/integracoes/oe/configuracao <c>{ habilitada, horario_estado_diario }</c> — na habilitação sem chave e segredo, a aplicação gera os
    /// dois e devolve uma vez (<c>credenciais</c>).
    /// </summary>
    [HttpPut("configuracao")]
    [RequireGlobalAdmin]
    [ErrorFallback(SolicitacaoOeMessages.ConfiguracaoErro)]
    public async Task<IActionResult> GravarConfiguracao([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] IntegracaoOeConfiguracaoInput? body,
        CancellationToken cancellationToken)
    {
        var result = await configuracao.GravarAsync(body ?? new IntegracaoOeConfiguracaoInput(null, null), cancellationToken);
        if (result.IsFailure) return Failure(result.Error!);
        return Success(result.Value, result.Value.Credenciais is null ? SolicitacaoOeMessages.ConfiguracaoGravada : SolicitacaoOeMessages.CredenciaisGeradas);
    }

    /// <summary>POST /api/v1/integracoes/oe/configuracao/credenciais — gera de novo a chave de acesso e o segredo (os anteriores deixam de valer).</summary>
    [HttpPost("configuracao/credenciais")]
    [RequireGlobalAdmin]
    [ErrorFallback(SolicitacaoOeMessages.ConfiguracaoErro)]
    public async Task<IActionResult> GerarCredenciais(CancellationToken cancellationToken) =>
        FromResult(await configuracao.GerarCredenciaisAsync(cancellationToken), SolicitacaoOeMessages.CredenciaisGeradas);
}
