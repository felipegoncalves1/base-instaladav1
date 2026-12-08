using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Integracoes;
using Techub.BaseInstalada.Application.PendenciasIntegracao;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// As quatro abas das pendências de integração (bloco B15 — ABI-16), na empresa do filtro. O Projeto do item é derivado — o do evento, ou o do ciclo do
/// evento, ou o da Solicitação do OE do evento (agregado <c>solicitacao_oe</c>, pelo código do Projeto); o item da importação tem o Projeto dele; a
/// recusa no recebimento não tem Projeto —, e a abrangência é aplicada sobre ele (sem Projeto = só quem vê todos os Projetos da empresa). A ciência é
/// uma junção à esquerda com <c>integracao_pendencias_ciencia</c>: a lista padrão mostra os itens sem ciência; o filtro "Com ciência", os com.
/// </summary>
public sealed class PendenciasIntegracaoRepository(BaseInstaladaDbContext context) : IPendenciasIntegracaoRepository
{
    private static readonly string[] EntregasComFalha = [WebhookDeliveryStatus.Failed, WebhookDeliveryStatus.DeadLetter];
    private static readonly string[] EventosComErro = ["ERROR", "IGNORED"];

    /// <summary>Um evento de domínio com o que a derivação do Projeto precisa (lido com as colunas, sem subconsultas).</summary>
    private sealed record EventoLido(int Id, string AggregateType, int? AggregateId, int? CicloId, int? ProjetoId, int? AtivoId);

    /// <summary>O ciclo, o Projeto, o Ativo e o Nº da solicitação derivados de um evento.</summary>
    private sealed record Derivado(int? CicloId, int? ProjetoId, int? AtivoId, string? NumeroSolicitacao);

    /// <summary>
    /// O Projeto de cada evento: o do evento, ou o do ciclo do evento, ou — no agregado <c>solicitacao_oe</c> — o do ciclo da solicitação ou o Projeto da
    /// solicitação (pelo código, na empresa). Leituras em conjunto (uma por tabela), feitas na memória: o SQL Server não traduz a derivação como tabela.
    /// </summary>
    private async Task<Dictionary<int, Derivado>> DerivarAsync(int empresaId, IReadOnlyCollection<EventoLido> eventos, CancellationToken cancellationToken)
    {
        var solicitacaoIds = eventos.Where(e => e.AggregateType == SolicitacaoOeEventos.Agregado && e.AggregateId != null).Select(e => e.AggregateId!.Value)
            .Distinct().ToList();
        var solicitacoes = solicitacaoIds.Count == 0
            ? []
            : await context.SolicitacoesOe.IgnoreQueryFilters().AsNoTracking().Where(x => solicitacaoIds.Contains(x.Id))
                .Select(x => new { x.Id, x.CicloId, x.ProjetoCodigo, x.NumeroSolicitacao }).ToDictionaryAsync(x => x.Id, cancellationToken);
        int? CicloDo(EventoLido e) => e.CicloId
                                      ?? (e.AggregateType == SolicitacaoOeEventos.Agregado && e.AggregateId is { } sid && solicitacoes.TryGetValue(sid, out var sol)
                                          ? sol.CicloId
                                          : null);
        var cicloIds = eventos.Select(CicloDo).Where(c => c != null).Select(c => c!.Value).Distinct().ToList();
        var ciclos = cicloIds.Count == 0
            ? []
            : await context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking().Where(c => cicloIds.Contains(c.Id))
                .Select(c => new { c.Id, c.ProjetoId, c.AtivoId }).ToDictionaryAsync(c => c.Id, cancellationToken);
        var codigos = solicitacoes.Values.Where(x => x.ProjetoCodigo != null).Select(x => x.ProjetoCodigo!).Distinct().ToList();
        var projetos = codigos.Count == 0
            ? []
            : (await context.Projetos.IgnoreQueryFilters().AsNoTracking()
                    .Where(p => p.BusinessUnitId == empresaId && p.DeletedAt == null && codigos.Contains(p.CodigoProjeto))
                    .Select(p => new { p.Id, p.CodigoProjeto }).ToListAsync(cancellationToken))
                .GroupBy(p => p.CodigoProjeto, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Min(p => p.Id), StringComparer.OrdinalIgnoreCase);
        return eventos.GroupBy(e => e.Id).Select(g => g.First()).ToDictionary(e => e.Id, e =>
        {
            var cicloId = CicloDo(e);
            var ciclo = cicloId is { } c && ciclos.TryGetValue(c, out var k) ? k : null;
            var sol = e.AggregateType == SolicitacaoOeEventos.Agregado && e.AggregateId is { } sid && solicitacoes.TryGetValue(sid, out var x) ? x : null;
            var projeto = e.ProjetoId ?? ciclo?.ProjetoId ?? (sol?.ProjetoCodigo is { } codigo && projetos.TryGetValue(codigo, out var pid) ? pid : null);
            return new Derivado(cicloId, projeto, e.AtivoId ?? ciclo?.AtivoId, sol?.NumeroSolicitacao);
        });
    }

