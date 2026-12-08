using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Eventos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Integracoes;

/// <summary>Query de GET /api/v1/integracoes/importacoes, como veio (<see cref="Search"/>: a busca única do cabeçalho).</summary>
public sealed record ImportListQuery(string? Page = null, string? PageSize = null, string? FlowType = null, string? SourceSystem = null,
    string? ExternalId = null, string? Status = null, string? DataInicio = null, string? DataFim = null, string? Search = null);

/// <summary>Query de GET /api/v1/integracoes/escopo-contratado/itens, como veio.</summary>
public sealed record EscopoItemQuery(string? Page = null, string? PageSize = null, string? ImportId = null, string? ClienteId = null,
    string? ProjetoId = null, string? ContratoId = null, string? ModeloAtivoId = null, string? Status = null,
    string? Search = null);

/// <summary>
/// Consultas da integração (IntegracaoEscopoService do Node): importações da BU ativa, detalhe, diagnóstico (indicadores e alertas de ativos
/// faltando, cliente/localidade não resolvidos e projeto fora do acesso do solicitante restrito) e itens do escopo contratado. Desde o Node de 30/11:
/// página e tamanho pelo <see cref="IntegracaoPagination"/> e o escopo por projeto do usuário — acesso restrito sem projeto liberado = listas vazias
/// (sem consultar); com projetos, só as importações sem item de projeto fora dos liberados e os itens de projeto liberado (ou sem projeto, de
/// importação visível); detalhe e diagnóstico de importação com item de projeto não liberado = 403 (<see cref="AssertImportVisibleAsync"/>).
/// <para>
/// AJ-API-02 (bloco B09): a lista de importações, os itens do escopo, o detalhe, o diagnóstico e o reparo seguem o Projeto ativo (com "Todos os
/// Projetos", a abrangência, como antes) — com Projeto ativo, só as importações com item dele (e nenhum de outro Projeto) e só os itens dele.
/// </para>
/// </summary>
public sealed class IntegracaoQueryService(IIntegracaoRepository repository, ICurrentBusinessUnit currentBusinessUnit, ICurrentOperationalScope currentScope)
{
    /// <summary>GET /importacoes.</summary>
    public async Task<Result<IntegracaoPageDto<ImportListItemDto>>> ListImportsAsync(ImportListQuery query, CancellationToken cancellationToken = default)
    {
        var (page, pageSize, offset) = IntegracaoPagination.Resolve(query.Page, query.PageSize);
        var allowed = currentScope.ProjetosDoContexto();
        if (allowed is { Count: 0 }) return new IntegracaoPageDto<ImportListItemDto>([], 0, page, pageSize);
        var filter = new ImportListFilter(Truthy(query.FlowType), Truthy(query.SourceSystem), Truthy(query.ExternalId), Truthy(query.Status),
            string.IsNullOrEmpty(query.DataInicio) ? null : DomainEventQueryService.ParseDateTime(query.DataInicio),
            string.IsNullOrEmpty(query.DataFim) ? null : DomainEventQueryService.ParseDateTime(query.DataFim + " 23:59:59"),
            offset, pageSize, allowed, currentScope.ProjetoAtivo()) { Search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim() };
        var (total, data) = await repository.ListImportsAsync(filter, cancellationToken);
        return new IntegracaoPageDto<ImportListItemDto>(data, total, page, pageSize);
    }

    /// <summary>GET /importacoes/:id (o controller já recusou o id que não é número): 404 e depois o escopo por projeto (403).</summary>
    public async Task<Result<ImportDetailDto>> GetImportAsync(int importId, CancellationToken cancellationToken = default)
    {
        if (await repository.GetImportAsync(importId, cancellationToken) is not { } record) return Error.NotFound(IntegracaoMessages.ImportacaoNaoEncontrada);
        if (await AssertImportVisibleAsync(importId, cancellationToken) is { } denied) return denied;
        return record;
    }

    /// <summary>
    /// <c>assertImportVisible</c> do Node (30/11): acesso à BU inteira passa; restrito sem projeto liberado, ou com item da importação (não excluído) de
    /// projeto não liberado = 403 "Acesso não autorizado a esta importação." (itens sem projeto não restringem). Usado também pelo reparo. Bloco B09
    /// (AJ-API-02): com Projeto ativo, o liberado é só ele.
    /// </summary>
    public async Task<Error?> AssertImportVisibleAsync(int importId, CancellationToken cancellationToken = default)
    {
        var allowed = currentScope.ProjetosDoContexto();
        if (allowed is null) return null;
        if (allowed.Count == 0 || await repository.ImportHasItemOutsideProjectsAsync(importId, allowed, cancellationToken))
            return Error.Forbidden(IntegracaoMessages.ImportacaoSemAcesso);
        return null;
    }

