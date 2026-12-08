using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Api.Security;
using Techub.BaseInstalada.Application.Danfe;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Export;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>Parâmetros da fila de Solicitações do OE na query (snake_case, como a tela envia).</summary>
public sealed class SolicitacaoOeFilaQueryString
{
    [FromQuery(Name = "modo")] public string? Modo { get; set; }
    [FromQuery(Name = "situacao")] public string? Situacao { get; set; }
    [FromQuery(Name = "tipo")] public string? Tipo { get; set; }
    [FromQuery(Name = "indicador")] public string? Indicador { get; set; }
    [FromQuery(Name = "projeto_id")] public string? ProjetoId { get; set; }
    [FromQuery(Name = "projeto_codigo")] public string? ProjetoCodigo { get; set; }
    [FromQuery(Name = "contrato")] public string? Contrato { get; set; }
    [FromQuery(Name = "loja")] public string? Loja { get; set; }
    [FromQuery(Name = "ciclo")] public string? Ciclo { get; set; }
    [FromQuery(Name = "numero_serie")] public string? NumeroSerie { get; set; }
    [FromQuery(Name = "numero")] public string? Numero { get; set; }
    [FromQuery(Name = "busca")] public string? Busca { get; set; }
    [FromQuery(Name = "aberta_de")] public string? AbertaDe { get; set; }
    [FromQuery(Name = "aberta_ate")] public string? AbertaAte { get; set; }
    [FromQuery(Name = "somente_atrasadas")] public string? SomenteAtrasadas { get; set; }
    [FromQuery(Name = "page")] public string? Page { get; set; }
    [FromQuery(Name = "pageSize")] public string? PageSize { get; set; }

    public SolicitacaoOeFilaQuery ToQuery() => new()
    {
        Modo = Modo, Situacao = Situacao, Tipo = Tipo, Indicador = Indicador, ProjetoId = ProjetoId, ProjetoCodigo = ProjetoCodigo, Contrato = Contrato,
        Loja = Loja, Ciclo = Ciclo, NumeroSerie = NumeroSerie, Numero = Numero, Busca = Busca, AbertaDe = AbertaDe, AbertaAte = AbertaAte,
        SomenteAtrasadas = SomenteAtrasadas, Page = Page, PageSize = PageSize,
    };
}