    /// <summary>Os filtros que dependem da derivação: a abrangência (sem Projeto = só quem vê todos), o Projeto, o ciclo e o Ativo.</summary>
    private static bool Passa(PendenciasFiltro filtro, Derivado? d)
    {
        if (filtro.Abrangencia is { } abrangencia && (d?.ProjetoId is not { } p || !abrangencia.Contains(p))) return false;
        if (filtro.ProjetoId is { } projeto && d?.ProjetoId != projeto) return false;
        if (filtro.CicloIds is { } ciclos && (d?.CicloId is not { } c || !ciclos.Contains(c))) return false;
        if (filtro.AtivoIds is { } ativos && (d?.AtivoId is not { } a || !ativos.Contains(a))) return false;
        return true;
    }

    /// <summary>
    /// A busca única nas entregas e nos eventos (na memória, sobre as linhas já lidas e derivadas, como a abrangência): contém no tipo e no ID do evento,
    /// no Nº da Solicitação do OE, no código do ciclo derivado e no número de série do Ativo derivado (também na forma normalizada). Os códigos e as séries
    /// são lidos só para os ciclos e Ativos das linhas candidatas — sem resolver antes todos os ciclos ou Ativos da empresa que contêm o texto (a lista de
    /// ids poderia ser enorme). Nulo = sem busca.
    /// </summary>
    private async Task<Func<string, string, Derivado?, bool>?> BuscaAsync(string? busca, IEnumerable<Derivado?> derivados, CancellationToken cancellationToken)
    {
        if (busca is null) return null;
        var lista = derivados.Where(d => d is not null).Select(d => d!).ToList();
        var cicloIds = lista.Where(d => d.CicloId != null).Select(d => d.CicloId!.Value).Distinct().ToList();
        var ativoIds = lista.Where(d => d.AtivoId != null).Select(d => d.AtivoId!.Value).Distinct().ToList();
        var codigos = cicloIds.Count == 0
            ? []
            : await context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking().Where(c => cicloIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => c.CicloCodigo, cancellationToken);
        var series = ativoIds.Count == 0
            ? []
            : await context.Ativos.IgnoreQueryFilters().AsNoTracking().Where(a => ativoIds.Contains(a.Id) && a.NumeroSerie != null)
                .ToDictionaryAsync(a => a.Id, a => a.NumeroSerie!, cancellationToken);
        var serie = Ativo.NormalizarNumeroSerie(busca);
        static bool Contem(string? valor, string? trecho) => valor is not null && trecho is not null && valor.Contains(trecho, StringComparison.OrdinalIgnoreCase);
        return (tipo, eventId, d) => Contem(tipo, busca) || Contem(eventId, busca) || Contem(d?.NumeroSolicitacao, busca)
                                     || (d?.CicloId is { } c && Contem(codigos.GetValueOrDefault(c), busca))
                                     || (d?.AtivoId is { } a && (Contem(series.GetValueOrDefault(a), busca) || Contem(series.GetValueOrDefault(a), serie)));
    }

