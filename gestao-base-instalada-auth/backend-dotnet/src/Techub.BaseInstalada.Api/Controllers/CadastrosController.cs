using Techub.BaseInstalada.Api.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Cadastros;
using Techub.BaseInstalada.Application.Historico;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Catálogo de equipamentos da empresa ativa (Épico 3, bloco B05): Fabricantes, Tecnologias de Equipamento, Tipos de Ativo e Modelos, cada um com a
/// permissão do próprio módulo (<c>fabricantes</c>, <c>tecnologias</c>, <c>tipos_ativo</c>, <c>modelos_ativo</c>): consultar (lista, detalhe,
/// histórico, "Empresas com este cadastro", destinos e prévia da réplica), incluir (cadastro; na réplica, conferida em cada empresa de destino),
/// alterar (edição e reativação) e excluir (inativação). Não há exclusão: as rotas DELETE saíram (CAT-01/CAT-02). O relatório da conversão (CAT-05)
/// da empresa ativa é de quem tem <c>modelos_ativo</c> consultar; o de todas as empresas e a execução, só do administrador global. Ids da rota pelo
/// <c>parseId</c> do Node (inválido = 400 "ID inválido.").
/// </summary>
[Route("api/v1/cadastros")]
[ErrorFallback(Fallback)]
public sealed class CadastrosController(CadastrosAuxService cadastros, CatalogoReplicaService replica, CatalogoConversaoService conversao)
    : ApiControllerBase
{
    private const string Fallback = "Erro interno.";
    private const string ReplicaConcluida = "Réplica concluída.";

    // ── Fabricantes (CAT-01, CAT-03) ──

    [HttpGet("fabricantes")]
    [RequirePermission("fabricantes", PermissionAction.Read)]
    public Task<IActionResult> ListFabricantes([FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery] string? search,
        [FromQuery] string? status, [FromQuery] string? sort, CancellationToken cancellationToken) =>
        ListSimpleAsync(CadastroTipo.Fabricantes, page, pageSize, search, status, sort, "Fabricantes listados com sucesso.", cancellationToken);

    /// <summary>GET .../fabricantes/replica/destinos?nome= — as empresas de destino de "Replicar também para" (CAT-03), antes de gravar.</summary>
    [HttpGet("fabricantes/replica/destinos")]
    [RequirePermission("fabricantes", PermissionAction.Create)]
    public Task<IActionResult> DestinosFabricantesPorNome([FromQuery] string? nome, CancellationToken cancellationToken) =>
        DestinosPorNomeAsync(CadastroTipo.Fabricantes, nome, cancellationToken);

    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.Fabricante))]
    [HttpGet("fabricantes/{id}")]
    [RequirePermission("fabricantes", PermissionAction.Read)]
    public Task<IActionResult> GetFabricante(string id, CancellationToken cancellationToken) =>
        GetSimpleAsync(CadastroTipo.Fabricantes, id, "Fabricante carregado.", cancellationToken);

    [HttpPost("fabricantes")]
    [RequirePermission("fabricantes", PermissionAction.Create)]
    public Task<IActionResult> CreateFabricante([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CadastroSimplesCreateInput? body,
        CancellationToken cancellationToken) =>
        CreateSimpleAsync(CadastroTipo.Fabricantes, body, "Fabricante criado com sucesso.", cancellationToken);

    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.Fabricante))]
    [HttpPut("fabricantes/{id}")]
    [HttpPatch("fabricantes/{id}")]
    [RequirePermission("fabricantes", PermissionAction.Update)]
    public Task<IActionResult> UpdateFabricante(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CadastroSimplesUpdateInput? body,
        CancellationToken cancellationToken) =>
        UpdateSimpleAsync(CadastroTipo.Fabricantes, id, body, "Fabricante atualizado com sucesso.", cancellationToken);

    /// <summary>POST .../fabricantes/:id/inativar — <c>{ justificativa }</c> (permissão excluir; CAT-01: não há exclusão).</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.Fabricante))]
    [HttpPost("fabricantes/{id}/inativar")]
    [RequirePermission("fabricantes", PermissionAction.Delete)]
    public Task<IActionResult> InativarFabricante(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CatalogoSituacaoInput? body,
        CancellationToken cancellationToken) =>
        SituacaoSimplesAsync(CadastroTipo.Fabricantes, id, body, inativar: true, "Fabricante inativado com sucesso.", cancellationToken);

    /// <summary>POST .../fabricantes/:id/reativar — <c>{ justificativa }</c> (permissão alterar).</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.Fabricante))]
    [HttpPost("fabricantes/{id}/reativar")]
    [RequirePermission("fabricantes", PermissionAction.Update)]
    public Task<IActionResult> ReativarFabricante(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CatalogoSituacaoInput? body,
        CancellationToken cancellationToken) =>
        SituacaoSimplesAsync(CadastroTipo.Fabricantes, id, body, inativar: false, "Fabricante reativado com sucesso.", cancellationToken);

    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.Fabricante))]
    [HttpGet("fabricantes/{id}/alteracoes")]
    [RequirePermission("fabricantes", PermissionAction.Read)]
    [ErrorFallback(ChangeHistoryService.FallbackMessage)]
    public async Task<IActionResult> AlteracoesFabricante(string id, [FromServices] ChangeHistoryService history, CancellationToken cancellationToken) =>
        FromResult(await history.GetAsync(HistoryResources.Fabricantes, NodeCompat.ToNumber(id), cancellationToken), ChangeHistoryService.SuccessMessage);

    /// <summary>GET .../fabricantes/:id/empresas — "Empresas com este cadastro" (CAT-03): as outras empresas disponíveis com o mesmo nome normalizado.</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.Fabricante))]
    [HttpGet("fabricantes/{id}/empresas")]
    [RequirePermission("fabricantes", PermissionAction.Read)]
    public Task<IActionResult> EmpresasFabricante(string id, CancellationToken cancellationToken) =>
        EmpresasAsync(CadastroTipo.Fabricantes, id, cancellationToken);

    /// <summary>GET .../fabricantes/:id/replica/destinos — as empresas de destino da réplica (CAT-03), com as desabilitadas e o motivo.</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.Fabricante))]
    [HttpGet("fabricantes/{id}/replica/destinos")]
    [RequirePermission("fabricantes", PermissionAction.Read)]
    public Task<IActionResult> DestinosFabricante(string id, CancellationToken cancellationToken) =>
        DestinosAsync(CadastroTipo.Fabricantes, id, cancellationToken);

    /// <summary>POST .../fabricantes/:id/replicar — <c>{ empresas }</c>: a réplica (CAT-03), com a ação incluir conferida em cada empresa de destino.</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.Fabricante))]
    [HttpPost("fabricantes/{id}/replicar")]
    [RequirePermission("fabricantes", PermissionAction.Read)]
    public Task<IActionResult> ReplicarFabricante(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CatalogoReplicarInput? body,
        CancellationToken cancellationToken) =>
        ReplicarSimplesAsync(CadastroTipo.Fabricantes, id, body, cancellationToken);

    // ── Tecnologias (CAT-01, CAT-03) ──

    [HttpGet("tecnologias")]
    [RequirePermission("tecnologias", PermissionAction.Read)]
    public Task<IActionResult> ListTecnologias([FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery] string? search,
        [FromQuery] string? status, [FromQuery] string? sort, CancellationToken cancellationToken) =>
        ListSimpleAsync(CadastroTipo.Tecnologias, page, pageSize, search, status, sort, "Tecnologias listadas com sucesso.", cancellationToken);

    /// <summary>GET .../tecnologias/replica/destinos?nome= — as empresas de destino de "Replicar também para" (CAT-03), antes de gravar.</summary>
    [HttpGet("tecnologias/replica/destinos")]
    [RequirePermission("tecnologias", PermissionAction.Create)]
    public Task<IActionResult> DestinosTecnologiasPorNome([FromQuery] string? nome, CancellationToken cancellationToken) =>
        DestinosPorNomeAsync(CadastroTipo.Tecnologias, nome, cancellationToken);

    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.Tecnologia))]
    [HttpGet("tecnologias/{id}")]
    [RequirePermission("tecnologias", PermissionAction.Read)]
    public Task<IActionResult> GetTecnologia(string id, CancellationToken cancellationToken) =>
        GetSimpleAsync(CadastroTipo.Tecnologias, id, "Tecnologia carregada.", cancellationToken);

    [HttpPost("tecnologias")]
    [RequirePermission("tecnologias", PermissionAction.Create)]
    public Task<IActionResult> CreateTecnologia([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CadastroSimplesCreateInput? body,
        CancellationToken cancellationToken) =>
        CreateSimpleAsync(CadastroTipo.Tecnologias, body, "Tecnologia criada com sucesso.", cancellationToken);

    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.Tecnologia))]
    [HttpPut("tecnologias/{id}")]
    [HttpPatch("tecnologias/{id}")]
    [RequirePermission("tecnologias", PermissionAction.Update)]
    public Task<IActionResult> UpdateTecnologia(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CadastroSimplesUpdateInput? body,
        CancellationToken cancellationToken) =>
        UpdateSimpleAsync(CadastroTipo.Tecnologias, id, body, "Tecnologia atualizada com sucesso.", cancellationToken);

    /// <summary>POST .../tecnologias/:id/inativar — <c>{ justificativa }</c> (permissão excluir; CAT-01: não há exclusão).</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.Tecnologia))]
    [HttpPost("tecnologias/{id}/inativar")]
    [RequirePermission("tecnologias", PermissionAction.Delete)]
    public Task<IActionResult> InativarTecnologia(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CatalogoSituacaoInput? body,
        CancellationToken cancellationToken) =>
        SituacaoSimplesAsync(CadastroTipo.Tecnologias, id, body, inativar: true, "Tecnologia inativada com sucesso.", cancellationToken);

    /// <summary>POST .../tecnologias/:id/reativar — <c>{ justificativa }</c> (permissão alterar).</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.Tecnologia))]
    [HttpPost("tecnologias/{id}/reativar")]
    [RequirePermission("tecnologias", PermissionAction.Update)]
    public Task<IActionResult> ReativarTecnologia(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CatalogoSituacaoInput? body,
        CancellationToken cancellationToken) =>
        SituacaoSimplesAsync(CadastroTipo.Tecnologias, id, body, inativar: false, "Tecnologia reativada com sucesso.", cancellationToken);

    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.Tecnologia))]
    [HttpGet("tecnologias/{id}/alteracoes")]
    [RequirePermission("tecnologias", PermissionAction.Read)]
    [ErrorFallback(ChangeHistoryService.FallbackMessage)]
    public async Task<IActionResult> AlteracoesTecnologia(string id, [FromServices] ChangeHistoryService history, CancellationToken cancellationToken) =>
        FromResult(await history.GetAsync(HistoryResources.Tecnologias, NodeCompat.ToNumber(id), cancellationToken), ChangeHistoryService.SuccessMessage);

    /// <summary>GET .../tecnologias/:id/empresas — "Empresas com este cadastro" (CAT-03): as outras empresas disponíveis com o mesmo nome normalizado.</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.Tecnologia))]
    [HttpGet("tecnologias/{id}/empresas")]
    [RequirePermission("tecnologias", PermissionAction.Read)]
    public Task<IActionResult> EmpresasTecnologia(string id, CancellationToken cancellationToken) =>
        EmpresasAsync(CadastroTipo.Tecnologias, id, cancellationToken);

    /// <summary>GET .../tecnologias/:id/replica/destinos — as empresas de destino da réplica (CAT-03), com as desabilitadas e o motivo.</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.Tecnologia))]
    [HttpGet("tecnologias/{id}/replica/destinos")]
    [RequirePermission("tecnologias", PermissionAction.Read)]
    public Task<IActionResult> DestinosTecnologia(string id, CancellationToken cancellationToken) =>
        DestinosAsync(CadastroTipo.Tecnologias, id, cancellationToken);

    /// <summary>POST .../tecnologias/:id/replicar — <c>{ empresas }</c>: a réplica (CAT-03), com a ação incluir conferida em cada empresa de destino.</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.Tecnologia))]
    [HttpPost("tecnologias/{id}/replicar")]
    [RequirePermission("tecnologias", PermissionAction.Read)]
    public Task<IActionResult> ReplicarTecnologia(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CatalogoReplicarInput? body,
        CancellationToken cancellationToken) =>
        ReplicarSimplesAsync(CadastroTipo.Tecnologias, id, body, cancellationToken);

    // ── TiposAtivo (CAT-01, CAT-03) ──

    [HttpGet("tipos-ativo")]
    [RequirePermission("tipos_ativo", PermissionAction.Read)]
    public Task<IActionResult> ListTiposAtivo([FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery] string? search,
        [FromQuery] string? status, [FromQuery] string? sort, CancellationToken cancellationToken) =>
        ListSimpleAsync(CadastroTipo.TiposAtivo, page, pageSize, search, status, sort, "Tipos de ativo listados com sucesso.", cancellationToken);

    /// <summary>GET .../tipos-ativo/replica/destinos?nome= — as empresas de destino de "Replicar também para" (CAT-03), antes de gravar.</summary>
    [HttpGet("tipos-ativo/replica/destinos")]
    [RequirePermission("tipos_ativo", PermissionAction.Create)]
    public Task<IActionResult> DestinosTiposAtivoPorNome([FromQuery] string? nome, CancellationToken cancellationToken) =>
        DestinosPorNomeAsync(CadastroTipo.TiposAtivo, nome, cancellationToken);

    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.TipoAtivo))]
    [HttpGet("tipos-ativo/{id}")]
    [RequirePermission("tipos_ativo", PermissionAction.Read)]
    public Task<IActionResult> GetTipoAtivo(string id, CancellationToken cancellationToken) =>
        GetSimpleAsync(CadastroTipo.TiposAtivo, id, "Tipo de ativo carregado.", cancellationToken);

    [HttpPost("tipos-ativo")]
    [RequirePermission("tipos_ativo", PermissionAction.Create)]
    public Task<IActionResult> CreateTipoAtivo([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CadastroSimplesCreateInput? body,
        CancellationToken cancellationToken) =>
        CreateSimpleAsync(CadastroTipo.TiposAtivo, body, "Tipo de ativo criado com sucesso.", cancellationToken);

    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.TipoAtivo))]
    [HttpPut("tipos-ativo/{id}")]
    [HttpPatch("tipos-ativo/{id}")]
    [RequirePermission("tipos_ativo", PermissionAction.Update)]
    public Task<IActionResult> UpdateTipoAtivo(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CadastroSimplesUpdateInput? body,
        CancellationToken cancellationToken) =>
        UpdateSimpleAsync(CadastroTipo.TiposAtivo, id, body, "Tipo de ativo atualizado com sucesso.", cancellationToken);

    /// <summary>POST .../tipos-ativo/:id/inativar — <c>{ justificativa }</c> (permissão excluir; CAT-01: não há exclusão).</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.TipoAtivo))]
    [HttpPost("tipos-ativo/{id}/inativar")]
    [RequirePermission("tipos_ativo", PermissionAction.Delete)]
    public Task<IActionResult> InativarTipoAtivo(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CatalogoSituacaoInput? body,
        CancellationToken cancellationToken) =>
        SituacaoSimplesAsync(CadastroTipo.TiposAtivo, id, body, inativar: true, "Tipo de ativo inativado com sucesso.", cancellationToken);

    /// <summary>POST .../tipos-ativo/:id/reativar — <c>{ justificativa }</c> (permissão alterar).</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.TipoAtivo))]
    [HttpPost("tipos-ativo/{id}/reativar")]
    [RequirePermission("tipos_ativo", PermissionAction.Update)]
    public Task<IActionResult> ReativarTipoAtivo(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CatalogoSituacaoInput? body,
        CancellationToken cancellationToken) =>
        SituacaoSimplesAsync(CadastroTipo.TiposAtivo, id, body, inativar: false, "Tipo de ativo reativado com sucesso.", cancellationToken);

    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.TipoAtivo))]
    [HttpGet("tipos-ativo/{id}/alteracoes")]
    [RequirePermission("tipos_ativo", PermissionAction.Read)]
    [ErrorFallback(ChangeHistoryService.FallbackMessage)]
    public async Task<IActionResult> AlteracoesTipoAtivo(string id, [FromServices] ChangeHistoryService history, CancellationToken cancellationToken) =>
        FromResult(await history.GetAsync(HistoryResources.TiposAtivo, NodeCompat.ToNumber(id), cancellationToken), ChangeHistoryService.SuccessMessage);

    /// <summary>GET .../tipos-ativo/:id/empresas — "Empresas com este cadastro" (CAT-03): as outras empresas disponíveis com o mesmo nome normalizado.</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.TipoAtivo))]
    [HttpGet("tipos-ativo/{id}/empresas")]
    [RequirePermission("tipos_ativo", PermissionAction.Read)]
    public Task<IActionResult> EmpresasTipoAtivo(string id, CancellationToken cancellationToken) =>
        EmpresasAsync(CadastroTipo.TiposAtivo, id, cancellationToken);

    /// <summary>GET .../tipos-ativo/:id/replica/destinos — as empresas de destino da réplica (CAT-03), com as desabilitadas e o motivo.</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.TipoAtivo))]
    [HttpGet("tipos-ativo/{id}/replica/destinos")]
    [RequirePermission("tipos_ativo", PermissionAction.Read)]
    public Task<IActionResult> DestinosTipoAtivo(string id, CancellationToken cancellationToken) =>
        DestinosAsync(CadastroTipo.TiposAtivo, id, cancellationToken);

    /// <summary>POST .../tipos-ativo/:id/replicar — <c>{ empresas }</c>: a réplica (CAT-03), com a ação incluir conferida em cada empresa de destino.</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.TipoAtivo))]
    [HttpPost("tipos-ativo/{id}/replicar")]
    [RequirePermission("tipos_ativo", PermissionAction.Read)]
    public Task<IActionResult> ReplicarTipoAtivo(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CatalogoReplicarInput? body,
        CancellationToken cancellationToken) =>
        ReplicarSimplesAsync(CadastroTipo.TiposAtivo, id, body, cancellationToken);

    // ── Modelos de ativo (CAT-02, CAT-04, CAT-05) ──

    [HttpGet("modelos-ativo")]
    [RequirePermission("modelos_ativo", PermissionAction.Read)]
    public async Task<IActionResult> ListModelosAtivo([FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery] string? search,
        [FromQuery] string? status, [FromQuery] string? sort, [FromQuery(Name = "fabricante_id")] string? fabricanteId,
        [FromQuery(Name = "tecnologia_id")] string? tecnologiaId, [FromQuery(Name = "tipo_ativo_id")] string? tipoAtivoId,
        CancellationToken cancellationToken)
    {
        var query = new ModeloAtivoListQuery(NodeCompat.ParseInt(page), NodeCompat.ParseInt(pageSize), search, status, sort,
            NodeCompat.ParseInt(fabricanteId), NodeCompat.ParseInt(tecnologiaId), NodeCompat.ParseInt(tipoAtivoId));
        return Success(await cadastros.ListModelosAsync(query, cancellationToken), "Modelos de ativo listados com sucesso.");
    }

    /// <summary>GET .../modelos-ativo/relatorio-conversao — relatório de verificação do catálogo da empresa ativa (CAT-05).</summary>
    [HttpGet("modelos-ativo/relatorio-conversao")]
    [RequirePermission("modelos_ativo", PermissionAction.Read)]
    [ErrorFallback(CadastroMessages.RelatorioErro)]
    public async Task<IActionResult> RelatorioConversaoEmpresa(CancellationToken cancellationToken) =>
        Success(await conversao.RelatorioEmpresaAsync(cancellationToken), CadastroMessages.RelatorioConversao);

    /// <summary>GET /api/v1/cadastros/modelos-ativo/:id/alteracoes: histórico campo a campo.</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.ModeloAtivo))]
    [HttpGet("modelos-ativo/{id}/alteracoes")]
    [RequirePermission("modelos_ativo", PermissionAction.Read)]
    [ErrorFallback(ChangeHistoryService.FallbackMessage)]
    public async Task<IActionResult> AlteracoesModeloAtivo(string id, [FromServices] ChangeHistoryService history, CancellationToken cancellationToken) =>
        FromResult(await history.GetAsync(HistoryResources.ModelosAtivo, NodeCompat.ToNumber(id), cancellationToken), ChangeHistoryService.SuccessMessage);

    /// <summary>Detalhe com "em uso" e as travas da edição (CAT-02).</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.ModeloAtivo))]
    [HttpGet("modelos-ativo/{id}")]
    [RequirePermission("modelos_ativo", PermissionAction.Read)]
    public async Task<IActionResult> GetModeloAtivo(string id, CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } modeloId
            ? FromResult(await cadastros.GetModeloAsync(modeloId, cancellationToken), "Modelo de ativo carregado.")
            : Failure(RouteIds.InvalidId);

    [HttpPost("modelos-ativo")]
    [RequirePermission("modelos_ativo", PermissionAction.Create)]
    public async Task<IActionResult> CreateModeloAtivo([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ModeloAtivoCreateInput? body,
        CancellationToken cancellationToken) =>
        FromResult(await cadastros.CreateModeloAsync(body ?? new ModeloAtivoCreateInput(), cancellationToken), "Modelo de ativo criado com sucesso.",
            StatusCodes.Status201Created);

    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.ModeloAtivo))]
    [HttpPut("modelos-ativo/{id}")]
    [HttpPatch("modelos-ativo/{id}")]
    [RequirePermission("modelos_ativo", PermissionAction.Update)]
    public async Task<IActionResult> UpdateModeloAtivo(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ModeloAtivoUpdateInput? body,
        CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } modeloId
            ? FromResult(await cadastros.UpdateModeloAsync(modeloId, body ?? new ModeloAtivoUpdateInput(), cancellationToken),
                "Modelo de ativo atualizado com sucesso.")
            : Failure(RouteIds.InvalidId);

    /// <summary>POST .../modelos-ativo/:id/inativar — <c>{ justificativa }</c> (permissão excluir).</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.ModeloAtivo))]
    [HttpPost("modelos-ativo/{id}/inativar")]
    [RequirePermission("modelos_ativo", PermissionAction.Delete)]
    public async Task<IActionResult> InativarModeloAtivo(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CatalogoSituacaoInput? body,
        CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } modeloId
            ? FromResult(await cadastros.InativarModeloAsync(modeloId, body ?? new CatalogoSituacaoInput(), cancellationToken),
                "Modelo de ativo inativado com sucesso.")
            : Failure(RouteIds.InvalidId);

    /// <summary>POST .../modelos-ativo/:id/reativar — <c>{ justificativa }</c> (permissão alterar).</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.ModeloAtivo))]
    [HttpPost("modelos-ativo/{id}/reativar")]
    [RequirePermission("modelos_ativo", PermissionAction.Update)]
    public async Task<IActionResult> ReativarModeloAtivo(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CatalogoSituacaoInput? body,
        CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } modeloId
            ? FromResult(await cadastros.ReativarModeloAsync(modeloId, body ?? new CatalogoSituacaoInput(), cancellationToken),
                "Modelo de ativo reativado com sucesso.")
            : Failure(RouteIds.InvalidId);

    /// <summary>GET .../modelos-ativo/:id/replica/previa — a prévia da réplica em cada empresa de destino (CAT-04).</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.ModeloAtivo))]
    [HttpGet("modelos-ativo/{id}/replica/previa")]
    [RequirePermission("modelos_ativo", PermissionAction.Read)]
    public async Task<IActionResult> PreviaReplicaModeloAtivo(string id, CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } modeloId
            ? FromResult(await replica.PreviaModeloAsync(modeloId, cancellationToken), "Prévia da réplica carregada.")
            : Failure(RouteIds.InvalidId);

    /// <summary>POST .../modelos-ativo/:id/replicar — <c>{ empresas, confirmar_dependencias }</c> (CAT-04).</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Cadastros.ModeloAtivo))]
    [HttpPost("modelos-ativo/{id}/replicar")]
    [RequirePermission("modelos_ativo", PermissionAction.Read)]
    public async Task<IActionResult> ReplicarModeloAtivo(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CatalogoReplicarInput? body,
        CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } modeloId
            ? FromResult(await replica.ReplicarModeloAsync(modeloId, body ?? new CatalogoReplicarInput(), cancellationToken), ReplicaConcluida)
            : Failure(RouteIds.InvalidId);

    // ── Conversão do catálogo (CAT-05) — todas as empresas, só o administrador global ──

    /// <summary>GET /api/v1/cadastros/conversao — o relatório de verificação de todas as empresas.</summary>
    [HttpGet("conversao")]
    [RequireGlobalAdmin]
    [ErrorFallback(CadastroMessages.RelatorioErro)]
    public async Task<IActionResult> RelatorioConversao(CancellationToken cancellationToken) =>
        Success(await conversao.RelatorioAsync(cancellationToken), CadastroMessages.RelatorioConversao);

    /// <summary>POST /api/v1/cadastros/conversao — converte se o relatório estiver sem pendência (senão 409 com as pendências).</summary>
    [HttpPost("conversao")]
    [RequireGlobalAdmin]
    [ErrorFallback(CadastroMessages.ConversaoErro)]
    public async Task<IActionResult> Converter(CancellationToken cancellationToken) =>
        FromResult(await conversao.ConverterAsync(cancellationToken), CadastroMessages.ConversaoExecutada);

    // ── Apoio (as três tabelas simples usam o mesmo código) ──

    private async Task<IActionResult> ListSimpleAsync(CadastroTipo tipo, string? page, string? pageSize, string? search, string? status,
        string? sort, string message, CancellationToken cancellationToken) =>
        Success(await cadastros.ListAsync(tipo, new CadastroListQuery(NodeCompat.ParseInt(page), NodeCompat.ParseInt(pageSize), search, status, sort),
            cancellationToken), message);

    private async Task<IActionResult> GetSimpleAsync(CadastroTipo tipo, string id, string message, CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } cadastroId
            ? FromResult(await cadastros.GetAsync(tipo, cadastroId, cancellationToken), message)
            : Failure(RouteIds.InvalidId);

    private async Task<IActionResult> CreateSimpleAsync(CadastroTipo tipo, CadastroSimplesCreateInput? body, string message,
        CancellationToken cancellationToken) =>
        FromResult(await cadastros.CreateAsync(tipo, body ?? new CadastroSimplesCreateInput(), cancellationToken), message, StatusCodes.Status201Created);

    private async Task<IActionResult> UpdateSimpleAsync(CadastroTipo tipo, string id, CadastroSimplesUpdateInput? body, string message,
        CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } cadastroId
            ? FromResult(await cadastros.UpdateAsync(tipo, cadastroId, body ?? new CadastroSimplesUpdateInput(), cancellationToken), message)
            : Failure(RouteIds.InvalidId);

    private async Task<IActionResult> SituacaoSimplesAsync(CadastroTipo tipo, string id, CatalogoSituacaoInput? body, bool inativar, string message,
        CancellationToken cancellationToken)
    {
        if (RouteIds.ParsePositive(id) is not { } cadastroId) return Failure(RouteIds.InvalidId);
        var input = body ?? new CatalogoSituacaoInput();
        return FromResult(inativar
            ? await cadastros.InativarAsync(tipo, cadastroId, input, cancellationToken)
            : await cadastros.ReativarAsync(tipo, cadastroId, input, cancellationToken), message);
    }

    private async Task<IActionResult> EmpresasAsync(CadastroTipo tipo, string id, CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } cadastroId
            ? FromResult(await replica.EmpresasComCadastroAsync(tipo, cadastroId, cancellationToken), "Empresas com este cadastro carregadas.")
            : Failure(RouteIds.InvalidId);

    private async Task<IActionResult> DestinosPorNomeAsync(CadastroTipo tipo, string? nome, CancellationToken cancellationToken) =>
        FromResult(await replica.DestinosPorNomeAsync(tipo, nome, cancellationToken), "Empresas de destino carregadas.");

    private async Task<IActionResult> DestinosAsync(CadastroTipo tipo, string id, CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } cadastroId
            ? FromResult(await replica.DestinosAsync(tipo, cadastroId, cancellationToken), "Empresas de destino carregadas.")
            : Failure(RouteIds.InvalidId);

    private async Task<IActionResult> ReplicarSimplesAsync(CadastroTipo tipo, string id, CatalogoReplicarInput? body,
        CancellationToken cancellationToken) =>
        RouteIds.ParsePositive(id) is { } cadastroId
            ? FromResult(await replica.ReplicarSimplesAsync(tipo, cadastroId, body?.Empresas, cancellationToken), ReplicaConcluida)
            : Failure(RouteIds.InvalidId);
}