/// <summary>
/// Fila de Solicitações do OE (bloco B13 — ABI-02), módulo <c>solicitacoes_oe</c> (consultar; sem a permissão, 403 com a negação na trilha). Segue a
/// abrangência do usuário na empresa ativa, e não o Projeto ativo (exceção da CTX-03).
/// </summary>
[Route("api/v1/solicitacoes-oe")]
[IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.SolicitacoesOe.SolicitacaoOe))]
public sealed class SolicitacoesOeController(
    SolicitacaoOeQueryService consultas,
    SolicitacaoOeAnaliseService analises,
    SolicitacaoOeDecisaoService decisoes,
    DanfeService danfe) : ApiControllerBase
{
    private const string Module = SolicitacaoOeMessages.Module;

    /// <summary>
    /// GET /api/v1/solicitacoes-oe?modo=projeto|ciclo|todas&amp;situacao&amp;tipo&amp;indicador&amp;projeto_id&amp;contrato&amp;loja&amp;ciclo&amp;numero_serie&amp;numero&amp;busca&amp;aberta_de&amp;aberta_ate&amp;somente_atrasadas&amp;page&amp;pageSize
    /// — os contadores do topo e as linhas (agrupadas por Projeto ou por ciclo, ou a página no modo Todas). <c>busca</c> é a busca única do cabeçalho
    /// (contém, em Nº, Contrato, loja, Projeto, ciclos e números de série).
    /// </summary>
    [HttpGet]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(SolicitacaoOeMessages.ListarErro)]
    public async Task<IActionResult> List([FromQuery] SolicitacaoOeFilaQueryString query, CancellationToken cancellationToken) =>
        Success(await consultas.ListAsync(query.ToQuery(), cancellationToken), SolicitacaoOeMessages.Listadas);

    /// <summary>GET /api/v1/solicitacoes-oe/resumo — Aguardando análise, Em reanálise e Atrasadas (o menu e o cartão da página Início).</summary>
    [HttpGet("resumo")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(SolicitacaoOeMessages.ListarErro)]
    public async Task<IActionResult> Resumo(CancellationToken cancellationToken) =>
        Success(await consultas.ResumoAsync(cancellationToken), SolicitacaoOeMessages.Resumo);

    /// <summary>GET /api/v1/solicitacoes-oe/export — a lista filtrada em CSV, com as colunas da fila.</summary>
    [HttpGet("export")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(SolicitacaoOeMessages.ExportarErro)]
    public async Task<IActionResult> Export([FromQuery] SolicitacaoOeFilaQueryString query, CancellationToken cancellationToken) =>
        FromFile(await consultas.ExportCsvAsync(query.ToQuery(), cancellationToken));

    // ── Bloco B14: análise (ABI-03) e decisão (ABI-04) — a abrangência, não o Projeto ativo (fora dela: 403 projeto-fora-do-contexto) ──────

    /// <summary>
    /// GET /api/v1/solicitacoes-oe/:id?versao=&amp;tipo_ativo_id= — a análise (cabeçalho, comparação, verificações com a prévia dos cadastros, dependências,
    /// alterações desde a abertura, documentos, versões e histórico). Sem versão = a vigente; a Substituída abre só para leitura.
    /// </summary>
    [HttpGet("{id:int}")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(SolicitacaoOeMessages.AnaliseErro)]
    public async Task<IActionResult> Analise(int id, [FromQuery(Name = "versao")] int? versao, [FromQuery(Name = "tipo_ativo_id")] int? tipoAtivoId,
        CancellationToken cancellationToken) =>
        FromResult(await analises.AnaliseAsync(id, versao, tipoAtivoId, cancellationToken), SolicitacaoOeMessages.AnaliseCarregada);

    /// <summary>GET /api/v1/solicitacoes-oe/:id/documentos/:indice?formato=xml|danfe&amp;versao= — o XML recebido ou o DANFE (PDF).</summary>
    [HttpGet("{id:int}/documentos/{indice:int}")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(SolicitacaoOeMessages.DocumentoErro)]
    public async Task<IActionResult> Documento(int id, int indice, [FromQuery(Name = "formato")] string? formato, [FromQuery(Name = "versao")] int? versao,
        CancellationToken cancellationToken) =>
        FromFile(Formato(await analises.DocumentoAsync(id, indice, versao, cancellationToken), formato));

    /// <summary>O XML recebido, ou o DANFE gerado dele (<c>formato=danfe</c>).</summary>
    private Result<ExportFile> Formato(Result<ExportFile> xml, string? formato)
    {
        if (xml.IsFailure || !string.Equals(formato, "danfe", StringComparison.OrdinalIgnoreCase)) return xml;
        var pdf = danfe.Preview(System.Text.Encoding.UTF8.GetString(xml.Value.Content));
        return pdf.IsFailure ? pdf.Error! : new ExportFile(Path.ChangeExtension(xml.Value.FileName, ".pdf"), "application/pdf", pdf.Value);
    }

    /// <summary>
    /// POST /api/v1/solicitacoes-oe/:id/confirmar <c>{ versao, ciente_alertas, regularizacao_fiscal, observacao, tipo_ativo_id }</c> — 409
    /// <c>VERSAO_SUBSTITUIDA</c>/<c>SOLICITACAO_JA_DECIDIDA</c>; 422 <c>VERIFICACAO_IMPEDE</c> (os motivos nos detalhes); 400 <c>CIENCIA_ALERTAS</c>/
    /// <c>REGULARIZACAO_FISCAL</c>; a recusa da operação com a mensagem dela; 503 <c>OPERACAO_NAO_REGISTRADA</c> (nada gravado).
    /// </summary>
    [HttpPost("{id:int}/confirmar")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(SolicitacaoOeMessages.DecisaoErro)]
    public async Task<IActionResult> Confirmar(int id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SolicitacaoOeConfirmarInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await decisoes.ConfirmarAsync(id, body ?? new SolicitacaoOeConfirmarInput(), cancellationToken), SolicitacaoOeMessages.Confirmada);

    /// <summary>POST /api/v1/solicitacoes-oe/:id/recusar <c>{ versao, motivo }</c> — o motivo é obrigatório; as dependentes passam a Em reanálise.</summary>
    [HttpPost("{id:int}/recusar")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(SolicitacaoOeMessages.DecisaoErro)]
    public async Task<IActionResult> Recusar(int id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SolicitacaoOeRecusarInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await decisoes.RecusarAsync(id, body ?? new SolicitacaoOeRecusarInput(), cancellationToken), SolicitacaoOeMessages.Recusada);

    /// <summary>POST /api/v1/solicitacoes-oe/:id/regularizar <c>{ justificativa }</c> — só no conflito Pendente de regularização; volta a Em conciliação.</summary>
    [HttpPost("{id:int}/regularizar")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(SolicitacaoOeMessages.DecisaoErro)]
    public async Task<IActionResult> Regularizar(int id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SolicitacaoOeRegularizarInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await decisoes.RegularizarAsync(id, body ?? new SolicitacaoOeRegularizarInput(), cancellationToken), SolicitacaoOeMessages.Regularizada);

    /// <summary>
    /// Bloco B15 (ABI-05): POST /api/v1/solicitacoes-oe/:id/pedir-correcao <c>{ versao, inconsistencia, o_que_corrigir, campos_afetados }</c> — só Em
    /// reanálise (409 <c>PEDIDO_CORRECAO_NAO_DISPONIVEL</c>); a inconsistência e o que corrigir são obrigatórios; a solicitação passa a Aguardando correção
    /// no OE e o pedido vai ao OE (<c>conciliacao.correcao_solicitada</c>).
    /// </summary>
    [HttpPost("{id:int}/pedir-correcao")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(SolicitacaoOeMessages.DecisaoErro)]
    public async Task<IActionResult> PedirCorrecao(int id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SolicitacaoOePedirCorrecaoInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await decisoes.PedirCorrecaoAsync(id, body ?? new SolicitacaoOePedirCorrecaoInput(), cancellationToken), SolicitacaoOeMessages.CorrecaoPedida);
}
