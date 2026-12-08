using System.Globalization;
using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Comum;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Ciclos;

/// <summary>
/// Leituras da Base Instalada (BaseInstaladaService do Node): listagem de ciclos, ciclos agrupados por ativo, projetos com
/// equipamentos, visão do projeto, detalhe, histórico paginado e timeline, e o lookup de ciclos substituíveis. Escopo por
/// projeto (PROJECT_RESTRICTED) como cada método do Node: listagens filtram (ciclo sem projeto continua visível) e o registro
/// de projeto não permitido responde 403.
/// <para>
/// AJ-BI-02 (bloco B09): a lista e a consulta de ciclos, a visão por Projeto e as opções seguem o Projeto ativo (CTX-03, modo
/// <see cref="ProjetoContextoModo.ProjetoAtivo"/>). Com Projeto ativo, as listas trazem só os ciclos dele (o ciclo sem Projeto não é do Projeto ativo e
/// não aparece; o filtro de outro Projeto devolve a lista vazia) e, no agrupado por ativo, só os ciclos dele de cada ativo; com "Todos os Projetos",
/// a abrangência, como antes (o ciclo sem Projeto continua visível). Ciclo (ou visão) de Projeto fora do contexto: 403 <c>projeto-fora-do-contexto</c>,
/// com a negação na trilha.
/// </para>
/// </summary>
public sealed class CicloQueryService(
    ICicloRepository repository,
    ICurrentBusinessUnit currentBusinessUnit,
    ICurrentOperationalScope currentScope,
    IClock clock,
    ProjetoContextoGuard projetoContexto)
{
    /// <summary>ALLOWED_SORT do Node (padrão <c>ciclo_codigo</c>).</summary>
    public static readonly IReadOnlyList<string> SortableFields =
        ["ciclo_codigo", "status", "situacao", "data_inicio", "data_fim", "created_at", "ativo_id", "cliente_id", "projeto_id", "contrato_id"];

    private static readonly CompareInfo Collation = CultureInfo.InvariantCulture.CompareInfo;
    private const CompareOptions IgnoreCaseAndAccents = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    /// <summary>Hoje, em São Paulo.</summary>
    private DateTime Today => clock.Now.Date;

    private int BusinessUnitId => currentBusinessUnit.Id
        ?? throw new InvalidOperationException("Business Unit ativa não definida: a rota precisa de [RequirePermission].");

    // ── Listagens ────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// GET /api/v1/base-instalada (listCiclos). Bloco B11 (ABI-10): cada linha traz <c>pendencias_oe</c> (os pontos do painel "Conferência para o OE");
    /// com <c>pendencia_oe=1</c>, só os ciclos com pendência — e a lista segue a abrangência do usuário, não o Projeto ativo (exceção da CTX-03): o
    /// filtro de Projeto é o enviado pela tela (que começa no Projeto ativo e pode ser trocado ou limpo).
    /// </summary>
    public async Task<PagedResult<CicloListItemDto>> ListAsync(CicloListQuery query, CancellationToken cancellationToken = default)
    {
        var page = Paging.ResolvePage(query.Page);
        var pageSize = Paging.ResolvePageSize(query.PageSize);
        if (currentScope.HasNoProjectAccess() || (!query.PendenciaOe && OutroProjeto(query))) return new PagedResult<CicloListItemDto>([], 0, page, pageSize);
        var (items, total) = await repository.ListAsync(Filter(query, page, pageSize), cancellationToken);
        return new PagedResult<CicloListItemDto>(items, total, page, pageSize);
    }

    /// <summary>
    /// GET /api/v1/base-instalada/:id/conferencia-oe (bloco B11, ABI-10): os pontos do painel, com a abrangência do usuário (não o Projeto ativo): o
    /// ciclo de Projeto fora da abrangência = 403 <c>projeto-fora-do-contexto</c> com a negação na trilha.
    /// </summary>
    public async Task<Result<CicloConferenciaOeDto>> GetConferenciaOeAsync(int id, CancellationToken cancellationToken = default)
    {
        var hoje = Today;
        var dados = await repository.FindConferenciaAsync(id, BusinessUnitId, hoje, cancellationToken);
        if (dados is null) return Error.NotFound(CicloMessages.NotFound);
        if (dados.ProjetoId is { } projetoId
            && await projetoContexto.VerificarAsync(projetoId, ProjetoContextoModo.Abrangencia, "base_instalada_ciclos", cancellationToken: cancellationToken)
                is { } negado)
            return negado;
        return new CicloConferenciaOeDto(dados.CicloId, dados.CicloCodigo, dados.Status, dados.ProjetoId, dados.ProjetoCodigo,
            CicloConferenciaOe.Avaliar(dados, hoje));
    }

    /// <summary>
    /// GET /api/v1/base-instalada/ciclos-por-ativo (listCiclosPorAtivo): página de ativos (por id) com os ciclos do filtro; de cada
    /// ativo vêm TODOS os ciclos não excluídos da BU (sem o filtro nem o escopo, como no Node), o status e o projeto atuais (ciclo
    /// ATIVO, ou o mais recente). Com Projeto ativo (AJ-BI-02), de cada ativo vêm só os ciclos do Projeto ativo.
    /// </summary>
    public async Task<PagedResult<CiclosPorAtivoDto>> ListPorAtivoAsync(CicloListQuery query, CancellationToken cancellationToken = default)
    {
        var page = Paging.ResolvePage(query.Page);
        var pageSize = Paging.ResolvePageSize(query.PageSize);
        if (currentScope.HasNoProjectAccess() || OutroProjeto(query)) return new PagedResult<CiclosPorAtivoDto>([], 0, page, pageSize);

        var (ativoIds, total) = await repository.PageAtivoIdsAsync(Filter(query with { Sort = null }, page, pageSize), cancellationToken);
        if (ativoIds.Count == 0) return new PagedResult<CiclosPorAtivoDto>([], total, page, pageSize);

        var ativos = (await repository.ListAtivosDoGrupoAsync(ativoIds, cancellationToken)).ToDictionary(a => a.Id);
        var ciclos = (await repository.ListCiclosDosAtivosAsync(ativoIds, BusinessUnitId, currentScope.ProjetoAtivo(), cancellationToken))
            .GroupBy(c => c.AtivoId).ToDictionary(g => g.Key, g => (IReadOnlyList<CicloDoAtivoDto>)g.ToList());

        var data = ativoIds.Select(id =>
        {
            var ativo = ativos.GetValueOrDefault(id);
            var doAtivo = ciclos.GetValueOrDefault(id) ?? [];
            // O ciclo atual do ativo: o vigente (ABI-07) ou, sem ele, o não encerrado (Em movimentação, devolução) — senão o mais recente.
            var ativoAtual = doAtivo.FirstOrDefault(c => CicloStatus.Vigentes.Contains(c.Status)) ?? doAtivo.FirstOrDefault(c => c.Situacao == CicloSituacao.Ativo);
            var referencia = ativoAtual ?? doAtivo.FirstOrDefault();
            return new CiclosPorAtivoDto(id, ativo?.Descricao ?? string.Empty, ativo?.NumeroSerie, ativo?.NumeroSerieLogico, ativo?.Patrimonio,
                ativo?.Status ?? string.Empty, ativo?.TipoAtivo, ativo?.Fabricante, ativo?.Modelo, doAtivo.Count,
                ativoAtual?.Status ?? doAtivo.FirstOrDefault()?.Status ?? "—",
                referencia?.ProjetoId, referencia?.CodigoProjeto, referencia?.ProjetoNome, doAtivo);
        }).ToList();
        return new PagedResult<CiclosPorAtivoDto>(data, total, page, pageSize);
    }

    /// <summary>
    /// GET /api/v1/base-instalada/projetos-ativos (listProjetosComAtivos): projetos da BU com ciclos não encerrados, contagem por
    /// status, CNPJs (sem repetição, em ordem) e razões sociais (" | ") dos clientes com vínculo ativo, por nome do projeto. Com Projeto ativo
    /// (AJ-BI-02), só ele.
    /// </summary>
    public async Task<IReadOnlyList<ProjetoComAtivosDto>> ListProjetosComAtivosAsync(CancellationToken cancellationToken = default)
    {
        if (currentScope.HasNoProjectAccess()) return [];
        var projetos = await repository.ListProjetosComAtivosAsync(BusinessUnitId, currentScope.ProjetosDoContexto(), cancellationToken);
        if (projetos.Count == 0) return [];
        var clientes = (await repository.ListProjetoClientesAsync(projetos.Select(p => p.Id).ToList(), BusinessUnitId, cancellationToken))
            .GroupBy(c => c.ProjetoId).ToDictionary(g => g.Key, g => g.ToList());

        return projetos.Select(p =>
        {
            var doProjeto = clientes.GetValueOrDefault(p.Id) ?? [];
            // GROUP_CONCAT(DISTINCT ... ORDER BY ...) com a collation insensível a caixa e acento.
            var cnpjs = Distinct(doProjeto.Select(c => c.Cnpj)).Where(c => c.Length > 0).ToList();
            var nomes = Distinct(doProjeto.Select(c => c.RazaoSocial)).ToList();
            return new ProjetoComAtivosDto(p.Id, p.CodigoProjeto, p.NomeProjeto, p.ProjetoStatus, cnpjs,
                nomes.Count > 0 && string.Join(" | ", nomes) is { Length: > 0 } texto ? texto : null,
                new ProjetoContagemDto(p.Pendente, p.EmImplantacao, p.Ativo, p.EmProcessoDevolucao, p.Total));
        }).ToList();
    }

    /// <summary>GET /api/v1/base-instalada/projetos/:projectId/overview (getProjectOverview).</summary>
    public async Task<Result<ProjectOverviewDto>> GetProjectOverviewAsync(int projetoId, CancellationToken cancellationToken = default)
    {
        var projeto = await repository.FindProjetoAsync(projetoId, BusinessUnitId, cancellationToken);
        if (projeto is null) return Error.NotFound(CicloMessages.ProjetoNaoEncontrado);
        if (await projetoContexto.VerificarProjetoAtivoAsync(projetoId, "projetos", cancellationToken) is { } negado) return negado;

        var (stats, clientes, contratos) = await repository.GetProjetoOverviewCountsAsync(projetoId, cancellationToken);
        return new ProjectOverviewDto(
            new ProjectOverviewProjetoDto(projeto.Id, projeto.CodigoProjeto, projeto.NomeProjeto, projeto.Status, projeto.Segmento, projeto.DataInicio,
                projeto.DataFim, projeto.BusinessUnitId),
            new ProjectOverviewSummaryDto(stats.TotalAtivos, stats.TotalCiclos, stats.CiclosAtivos, stats.Pendentes, stats.EmImplantacao,
                stats.EmDevolucao, stats.Devolvidos, stats.SemMonitoramento, clientes, contratos));
    }

    // ── Detalhe, histórico e timeline ────────────────────────────────────────────────────────────────────────────────

    /// <summary>GET /api/v1/base-instalada/:id (getCicloById + attachVersion): os 20 registros mais recentes da trilha.</summary>
    public async Task<Result<CicloDetailDto>> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var ciclo = await repository.GetDetailAsync(id, BusinessUnitId, cancellationToken);
        if (ciclo is null) return Error.NotFound(CicloMessages.NotFound);
        if (await ForaDoContextoAsync(ciclo.ProjetoId, cancellationToken) is { } negado) return negado;

        var historico = (await repository.ListAuditAsync(id, ascending: false, 0, 20, cancellationToken)).Select(ToItem).ToList();
        var derivados = await repository.ListDerivadosAsync(id, BusinessUnitId, cancellationToken);
        return ciclo with
        {
            Historico = historico,
            Version = await repository.GetVersionAsync(id, cancellationToken),
            CiclosDerivados = derivados,
            TrocaEndereco = await TrocaEnderecoAsync(ciclo, derivados, cancellationToken),
        };
    }

    /// <summary>
    /// Bloco B12 (ABI-08): a Troca de Endereço em andamento — na origem Em movimentação (com o destino, se ele já foi efetivado e o aviso "Troca de
    /// Endereço: destino ativo — encerre o ciclo de origem" quando o destino está Ativo) e no destino cuja origem continua Em movimentação.
    /// </summary>
    private async Task<TrocaEnderecoAndamentoDto?> TrocaEnderecoAsync(CicloDetailDto ciclo, IReadOnlyList<CicloDerivadoDto> derivados,
        CancellationToken cancellationToken)
    {
        if (ciclo.Status == CicloStatus.EmMovimentacao)
        {
            var destino = derivados.LastOrDefault(d => d.MotivoMovimentacao == CicloMotivoMovimentacao.TrocaEndereco && d.Status != CicloStatus.Cancelado);
            var efetivada = destino is not null && (destino.Status is not (CicloStatus.Pendente or CicloStatus.EmImplantacao)
                                                    || await repository.TemOperacaoPosteriorAsync(destino.Id, cancellationToken));
            return new TrocaEnderecoAndamentoDto("ORIGEM", ciclo.Id, ciclo.CicloCodigo, ciclo.Status, destino?.Id, destino?.CicloCodigo, destino?.Status,
                efetivada, destino?.Status == CicloStatus.Ativo ? CicloMessages.AvisoDestinoAtivo : null);
        }
        if (ciclo.MotivoMovimentacao != CicloMotivoMovimentacao.TrocaEndereco || ciclo.CicloOrigemId is not { } origem || ciclo.Status == CicloStatus.Cancelado
            || await repository.FindStatusAsync(origem, cancellationToken) is not CicloStatus.EmMovimentacao)
            return null;
        var destinoEfetivado = ciclo.Status is not (CicloStatus.Pendente or CicloStatus.EmImplantacao)
                               || await repository.TemOperacaoPosteriorAsync(ciclo.Id, cancellationToken);
        return new TrocaEnderecoAndamentoDto("DESTINO", origem, ciclo.CicloOrigemCodigo ?? string.Empty, CicloStatus.EmMovimentacao, ciclo.Id, ciclo.CicloCodigo,
            ciclo.Status, destinoEfetivado, null);
    }

    /// <summary>GET /api/v1/base-instalada/:id/historico (getHistorico): a trilha do ciclo paginada (até 100), mais recente primeiro.</summary>
    public async Task<Result<CicloHistoricoPageDto>> GetHistoricoAsync(int id, int? page, int? pageSize, bool ascending,
        CancellationToken cancellationToken = default)
    {
        var ciclo = await repository.FindResumoAsync(id, BusinessUnitId, cancellationToken);
        if (ciclo is null) return Error.NotFound(CicloMessages.NotFound);
        if (await ForaDoContextoAsync(ciclo.ProjetoId, cancellationToken) is { } negado) return negado;

        var resolvedPage = Paging.ResolvePage(page);
        var resolvedSize = Paging.ResolvePageSize(pageSize);
        var total = await repository.CountAuditAsync(id, cancellationToken);
        var rows = await repository.ListAuditAsync(id, ascending, Paging.Offset(resolvedPage, resolvedSize), resolvedSize, cancellationToken);
        return new CicloHistoricoPageDto(rows.Select(ToItem).ToList(), total, resolvedPage, resolvedSize, id, ciclo.CicloCodigo);
    }

    /// <summary>GET /api/v1/base-instalada/:id/timeline (getTimeline).</summary>
    public async Task<Result<JsonObject>> GetTimelineAsync(int id, CancellationToken cancellationToken = default)
    {
        var ciclo = await repository.FindResumoAsync(id, BusinessUnitId, cancellationToken);
        if (ciclo is null) return Error.NotFound(CicloMessages.NotFound);
        if (await ForaDoContextoAsync(ciclo.ProjetoId, cancellationToken) is { } negado) return negado;

        var logs = (await repository.ListTimelineAuditAsync(id, CicloTimeline.Actions, cancellationToken))
            .Select(r => new CicloTimelineLog(r.Id, r.Action, r.CreatedAt, r.Usuario, Js.Parse(r.OldValues), Js.Parse(r.NewValues)))
            .ToList();
        return CicloTimeline.Build(ciclo, logs, clock.Now, clock.UtcOffset);
    }

    /// <summary>
    /// GET /api/v1/lookups/ciclos-substituiveis: ciclos da BU com situação ATIVO e fora de DEVOLVIDO/INATIVO/CANCELADO (escopo
    /// por projeto; ciclo sem projeto aparece), rótulo "código — ativo — SN: série — cliente", por código decrescente.
    /// </summary>
    public async Task<(IReadOnlyList<LookupItemDto<CicloSubstituivelMeta>> Items, bool SemAcesso)> LookupSubstituiveisAsync(string? search,
        string? pageSize, int? projetoId, int? clienteId, int? ativoId, CancellationToken cancellationToken = default)
    {
        if (currentScope.HasNoProjectAccess()) return ([], true);
        var items = await repository.LookupSubstituiveisAsync(new CicloSubstituivelFilter(BusinessUnitId, currentScope.ProjetosDoContexto(),
            LookupParams.ResolveSearch(search), LookupParams.ResolvePageSize(pageSize), NonZero(projetoId), NonZero(clienteId), NonZero(ativoId)),
            cancellationToken);
        return (items, false);
    }

    /// <summary>
    /// GET /api/v1/lookups/lojas-ciclo (AJ-BI-01): as lojas para o formulário do ciclo — só os Clientes Ativos com Vínculo de Cliente vigente na data
    /// (padrão: hoje) no Projeto escolhido, sem Contrato ou com o Contrato escolhido; busca pelo Código de Terceiros, Nome Fantasia ou cidade; rótulo
    /// "Código de Terceiros — Nome Fantasia — cidade". Sem Projeto (ou fora dos permitidos), nada. Com <paramref name="id"/>, só essa loja (a já
    /// gravada no ciclo, para o formulário mostrar o valor atual), sem os filtros.
    /// </summary>
    public async Task<IReadOnlyList<LookupItemDto<LojaCicloMeta>>> LookupLojasAsync(int? projetoId, int? contratoId, string? data, string? search,
        string? pageSize, int? id, CancellationToken cancellationToken = default)
    {
        if (NonZero(id) is { } lojaId)
            return await repository.ListLojasParaCicloAsync(new LojaCicloFilter(BusinessUnitId, null, null, Today, null, 1, lojaId), cancellationToken);
        if (NonZero(projetoId) is not { } projeto || !currentScope.ProjetoNoContexto(projeto, ProjetoContextoModo.ProjetoAtivo)) return [];
        var dia =string.IsNullOrWhiteSpace(data) ? Today : CicloValues.ToDateColumn(data) ?? Today;
        return await repository.ListLojasParaCicloAsync(new LojaCicloFilter(BusinessUnitId, projeto, NonZero(contratoId), dia,
            LookupParams.ResolveSearch(search), LookupParams.ResolvePageSize(pageSize), null), cancellationToken);
    }

    // ── Apoio ────────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Filtro das listas. Com Projeto ativo (AJ-BI-02), o Projeto do filtro é ele — só os ciclos dele, sem os ciclos sem Projeto que a abrangência
    /// deixa ver (o filtro de outro Projeto já devolveu a lista vazia, <see cref="OutroProjeto"/>).
    /// </summary>
    private CicloListFilter Filter(CicloListQuery query, int page, int pageSize) => new(
        BusinessUnitId,
        query.PendenciaOe ? currentScope.ProjectRestriction() : currentScope.ProjetosDoContexto(),
        NullIfEmpty(query.Search),
        NullIfEmpty(query.Status),
        NullIfEmpty(query.Situacao),
        NullIfEmpty(query.StatusOperacional),
        NonZero(query.AtivoId),
        NonZero(query.ClienteId),
        query.PendenciaOe ? NonZero(query.ProjetoId) : currentScope.ProjetoAtivo() ?? NonZero(query.ProjetoId),
        NonZero(query.ContratoId),
        NullIfEmpty(query.NumeroSerie),
        NullIfEmpty(query.Patrimonio),
        NullIfEmpty(query.CicloCodigo),
        NodeDates.ParseFilter(query.DataInicio),
        NodeDates.ParseFilter(query.DataFim),
        query.Sort is { } sort && SortableFields.Contains(sort) ? sort : "ciclo_codigo",
        Paging.Offset(page, pageSize),
        pageSize)
    {
        NfSaida = NullIfEmpty(query.NfSaida),
        NfSaidaSerie = NullIfEmpty(query.NfSaidaSerie),
        FilialId = NonZero(query.FilialId),
        ChaveAcesso = NullIfEmpty(query.ChaveAcesso),
        PendenciaOe = query.PendenciaOe,
        Hoje = Today,
    };

    /// <summary>
    /// O Projeto do ciclo (não nulo) fora do contexto (AJ-BI-02: o Projeto ativo ou, com "Todos os Projetos", a abrangência): o 403
    /// <c>projeto-fora-do-contexto</c> com a negação na trilha; nulo = no contexto.
    /// </summary>
    private Task<Error?> ForaDoContextoAsync(int? projetoId, CancellationToken cancellationToken) =>
        projetoContexto.VerificarProjetoAtivoAsync(projetoId, "base_instalada_ciclos", cancellationToken);

    /// <summary>
    /// GET /:id/alteracoes (o histórico genérico não confere o Projeto): o ciclo de Projeto fora do contexto = 403; nulo = no contexto (ou ciclo
    /// inexistente, que a rota responde como antes).
    /// </summary>
    public async Task<Error?> VerificarContextoAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id is not { } cicloId || await repository.FindResumoAsync(cicloId, BusinessUnitId, cancellationToken) is not { } ciclo) return null;
        return await ForaDoContextoAsync(ciclo.ProjetoId, cancellationToken);
    }

    /// <summary>
    /// Bloco B13 (ABI-02, aviso no ciclo): o ciclo existe na empresa ativa (senão 404 "não encontrado") e está no contexto da sessão, como o detalhe
    /// (Projeto ativo — senão 403 <c>projeto-fora-do-contexto</c> com a trilha).
    /// </summary>
    public async Task<Result> VerificarCicloAsync(int id, CancellationToken cancellationToken = default)
    {
        if (await repository.FindResumoAsync(id, BusinessUnitId, cancellationToken) is not { } ciclo) return Error.NotFound(CicloMessages.NotFound);
        return await ForaDoContextoAsync(ciclo.ProjetoId, cancellationToken) is { } negado ? negado : Result.Success();
    }

    /// <summary>Com Projeto ativo, o filtro de outro Projeto não traz nada (o Projeto fora do contexto devolve a lista vazia, sem erro).</summary>
    private bool OutroProjeto(CicloListQuery query) =>
        currentScope.ProjetoAtivo() is { } ativo && NonZero(query.ProjetoId) is { } projeto && projeto != ativo;

    private static CicloAuditItemDto ToItem(CicloAuditRow row) =>
        new(row.Id, row.Action, row.Result, row.CreatedAt, row.Usuario, Js.Parse(row.OldValues), Js.Parse(row.NewValues));

    /// <summary>Distintos e ordenados pela collation do banco (insensível a caixa e acento); nulos fora.</summary>
    private static IEnumerable<string> Distinct(IEnumerable<string?> values)
    {
        var result = new List<string>();
        foreach (var value in values.OfType<string>().OrderBy(v => v, StringComparer.Create(CultureInfo.InvariantCulture, IgnoreCaseAndAccents)))
            if (!result.Any(r => Collation.Compare(r, value, IgnoreCaseAndAccents) == 0)) result.Add(value);
        return result;
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    /// <summary>0 é falso no JavaScript (<c>if (params.x)</c>): sem filtro.</summary>
    private static int? NonZero(int? value) => value is 0 ? null : value;
}
