using Microsoft.AspNetCore.Mvc;
using Techub.BaseInstalada.Application.Ativos;
using Techub.BaseInstalada.Application.Cadastros;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Application.Contratos;
using Techub.BaseInstalada.Application.Filiais;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Application.Projetos;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Autocomplete dos formulários (LookupController do Node): <c>GET /api/v1/lookups/&lt;recurso&gt;?search=&amp;pageSize=</c>,
/// resposta <c>[{ id, label, meta }]</c>. Cada lookup mantém EXATAMENTE a permissão que o Node exige hoje (decisão do
/// usuário, mesmo onde ela é incoerente: fabricantes/tecnologias/tipos-ativo pedem <c>ativos:read</c>; areas/cargos/
/// departamentos só autenticação). A consulta fica no módulo dono do dado; aqui só a rota. Filtros numéricos com
/// <c>Number(...)</c> (inválido ou 0 = sem filtro), como lá.
/// </summary>
[Route("api/v1/lookups")]
public sealed class LookupsController : ApiControllerBase
{
    /// <summary>Clientes ATIVO da BU (busca em razão social, nome fantasia, CNPJ e código de terceiros), até 50.</summary>
    [HttpGet("clientes")]
    [RequirePermission("clientes", PermissionAction.Read)]
    [ErrorFallback("Erro no lookup de clientes.")]
    public async Task<IActionResult> Clientes([FromQuery] string? search, [FromQuery] string? pageSize,
        [FromServices] ClienteService clientes, CancellationToken cancellationToken) =>
        Success(await clientes.LookupAsync(search, pageSize, cancellationToken), "Lookup clientes.");

    /// <summary>Projetos ATIVO da BU (escopo PROJECT_RESTRICTED; filtro opcional por cliente), por código.</summary>
    [HttpGet("projetos")]
    [RequirePermission("projetos", PermissionAction.Read)]
    [ErrorFallback("Erro no lookup de projetos.")]
    public async Task<IActionResult> Projetos([FromQuery] string? search, [FromQuery] string? pageSize,
        [FromQuery(Name = "cliente_id")] string? clienteId, [FromServices] ProjetoService projetos, CancellationToken cancellationToken)
    {
        var result = await projetos.LookupAsync(search, pageSize, NodeCompat.ToNumber(clienteId), cancellationToken);
        return Success(result.Items, result.SemAcesso ? "Lookup projetos — sem acesso." : "Lookup projetos.");
    }

    /// <summary>Contratos ATIVO da BU (projeto opcional; cliente só sem projeto), por número.</summary>
    [HttpGet("contratos")]
    [RequirePermission("contratos", PermissionAction.Read)]
    [ErrorFallback("Erro no lookup de contratos.")]
    public async Task<IActionResult> Contratos([FromQuery] string? search, [FromQuery] string? pageSize,
        [FromQuery(Name = "projeto_id")] string? projetoId, [FromQuery(Name = "cliente_id")] string? clienteId,
        [FromQuery] string? tipo, [FromQuery(Name = "contrato_pai_id")] string? contratoPaiId,
        [FromServices] ContratoService contratos, CancellationToken cancellationToken) =>
        // Bloco B11 (ABI-13): `tipo=CONTRATO` (o Contrato do ciclo) e `contrato_pai_id` (os Aditivos do Contrato escolhido).
        Success(await contratos.LookupAsync(search, pageSize, NodeCompat.ToNumber(projetoId), NodeCompat.ToNumber(clienteId), cancellationToken,
            tipo, NodeCompat.ToNumber(contratoPaiId)), "Lookup contratos.");

    /// <summary>Modelos de ativo ATIVO da BU (filtros por fabricante, tecnologia e tipo), por nome.</summary>
    [HttpGet("modelos-ativo")]
    [RequirePermission("modelos_ativo", PermissionAction.Read)]
    [ErrorFallback("Erro no lookup de modelos.")]
    public async Task<IActionResult> ModelosAtivo([FromQuery] string? search, [FromQuery] string? pageSize,
        [FromQuery(Name = "fabricante_id")] string? fabricanteId, [FromQuery(Name = "tecnologia_id")] string? tecnologiaId,
        [FromQuery(Name = "tipo_ativo_id")] string? tipoAtivoId, [FromServices] CadastrosAuxService cadastros, CancellationToken cancellationToken) =>
        Success(await cadastros.LookupModelosAsync(search, pageSize, NodeCompat.ToNumber(fabricanteId), NodeCompat.ToNumber(tecnologiaId),
            NodeCompat.ToNumber(tipoAtivoId), cancellationToken), "Lookup modelos de ativo.");

    /// <summary>Fabricantes ATIVO da BU. Permissão <c>ativos:read</c>, como no Node (ADR-014).</summary>
    [HttpGet("fabricantes")]
    [RequirePermission("ativos", PermissionAction.Read)]
    [ErrorFallback("Erro no lookup de fabricantes.")]
    public async Task<IActionResult> Fabricantes([FromQuery] string? search, [FromQuery] string? pageSize,
        [FromServices] CadastrosAuxService cadastros, CancellationToken cancellationToken) =>
        Success(await cadastros.LookupAsync(CadastroTipo.Fabricantes, search, pageSize, cancellationToken), "Lookup fabricantes.");

    /// <summary>Tecnologias ATIVO da BU. Permissão <c>ativos:read</c>, como no Node (ADR-014).</summary>
    [HttpGet("tecnologias")]
    [RequirePermission("ativos", PermissionAction.Read)]
    [ErrorFallback("Erro no lookup de tecnologias.")]
    public async Task<IActionResult> Tecnologias([FromQuery] string? search, [FromQuery] string? pageSize,
        [FromServices] CadastrosAuxService cadastros, CancellationToken cancellationToken) =>
        Success(await cadastros.LookupAsync(CadastroTipo.Tecnologias, search, pageSize, cancellationToken), "Lookup tecnologias.");