    private IQueryable<IntegracaoPendenciaCiencia> Ciencias(int empresaId, string origem) =>
        context.IntegracaoPendenciasCiencia.IgnoreQueryFilters([TechubDbContext.BusinessUnitFilter]).AsNoTracking()
            .Where(c => c.BusinessUnitId == empresaId && c.Origem == origem);

    private CienciaLida? Ler(IntegracaoPendenciaCiencia? c, string? usuario) => c is null ? null : new CienciaLida(c.Observacao, usuario, c.RegistradaEm);

    /// <summary>As ciências da origem pelos itens (com o nome de quem registrou).</summary>
    private async Task<Dictionary<int, CienciaLida>> CienciasAsync(int empresaId, string origem, CancellationToken cancellationToken) =>
        (await (from c in Ciencias(empresaId, origem)
                join u in context.Users.IgnoreQueryFilters() on c.RegistradaPor equals u.Id into us
                from u in us.DefaultIfEmpty()
                select new { C = c, Usuario = u == null ? null : u.Name }).ToListAsync(cancellationToken))
        .GroupBy(x => x.C.ReferenciaId).ToDictionary(g => g.Key, g => Ler(g.First().C, g.First().Usuario)!);

    // ── Entregas com falha ─────────────────────────────────────────────────────────────────────────────────────────

    public async Task<(IReadOnlyList<EntregaPendente> Itens, int Total)> ListEntregasAsync(PendenciasFiltro filtro, CancellationToken cancellationToken = default)
    {
        var query =
            from d in context.WebhookDeliveries.IgnoreQueryFilters([TechubDbContext.BusinessUnitFilter]).AsNoTracking()
            where d.BusinessUnitId == filtro.EmpresaId && EntregasComFalha.Contains(d.Status)
            join e in context.DomainEvents.AsNoTracking() on d.DomainEventId equals e.Id into es
            from e in es.DefaultIfEmpty()
            select new
            {
                d.Id, d.EventId, d.EventType, d.Status, d.AttemptsCount, d.LastError, d.CreatedAt, d.UpdatedAt, d.NextRetryAt, EventoId = (int?)e.Id,
                AggregateType = e == null ? null : e.AggregateType, AggregateId = e == null ? null : e.AggregateId, CicloId = e == null ? null : e.CicloId,
                ProjetoId = e == null ? null : e.ProjetoId, AtivoId = e == null ? null : e.AtivoId,
            };
        if (filtro.TipoEvento is { } tipo) query = query.Where(x => x.EventType == tipo);
        if (filtro.De is { } de) query = query.Where(x => x.UpdatedAt >= de);
        if (filtro.Ate is { } ate) query = query.Where(x => x.UpdatedAt <= ate);
        var linhas = await query.ToListAsync(cancellationToken);
        var derivados = await DerivarAsync(filtro.EmpresaId, linhas.Where(l => l.EventoId != null)
            .Select(l => new EventoLido(l.EventoId!.Value, l.AggregateType ?? string.Empty, l.AggregateId, l.CicloId, l.ProjetoId, l.AtivoId)).ToList(), cancellationToken);
        var ciencias = await CienciasAsync(filtro.EmpresaId, IntegracaoPendenciaOrigem.Entrega, cancellationToken);
        var candidatas = linhas
            .Select(l => (L: l, D: l.EventoId is { } ev ? derivados.GetValueOrDefault(ev) : null, C: ciencias.GetValueOrDefault(l.Id)))
            .Where(x => (filtro.ComCiencia ? x.C != null : x.C == null) && Passa(filtro, x.D))
            .ToList();
        var busca = await BuscaAsync(filtro.Busca, candidatas.Select(x => x.D), cancellationToken);
        var filtradas = candidatas
            .Where(x => busca is null || busca(x.L.EventType, x.L.EventId, x.D))
            .OrderByDescending(x => x.L.UpdatedAt).ThenByDescending(x => x.L.Id).ToList();
        if (filtro.Take == 0) return ([], filtradas.Count);
        var pagina = filtradas.Skip(filtro.Skip).Take(filtro.Take).ToList();
        var (codigosCiclos, codigosProjetos) = await CodigosAsync(pagina.Select(x => x.D?.CicloId), pagina.Select(x => x.D?.ProjetoId), cancellationToken);
        return (pagina.Select(x => new EntregaPendente(x.L.Id, x.L.EventId, x.L.EventType, x.D?.CicloId,
            x.D?.CicloId is { } ci ? codigosCiclos.GetValueOrDefault(ci) : null, x.D?.ProjetoId, x.D?.ProjetoId is { } pi ? codigosProjetos.GetValueOrDefault(pi) : null,
            x.L.Status, x.L.AttemptsCount, x.L.LastError, x.L.CreatedAt, x.L.UpdatedAt, x.L.NextRetryAt, x.D?.NumeroSolicitacao, x.C)).ToList(), filtradas.Count);
    }