    /// <summary>
    /// GET /importacoes/:id/diagnostico: importação (404), escopo por projeto (403), itens com as contagens, indicadores e alertas na ordem do Node
    /// (ativos faltando nos itens que não são ERRO, cliente nulo, localidade nula e — se o solicitante tem acesso restrito na BU — projetos da importação
    /// fora da lista dele).
    /// </summary>
    public async Task<Result<DiagnosticoDto>> GetDiagnosticoAsync(int importId, CancellationToken cancellationToken = default)
    {
        var record = await repository.GetDiagnosticoImportAsync(importId, cancellationToken);
        if (record is null) return Error.NotFound(IntegracaoMessages.ImportacaoNaoEncontrada);
        if (await AssertImportVisibleAsync(importId, cancellationToken) is { } denied) return denied;
        var itens = await repository.ListDiagnosticoItensAsync(importId, cancellationToken);

        var semAtivos = itens.Where(i => i.Status != Integracao.Erro && i.AtivosCount < i.QuantidadeContratada).ToList();
        // AJ-API-01: a loja (Cliente) de cada item; a Localidade saiu (o alerta LOCALIDADE_NAO_RESOLVIDA e o indicador também).
        var semCliente = itens.Where(i => i.ClienteId is null or 0).ToList();
        var alertas = new JsonArray();
        foreach (var i in semAtivos)
            alertas.Add(new JsonObject
            {
                ["tipo"] = "ATIVOS_FALTANDO", ["itemId"] = i.Id, ["externalItemId"] = i.ExternalItemId,
                ["detalhe"] = $"Contratado: {i.QuantidadeContratada}, Criados: {i.AtivosCount}",
            });
        foreach (var i in semCliente)
            alertas.Add(new JsonObject { ["tipo"] = "CLIENTE_NAO_RESOLVIDO", ["itemId"] = i.Id, ["externalItemId"] = i.ExternalItemId, ["detalhe"] = "cliente_id é nulo" });

        if (record.RequestedBy is { } requestedBy and not 0 && currentBusinessUnit.Id is { } bu)
        {
            var allowed = await repository.ListRestrictedProjectIdsAsync(requestedBy, bu, cancellationToken);
            if (allowed.Count > 0)
                foreach (var projetoId in itens.Where(i => i.ProjetoId is not null and not 0).Select(i => i.ProjetoId!.Value).Distinct())
                    if (!allowed.Contains(projetoId))
                        alertas.Add(new JsonObject
                        {
                            ["tipo"] = "PROJETO_INACESSIVEL_AO_SOLICITANTE",
                            ["projetoId"] = projetoId,
                            ["detalhe"] = $"Projeto ID {projetoId} não está na lista de acesso do usuário solicitante (PROJECT_RESTRICTED). Os dados desta importação não aparecem nas telas de Base Instalada, Vínculos de Clientes e Contratos para este usuário. Use o endpoint de reparo para conceder acesso.",
                        });
        }

        var kpis = new DiagnosticoKpisDto(itens.Sum(i => i.AtivosCount), itens.Sum(i => i.CiclosCount), semAtivos.Count, semCliente.Count,
            itens.Sum(i => i.CiclosSemCliente));
        return new DiagnosticoDto(record, kpis, alertas, itens);
    }

    /// <summary>GET /escopo-contratado/itens.</summary>
    public async Task<Result<IntegracaoPageDto<EscopoItemListDto>>> ListEscopoItensAsync(EscopoItemQuery query, CancellationToken cancellationToken = default)
    {
        var (page, pageSize, offset) = IntegracaoPagination.Resolve(query.Page, query.PageSize);
        var allowed = currentScope.ProjetosDoContexto();
        if (allowed is { Count: 0 }) return new IntegracaoPageDto<EscopoItemListDto>([], 0, page, pageSize);
        var importFilter = NumberFilter.Parse(query.ImportId);
        var cliente = NumberFilter.Parse(query.ClienteId);
        var projeto = NumberFilter.Parse(query.ProjetoId);
        var contrato = NumberFilter.Parse(query.ContratoId);
        var modelo = NumberFilter.Parse(query.ModeloAtivoId);
        var filter = new EscopoItemFilter(importFilter?.Value, cliente?.Value, projeto?.Value, contrato?.Value, modelo?.Value,
            importFilter is not null, cliente is not null, projeto is not null, contrato is not null, modelo is not null,
            Truthy(query.Status), Truthy(query.Search), offset, pageSize, allowed, currentScope.ProjetoAtivo());
        var (total, data) = await repository.ListEscopoItensAsync(filter, cancellationToken);
        return new IntegracaoPageDto<EscopoItemListDto>(data, total, page, pageSize);
    }

    private static string? Truthy(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
