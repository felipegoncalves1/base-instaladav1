using System.Globalization;
using System.Text.RegularExpressions;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.EstadoDiario;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.PendenciasIntegracao;

/// <summary>
/// Pendências de integração da aplicação (bloco B15 — ABI-16): numa só tela, o que não chegou ao OE e o que a aplicação não conseguiu processar, em
/// quatro abas, cada uma com a permissão que já existe — Entregas com falha (<c>webhook_events</c>: entregas de webhook em falha ou esgotadas, inclusive
/// a falha definitiva da resposta a uma Solicitação do OE — ABI-04), Eventos com erro (<c>eventos_dominio</c>: eventos de domínio com erro ou ignorados),
/// Importações com erro (<c>integracoes</c>: itens do escopo contratado com erro) e Solicitações do OE recusadas no recebimento (<c>integracoes</c>: as
/// recusas da ABI-01, registradas em <c>integration_logs</c> pelo fluxo <c>OE_SOLICITACAO_CONCILIACAO</c>).
/// <para>
/// <b>Abrangência [proposta]:</b> as abas seguem a abrangência do usuário (não o Projeto ativo — exceção da CTX-03). O item ligado a um ciclo ou a uma
/// solicitação aparece quando o Projeto dele está na abrangência; o item sem Projeto, só para o administrador global e para quem tem "Todos os Projetos
/// da empresa". <b>Ciência:</b> observação obrigatória, com o usuário, a data e a hora; o item sai da lista padrão e continua visível pelo filtro "Com
/// ciência"; não reenvia nem apaga nada.
/// </para>
/// </summary>
public sealed partial class PendenciasIntegracaoService(
    IPendenciasIntegracaoRepository repository,
    IEstadoDiarioRepository estadoDiario,
    IntegracaoOeConfiguracaoService configuracao,
    SolicitacaoOeQueryService solicitacoes,
    ICurrentOperationalScope scope,
    ICurrentBusinessUnit empresaAtual,
    ProjetoContextoGuard projetoContexto,
    AuditService audit,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    // ── Listas ─────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>GET /api/v1/integracoes/pendencias/entregas — entregas de webhook em falha ou esgotadas (FAILED, DEAD_LETTER).</summary>
    public async Task<PendenciasListaDto<PendenciaEntregaDto>> EntregasAsync(PendenciasQuery query, CancellationToken cancellationToken = default)
    {
        var (filtro, page, pageSize) = await FiltroAsync(query, cancellationToken);
        if (filtro is null) return new([], 0, page, pageSize);
        var (itens, total) = await repository.ListEntregasAsync(filtro, cancellationToken);
        return new(itens.Select(e => new PendenciaEntregaDto(e.Id, e.EventId, e.EventType, e.CicloId, e.CicloCodigo, e.ProjetoId, e.ProjetoCodigo, e.Status,
            e.Tentativas, e.UltimoErro, e.CriadaEm, e.AtualizadaEm, e.ProximaTentativaEm, e.NumeroSolicitacao, Ciencia(e.Ciencia))).ToList(), total, page, pageSize);
    }

    /// <summary>GET /api/v1/integracoes/pendencias/eventos — eventos de domínio com erro ou ignorados (ERROR, IGNORED).</summary>
    public async Task<PendenciasListaDto<PendenciaEventoDto>> EventosAsync(PendenciasQuery query, CancellationToken cancellationToken = default)
    {
        var (filtro, page, pageSize) = await FiltroAsync(query, cancellationToken);
        if (filtro is null) return new([], 0, page, pageSize);
        var (itens, total) = await repository.ListEventosAsync(filtro, cancellationToken);
        return new(itens.Select(e => new PendenciaEventoDto(e.Id, e.EventId, e.EventType, e.AggregateType, e.AggregateId, e.CicloId, e.CicloCodigo, e.ProjetoId,
            e.ProjetoCodigo, e.Status, e.Mensagem, e.OcorridoEm, Ciencia(e.Ciencia))).ToList(), total, page, pageSize);
    }

    /// <summary>GET /api/v1/integracoes/pendencias/importacoes — itens da importação do escopo contratado com erro (a tela abre a importação para reparar).</summary>
    public async Task<PendenciasListaDto<PendenciaImportacaoDto>> ImportacoesAsync(PendenciasQuery query, CancellationToken cancellationToken = default)
    {
        var (filtro, page, pageSize) = await FiltroAsync(query, cancellationToken);
        if (filtro is null) return new([], 0, page, pageSize);
        var (itens, total) = await repository.ListImportacoesAsync(filtro, cancellationToken);
        return new(itens.Select(i => new PendenciaImportacaoDto(i.Id, i.ImportacaoId, i.ImportacaoExterna, i.ItemExterno, i.ProjetoId, i.ProjetoCodigo,
            i.PartNumber, i.Mensagem, i.AtualizadoEm)).ToList(), total, page, pageSize);
    }

    /// <summary>GET /api/v1/integracoes/pendencias/recebimentos — as Solicitações do OE recusadas no recebimento (Nº, versão, motivo e data).</summary>
    public async Task<PendenciasListaDto<PendenciaRecebimentoDto>> RecebimentosAsync(PendenciasQuery query, CancellationToken cancellationToken = default)
    {
        var (filtro, page, pageSize) = await FiltroAsync(query, cancellationToken);
        if (filtro is null) return new([], 0, page, pageSize);
        var (itens, total) = await repository.ListRecebimentosAsync(filtro, cancellationToken);
        return new(itens.Select(r =>
        {
            var (numero, versao, tipo) = LerResumo(r.RequestSummary);
            return new PendenciaRecebimentoDto(r.Id, numero, versao, tipo, r.HttpStatus, r.Motivo, r.RecebidaEm, Ciencia(r.Ciencia));
        }).ToList(), total, page, pageSize);
    }

    // ── Resumo e ciência ───────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// GET /api/v1/integracoes/pendencias/resumo — os contadores sem ciência das abas que o usuário vê (na abrangência), a integração habilitada, a última
    /// execução do estado diário e as Solicitações do OE atrasadas. Sem nenhuma das três permissões: 403 com a negação na trilha.
    /// </summary>
    public async Task<Result<PendenciasResumoDto>> ResumoAsync(CancellationToken cancellationToken = default)
    {
        var entregas = scope.Pode(PendenciasIntegracaoMessages.ModuloEntregas, PermissionAction.Read);
        var eventos = scope.Pode(PendenciasIntegracaoMessages.ModuloEventos, PermissionAction.Read);
        var integracoes = scope.Pode(PendenciasIntegracaoMessages.ModuloIntegracoes, PermissionAction.Read);
        if (!entregas && !eventos && !integracoes)
        {
            await audit.LogAsync("acesso_negado_operacional", PendenciasIntegracaoMessages.Entidade, AuditResult.Error, null, new AuditValues
            {
                ["reason"] = PendenciasIntegracaoMessages.SemPermissao,
            }, cancellationToken: cancellationToken);
            return new Error(ErrorType.Forbidden, PendenciasIntegracaoMessages.SemPermissao, "FORBIDDEN");
        }
        var empresa = empresaAtual.Id ?? 0;
        var semFiltro = scope.HasNoProjectAccess()
            ? null
            : new PendenciasFiltro(empresa, scope.ProjectRestriction(), null, null, null, null, null, null, false, 0, 0);
        async Task<int?> Contar<T>(bool pode, Func<PendenciasFiltro, CancellationToken, Task<(IReadOnlyList<T> Itens, int Total)>> listar) =>
            !pode ? null : semFiltro is null ? 0 : (await listar(semFiltro, cancellationToken)).Total;
        var contadores = new PendenciasContadoresDto(
            await Contar<EntregaPendente>(entregas, repository.ListEntregasAsync),
            await Contar<EventoPendente>(eventos, repository.ListEventosAsync),
            await Contar<ImportacaoPendente>(integracoes, repository.ListImportacoesAsync),
            await Contar<RecebimentoPendente>(integracoes, repository.ListRecebimentosAsync));
        var config = await configuracao.CarregarAsync(cancellationToken);
        var ultima = await estadoDiario.FindUltimaAsync(empresa, cancellationToken);
        int? atrasadas = scope.Pode(SolicitacaoOeMessages.Module, PermissionAction.Read) ? (await solicitacoes.ResumoAsync(cancellationToken)).Atrasadas : null;
        return new PendenciasResumoDto(contadores, config.Habilitada, ultima is null ? null : EstadoDiarioService.Dto(ultima), atrasadas, scope.ProjetoAtivo(),
            scope.Pode(PendenciasIntegracaoMessages.ModuloEntregas, PermissionAction.Update),
            scope.Pode(PendenciasIntegracaoMessages.ModuloEntregas, PermissionAction.Update),
            scope.Pode(PendenciasIntegracaoMessages.ModuloIntegracoes, PermissionAction.Update));
    }

    /// <summary>
    /// POST /api/v1/integracoes/pendencias/{entregas|eventos|recebimentos}/:id/ciencia <c>{ observacao }</c> — o item da aba na empresa (404) e na
    /// abrangência (403 <c>projeto-fora-do-contexto</c>), a observação obrigatória e uma ciência por item (409).
    /// </summary>
    public async Task<Result<PendenciaCienciaDto>> RegistrarCienciaAsync(string origem, int id, RegistrarCienciaInput input,
        CancellationToken cancellationToken = default)
    {
        var empresa = empresaAtual.Id ?? 0;
        var item = await repository.FindItemAsync(empresa, origem, id, cancellationToken);
        if (item is null) return Error.NotFound(PendenciasIntegracaoMessages.NaoEncontrada);
        var restricao = scope.ProjectRestriction();
        if (scope.HasNoProjectAccess() || (restricao is not null && (item.ProjetoId is not { } projeto || !restricao.Contains(projeto))))
            return await projetoContexto.NegarAsync(item.ProjetoId, ProjetoContextoModo.Abrangencia, PendenciasIntegracaoMessages.Entidade,
                cancellationToken: cancellationToken);
        if (item.Ciencia is { } ja)
            return new Error(ErrorType.Conflict, PendenciasIntegracaoMessages.CienciaJaRegistrada(ja.Usuario, ja.Em), PendenciasIntegracaoMessages.CienciaJaRegistradaCodigo);
        var observacao = input.Observacao?.Trim();
        if (string.IsNullOrEmpty(observacao)) return Error.Validation(PendenciasIntegracaoMessages.ObservacaoObrigatoria, "observacao");
        if (observacao.Length > PendenciasIntegracaoMessages.ObservacaoMax) return Error.Validation(PendenciasIntegracaoMessages.ObservacaoLonga, "observacao");

        var agora = clock.Now;
        var ciencia = new IntegracaoPendenciaCiencia
        {
            BusinessUnitId = empresa,
            Origem = origem,
            ReferenciaId = id,
            Observacao = observacao,
            RegistradaPor = currentUser.Id ?? 0,
            RegistradaEm = agora,
        };
        repository.Add(ciencia);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            var atual = await repository.FindItemAsync(empresa, origem, id, CancellationToken.None);
            return new Error(ErrorType.Conflict, PendenciasIntegracaoMessages.CienciaJaRegistrada(atual?.Ciencia?.Usuario, atual?.Ciencia?.Em ?? agora),
                PendenciasIntegracaoMessages.CienciaJaRegistradaCodigo);
        }
        await audit.SuccessAsync(PendenciasIntegracaoMessages.AcaoCiencia, PendenciasIntegracaoMessages.Entidade, ciencia.Id, null, new AuditValues
        {
            ["origem"] = origem,
            ["referencia_id"] = id,
            ["observacao"] = observacao,
        }, cancellationToken);
        return new PendenciaCienciaDto(observacao, currentUser.Name, agora);
    }

    // ── Apoio ──────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Os filtros da query, com a abrangência; nulo = o usuário não vê nenhum Projeto (lista vazia).</summary>
    private async Task<(PendenciasFiltro? Filtro, int Page, int PageSize)> FiltroAsync(PendenciasQuery query, CancellationToken cancellationToken)
    {
        var page = int.TryParse(query.Page, NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) && p > 0 ? p : 1;
        var pageSize = int.TryParse(query.PageSize, NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) && s > 0 ? Math.Min(s, 100) : 25;
        if (scope.HasNoProjectAccess()) return (null, page, pageSize);
        var empresa = empresaAtual.Id ?? 0;
        IReadOnlyCollection<int>? ciclos = null, ativos = null;
        if (!string.IsNullOrWhiteSpace(query.Ciclo)) ciclos = await repository.ResolverCiclosAsync(empresa, query.Ciclo.Trim(), cancellationToken);
        if (!string.IsNullOrWhiteSpace(query.Ativo)) ativos = await repository.ResolverAtivosAsync(empresa, query.Ativo.Trim(), cancellationToken);
        var filtro = new PendenciasFiltro(empresa, scope.ProjectRestriction(), Data(query.De), Data(query.Ate)?.AddDays(1).AddTicks(-1),
            string.IsNullOrWhiteSpace(query.TipoEvento) ? null : query.TipoEvento.Trim(),
            int.TryParse(query.ProjetoId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var projeto) && projeto > 0 ? projeto : null,
            ciclos, ativos, query.ComCiencia is "true" or "1" or "sim", (page - 1) * pageSize, pageSize)
        {
            Busca = string.IsNullOrWhiteSpace(query.Busca) ? null : query.Busca.Trim(),
        };
        return (filtro, page, pageSize);
    }

    private static DateTime? Data(string? texto) =>
        DateTime.TryParseExact(texto?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static PendenciaCienciaDto? Ciencia(CienciaLida? c) => c is null ? null : new PendenciaCienciaDto(c.Observacao, c.Usuario, c.Em);

    /// <summary>O Nº, a versão e o tipo do registro do recebimento (<c>numero=… versao=… tipo=… tenant=…</c>; "-" = não veio).</summary>
    public static (string? Numero, int? Versao, string? Tipo) LerResumo(string? resumo)
    {
        if (string.IsNullOrEmpty(resumo)) return (null, null, null);
        string? Valor(string chave) => Campo().Matches(resumo).FirstOrDefault(m => m.Groups[1].Value == chave)?.Groups[2].Value is { } v && v != "-" ? v : null;
        return (Valor("numero"), int.TryParse(Valor("versao"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var versao) ? versao : null, Valor("tipo"));
    }

    [GeneratedRegex(@"(\w+)=(\S+)")]
    private static partial Regex Campo();
}