    // ── Eventos com erro ───────────────────────────────────────────────────────────────────────────────────────────

    public async Task<(IReadOnlyList<EventoPendente> Itens, int Total)> ListEventosAsync(PendenciasFiltro filtro, CancellationToken cancellationToken = default)
    {
        var query = context.DomainEvents.AsNoTracking().Where(e => e.BusinessUnitId == filtro.EmpresaId && EventosComErro.Contains(e.Status));
        if (filtro.TipoEvento is { } tipo) query = query.Where(e => e.EventType == tipo);
        if (filtro.De is { } de) query = query.Where(e => e.OccurredAt >= de);
        if (filtro.Ate is { } ate) query = query.Where(e => e.OccurredAt <= ate);
        var linhas = await query.Select(e => new
        {
            e.Id, e.EventId, e.EventType, e.AggregateType, e.AggregateId, e.CicloId, e.ProjetoId, e.AtivoId, e.Status, e.ErrorMessage, e.OccurredAt,
        }).ToListAsync(cancellationToken);
        var derivados = await DerivarAsync(filtro.EmpresaId,
            linhas.Select(l => new EventoLido(l.Id, l.AggregateType, l.AggregateId, l.CicloId, l.ProjetoId, l.AtivoId)).ToList(), cancellationToken);
        var ciencias = await CienciasAsync(filtro.EmpresaId, IntegracaoPendenciaOrigem.Evento, cancellationToken);
        var candidatas = linhas
            .Select(l => (L: l, D: derivados.GetValueOrDefault(l.Id), C: ciencias.GetValueOrDefault(l.Id)))
            .Where(x => (filtro.ComCiencia ? x.C != null : x.C == null) && Passa(filtro, x.D))
            .ToList();
        var busca = await BuscaAsync(filtro.Busca, candidatas.Select(x => x.D), cancellationToken);
        var filtradas = candidatas
            .Where(x => busca is null || busca(x.L.EventType, x.L.EventId, x.D))
            .OrderByDescending(x => x.L.OccurredAt).ThenByDescending(x => x.L.Id).ToList();
        if (filtro.Take == 0) return ([], filtradas.Count);
        var pagina = filtradas.Skip(filtro.Skip).Take(filtro.Take).ToList();
        var (codigosCiclos, codigosProjetos) = await CodigosAsync(pagina.Select(x => x.D?.CicloId), pagina.Select(x => x.D?.ProjetoId), cancellationToken);
        return (pagina.Select(x => new EventoPendente(x.L.Id, x.L.EventId, x.L.EventType, x.L.AggregateType, x.L.AggregateId, x.D?.CicloId,
            x.D?.CicloId is { } ci ? codigosCiclos.GetValueOrDefault(ci) : null, x.D?.ProjetoId, x.D?.ProjetoId is { } pi ? codigosProjetos.GetValueOrDefault(pi) : null,
            x.L.Status, x.L.ErrorMessage, x.L.OccurredAt, x.C)).ToList(), filtradas.Count);
    }