    /// <summary>Tipos de ativo ATIVO da BU. Permissão <c>ativos:read</c>, como no Node (ADR-014).</summary>
    [HttpGet("tipos-ativo")]
    [RequirePermission("ativos", PermissionAction.Read)]
    [ErrorFallback("Erro no lookup de tipos de ativo.")]
    public async Task<IActionResult> TiposAtivo([FromQuery] string? search, [FromQuery] string? pageSize,
        [FromServices] CadastrosAuxService cadastros, CancellationToken cancellationToken) =>
        Success(await cadastros.LookupAsync(CadastroTipo.TiposAtivo, search, pageSize, cancellationToken), "Lookup tipos de ativo.");

    /// <summary>Ativos da BU na situação pedida (padrão ATIVO), busca em descrição, séries, patrimônio, códigos e part number.</summary>
    [HttpGet("ativos")]
    [RequirePermission("ativos", PermissionAction.Read)]
    [ErrorFallback("Erro no lookup de ativos.")]
    public async Task<IActionResult> Ativos([FromQuery] string? search, [FromQuery] string? pageSize, [FromQuery] string? status,
        [FromServices] AtivoService ativos, CancellationToken cancellationToken) =>
        Success(await ativos.LookupAsync(search, pageSize, status, cancellationToken), "Lookup ativos.");

    /// <summary>
    /// Lojas do formulário do ciclo (bloco B08 — AJ-BI-01; o lookup de Localidades saiu): Clientes Ativos com Vínculo de Cliente vigente na data
    /// (<c>data</c>, padrão hoje) no Projeto (<c>projeto_id</c>, obrigatório), sem Contrato ou com o Contrato (<c>contrato_id</c>); busca pelo Código
    /// de Terceiros, Nome Fantasia ou cidade. Com <c>id</c>, só essa loja (o valor já gravado no ciclo). Permissão do ciclo (<c>base_instalada</c>).
    /// </summary>
    [HttpGet("lojas-ciclo")]
    [RequirePermission("base_instalada", PermissionAction.Read)]
    [ErrorFallback("Erro no lookup de lojas.")]
    public async Task<IActionResult> LojasCiclo([FromQuery(Name = "projeto_id")] string? projetoId, [FromQuery(Name = "contrato_id")] string? contratoId,
        [FromQuery] string? data, [FromQuery] string? search, [FromQuery] string? pageSize, [FromQuery] string? id,
        [FromServices] CicloQueryService ciclos, CancellationToken cancellationToken) =>
        Success(await ciclos.LookupLojasAsync(NodeCompat.ToNumber(projetoId), NodeCompat.ToNumber(contratoId), data, search, pageSize,
            NodeCompat.ToNumber(id), cancellationToken), "Lookup lojas.");

    /// <summary>Filiais ATIVO da BU, rótulo "CÓDIGO — Nome (Cidade/UF)", por código.</summary>
    [HttpGet("filiais")]
    [RequirePermission("filiais", PermissionAction.Read)]
    [ErrorFallback("Erro no lookup de filiais.")]
    public async Task<IActionResult> Filiais([FromQuery] string? search, [FromQuery] string? pageSize,
        [FromServices] FilialService filiais, CancellationToken cancellationToken) =>
        Success(await filiais.LookupAsync(search, pageSize, cancellationToken), "Lookup filiais.");

    /// <summary>
    /// Ciclos com situação ATIVO que podem ser substituídos (troca técnica): escopo por projeto, filtros por projeto, cliente e
    /// ativo, por código decrescente.
    /// </summary>
    [HttpGet("ciclos-substituiveis")]
    [RequirePermission("base_instalada", PermissionAction.Read)]
    [ErrorFallback("Erro no lookup de ciclos substituíveis.")]
    public async Task<IActionResult> CiclosSubstituiveis([FromQuery] string? search, [FromQuery] string? pageSize,
        [FromQuery(Name = "projeto_id")] string? projetoId, [FromQuery(Name = "cliente_id")] string? clienteId,
        [FromQuery(Name = "ativo_id")] string? ativoId, [FromServices] CicloQueryService ciclos, CancellationToken cancellationToken)
    {
        var result = await ciclos.LookupSubstituiveisAsync(search, pageSize, NodeCompat.ToNumber(projetoId), NodeCompat.ToNumber(clienteId),
            NodeCompat.ToNumber(ativoId), cancellationToken);
        return Success(result.Items, result.SemAcesso ? "Lookup ciclos substituíveis — sem acesso." : "Lookup ciclos substituíveis.");
    }

    // Listas estáticas controladas: só autenticação, sem BU ativa (ADR-014). Sem try/catch no Node (não há o que falhar).

    /// <summary>GET /api/v1/lookups/areas — <c>[{ id, label, meta: {} }]</c>.</summary>
    [HttpGet("areas")]
    [AnyAuthenticatedUser]
    public IActionResult Areas() => Success(StaticLookups.Items(StaticLookups.Areas), "Lookup áreas.");

    /// <summary>GET /api/v1/lookups/cargos.</summary>
    [HttpGet("cargos")]
    [AnyAuthenticatedUser]
    public IActionResult Cargos() => Success(StaticLookups.Items(StaticLookups.Cargos), "Lookup cargos.");

    /// <summary>GET /api/v1/lookups/departamentos.</summary>
    [HttpGet("departamentos")]
    [AnyAuthenticatedUser]
    public IActionResult Departamentos() => Success(StaticLookups.Items(StaticLookups.Departamentos), "Lookup departamentos.");
}