    // ── Importações com erro ───────────────────────────────────────────────────────────────────────────────────────

    public async Task<(IReadOnlyList<ImportacaoPendente> Itens, int Total)> ListImportacoesAsync(PendenciasFiltro filtro, CancellationToken cancellationToken = default)
    {
        var restricao = filtro.Abrangencia?.ToList();
        var query =
            from i in context.EscopoContratadoItens.IgnoreQueryFilters([TechubDbContext.BusinessUnitFilter]).AsNoTracking()
            where i.BusinessUnitId == filtro.EmpresaId && i.Status == Integracao.Erro
            join imp in context.IntegrationImports.IgnoreQueryFilters([TechubDbContext.BusinessUnitFilter]).AsNoTracking() on i.IntegrationImportId equals imp.Id
            select new { i, imp };
        // A aba não tem ciência (a ação é abrir a importação para reparar): o filtro "Com ciência" não traz itens.
        if (filtro.ComCiencia) query = query.Where(x => false);
        if (restricao is not null) query = query.Where(x => x.i.ProjetoId != null && restricao.Contains(x.i.ProjetoId.Value));
        if (filtro.ProjetoId is { } projeto) query = query.Where(x => x.i.ProjetoId == projeto);
        if (filtro.De is { } de) query = query.Where(x => x.i.UpdatedAt >= de);
        if (filtro.Ate is { } ate) query = query.Where(x => x.i.UpdatedAt <= ate);
        if (filtro.Busca is { } busca)
        {
            // Busca única: as colunas que a aba mostra — ID externo e sistema de origem da importação, ID externo do item, Part Number e o código do Projeto
            // (o Projeto pelo id: sem IgnoreQueryFilters aqui, que valeria para a consulta inteira e traria os itens excluídos).
            var pattern = $"%{busca}%";
            query = query.Where(x => (x.imp.ExternalId != null && EF.Functions.Like(x.imp.ExternalId, pattern))
                                     || EF.Functions.Like(x.imp.SourceSystem, pattern)
                                     || (x.i.ExternalItemId != null && EF.Functions.Like(x.i.ExternalItemId, pattern))
                                     || (x.i.PartNumber != null && EF.Functions.Like(x.i.PartNumber, pattern))
                                     || context.Projetos.Any(p => p.Id == x.i.ProjetoId && EF.Functions.Like(p.CodigoProjeto, pattern)));
        }
        var total = await query.CountAsync(cancellationToken);
        if (filtro.Take == 0) return ([], total);
        var linhas = await query.OrderByDescending(x => x.i.UpdatedAt).ThenByDescending(x => x.i.Id).Skip(filtro.Skip).Take(filtro.Take)
            .Select(x => new { x.i.Id, ImportacaoId = x.imp.Id, x.imp.ExternalId, x.i.ExternalItemId, x.i.ProjetoId, x.i.PartNumber, x.i.ErrorMessage, x.i.UpdatedAt })
            .ToListAsync(cancellationToken);
        var (_, codigosProjetos) = await CodigosAsync([], linhas.Select(l => l.ProjetoId), cancellationToken);
        return (linhas.Select(l => new ImportacaoPendente(l.Id, l.ImportacaoId, l.ExternalId, l.ExternalItemId, l.ProjetoId,
            l.ProjetoId is { } pi ? codigosProjetos.GetValueOrDefault(pi) : null, l.PartNumber, l.ErrorMessage, l.UpdatedAt)).ToList(), total);
    }

    // ── Solicitações do OE recusadas no recebimento ────────────────────────────────────────────────────────────────

    public async Task<(IReadOnlyList<RecebimentoPendente> Itens, int Total)> ListRecebimentosAsync(PendenciasFiltro filtro, CancellationToken cancellationToken = default)
    {
        var query =
            from l in context.IntegrationLogs.AsNoTracking()
            where l.BusinessUnitId == filtro.EmpresaId && l.FlowType == SolicitacaoOeRecebimento.FlowType && l.Status == SolicitacaoOeRecebimento.Recusada
            join c in Ciencias(filtro.EmpresaId, IntegracaoPendenciaOrigem.RecebimentoOe) on l.Id equals c.ReferenciaId into cs
            from c in cs.DefaultIfEmpty()
            select new { l, c };
        query = query.Where(x => filtro.ComCiencia ? x.c != null : x.c == null);
        // A recusa no recebimento não tem Projeto na aplicação: só para quem vê todos os Projetos da empresa; nenhum filtro de Projeto, ciclo ou Ativo a
        // alcança.
        if (filtro.Abrangencia is not null || filtro.ProjetoId is not null || filtro.CicloIds is not null || filtro.AtivoIds is not null)
            query = query.Where(x => false);
        if (filtro.De is { } de) query = query.Where(x => x.l.StartedAt >= de);
        if (filtro.Ate is { } ate) query = query.Where(x => x.l.StartedAt <= ate);
        if (filtro.Busca is { } busca)
        {
            // Busca única: o resumo do pedido (numero=… versao=… tipo=… tenant=… — o Nº, a versão e o tipo que a aba mostra) e o ID de correlação.
            var pattern = $"%{busca}%";
            query = query.Where(x => (x.l.RequestSummary != null && EF.Functions.Like(x.l.RequestSummary, pattern))
                                     || (x.l.CorrelationId != null && EF.Functions.Like(x.l.CorrelationId, pattern)));
        }
        var total = await query.CountAsync(cancellationToken);
        if (filtro.Take == 0) return ([], total);
        var linhas = await query.OrderByDescending(x => x.l.StartedAt).ThenByDescending(x => x.l.Id).Skip(filtro.Skip).Take(filtro.Take)
            .Select(x => new
            {
                x.l.Id, x.l.RequestSummary, x.l.HttpStatus, x.l.ErrorMessage, x.l.StartedAt, Ciencia = x.c,
                CienciaUsuario = x.c == null ? null : context.Users.IgnoreQueryFilters().Where(u => u.Id == x.c.RegistradaPor).Select(u => u.Name).FirstOrDefault(),
            }).ToListAsync(cancellationToken);
        return (linhas.Select(l => new RecebimentoPendente(l.Id, l.RequestSummary, l.HttpStatus, l.ErrorMessage, l.StartedAt, Ler(l.Ciencia, l.CienciaUsuario)))
            .ToList(), total);
    }

    // ── Item e filtros ─────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<ItemDaPendencia?> FindItemAsync(int empresaId, string origem, int id, CancellationToken cancellationToken = default)
    {
        int? projeto;
        switch (origem)
        {
            case IntegracaoPendenciaOrigem.Entrega:
            {
                var d = await context.WebhookDeliveries.IgnoreQueryFilters([TechubDbContext.BusinessUnitFilter]).AsNoTracking()
                    .Where(x => x.Id == id && x.BusinessUnitId == empresaId && EntregasComFalha.Contains(x.Status)).Select(x => new { x.DomainEventId })
                    .FirstOrDefaultAsync(cancellationToken);
                if (d is null) return null;
                projeto = await ProjetoDoEventoAsync(empresaId, d.DomainEventId, cancellationToken);
                break;
            }
            case IntegracaoPendenciaOrigem.Evento:
            {
                if (!await context.DomainEvents.AsNoTracking().AnyAsync(e => e.Id == id && e.BusinessUnitId == empresaId && EventosComErro.Contains(e.Status),
                        cancellationToken))
                    return null;
                projeto = await ProjetoDoEventoAsync(empresaId, id, cancellationToken);
                break;
            }
            case IntegracaoPendenciaOrigem.RecebimentoOe:
                if (!await context.IntegrationLogs.AsNoTracking().AnyAsync(l => l.Id == id && l.BusinessUnitId == empresaId
                        && l.FlowType == SolicitacaoOeRecebimento.FlowType && l.Status == SolicitacaoOeRecebimento.Recusada, cancellationToken))
                    return null;
                projeto = null;
                break;
            default:
                return null;
        }
        var ciencia = await (from c in Ciencias(empresaId, origem)
                             where c.ReferenciaId == id
                             select new
                             {
                                 C = c,
                                 Usuario = context.Users.IgnoreQueryFilters().Where(u => u.Id == c.RegistradaPor).Select(u => u.Name).FirstOrDefault(),
                             }).FirstOrDefaultAsync(cancellationToken);
        return new ItemDaPendencia(id, projeto, ciencia is null ? null : Ler(ciencia.C, ciencia.Usuario));
    }

    private async Task<int?> ProjetoDoEventoAsync(int empresaId, int eventoId, CancellationToken cancellationToken)
    {
        var e = await context.DomainEvents.AsNoTracking().Where(x => x.Id == eventoId)
            .Select(x => new EventoLido(x.Id, x.AggregateType, x.AggregateId, x.CicloId, x.ProjetoId, x.AtivoId)).FirstOrDefaultAsync(cancellationToken);
        return e is null ? null : (await DerivarAsync(empresaId, [e], cancellationToken)).GetValueOrDefault(e.Id)?.ProjetoId;
    }

    public async Task<IReadOnlyList<int>> ResolverCiclosAsync(int empresaId, string ciclo, CancellationToken cancellationToken = default)
    {
        var id = int.TryParse(ciclo, out var n) ? n : (int?)null;
        return await context.BaseInstaladaCiclos.IgnoreQueryFilters([TechubDbContext.BusinessUnitFilter]).AsNoTracking()
            .Where(c => c.BusinessUnitId == empresaId && (c.CicloCodigo == ciclo || (id != null && c.Id == id))).Select(c => c.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<int>> ResolverAtivosAsync(int empresaId, string ativo, CancellationToken cancellationToken = default)
    {
        var id = int.TryParse(ativo, out var n) ? n : (int?)null;
        var serie = Ativo.NormalizarNumeroSerie(ativo);
        return await context.Ativos.IgnoreQueryFilters([TechubDbContext.BusinessUnitFilter]).AsNoTracking()
            .Where(a => a.BusinessUnitId == empresaId && (a.NumeroSerie == serie || (id != null && a.Id == id))).Select(a => a.Id).ToListAsync(cancellationToken);
    }

    public void Add(IntegracaoPendenciaCiencia ciencia) => context.IntegracaoPendenciasCiencia.Add(ciencia);

    private async Task<(Dictionary<int, string> Ciclos, Dictionary<int, string> Projetos)> CodigosAsync(IEnumerable<int?> cicloIds, IEnumerable<int?> projetoIds,
        CancellationToken cancellationToken)
    {
        var ciclos = cicloIds.Where(i => i != null).Select(i => i!.Value).Distinct().ToList();
        var projetos = projetoIds.Where(i => i != null).Select(i => i!.Value).Distinct().ToList();
        var codigosCiclos = ciclos.Count == 0
            ? []
            : await context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking().Where(c => ciclos.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => c.CicloCodigo, cancellationToken);
        var codigosProjetos = projetos.Count == 0
            ? []
            : await context.Projetos.IgnoreQueryFilters().AsNoTracking().Where(p => projetos.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.CodigoProjeto, cancellationToken);
        return (codigosCiclos, codigosProjetos);
    }
}
