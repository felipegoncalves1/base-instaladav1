using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Dossie;
using Techub.BaseInstalada.Domain.Ciclos;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Consultas do dossiê (DossieService do Node). Junções como lá: cadastros do ativo, cliente (a loja — AJ-BI-01), projeto, contrato e ativo do
/// ciclo sem olhar <c>deleted_at</c>; filial só se não excluída. Os filtros globais são ignorados (ADR-017) e a BU e a exclusão lógica
/// da tabela principal conferidas à mão. Empates na ordenação pelo id (mais recente primeiro), para a ordem ser estável.
/// </summary>
public sealed class DossieRepository(BaseInstaladaDbContext context) : IDossieRepository
{
    private const int EventLimit = 50;
    private const int AuditLimit = 20;
    private const int CicloContratoLimit = 50;

    public Task<DossieAtivoDto?> GetAtivoAsync(int businessUnitId, int ativoId, CancellationToken cancellationToken = default) =>
        (from a in context.Ativos.IgnoreQueryFilters().AsNoTracking()
         where a.Id == ativoId && a.BusinessUnitId == businessUnitId && a.DeletedAt == null
         join fab in context.Fabricantes.IgnoreQueryFilters() on a.FabricanteId equals (int?)fab.Id into fabs
         from fab in fabs.DefaultIfEmpty()
         join tec in context.Tecnologias.IgnoreQueryFilters() on a.TecnologiaId equals (int?)tec.Id into tecs
         from tec in tecs.DefaultIfEmpty()
         join mod in context.ModelosAtivo.IgnoreQueryFilters() on a.ModeloId equals (int?)mod.Id into mods
         from mod in mods.DefaultIfEmpty()
         join tip in context.TiposAtivo.IgnoreQueryFilters() on a.TipoAtivoId equals (int?)tip.Id into tips
         from tip in tips.DefaultIfEmpty()
         select new DossieAtivoDto(a.Id, a.Descricao, a.NumeroSerie, a.Patrimonio, a.Status, a.CodigoTerceiros, a.BusinessUnitId, a.CreatedAt,
             fab == null ? null : fab.Nome, fab == null ? null : fab.CodigoTerceiros,
             tec == null ? null : tec.Nome, tec == null ? null : tec.CodigoTerceiros,
             mod == null ? null : mod.Nome, mod == null ? null : mod.PartNumber, mod == null ? null : mod.CodigoTerceiros,
             tip == null ? null : tip.Nome, tip == null ? null : tip.CodigoTerceiros))
        .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Ciclos não excluídos da BU com o escopo do <c>applyScopeFilter</c> (vazio = nada; lista = desses projetos ou sem projeto — desde
    /// 30/11 o Node inclui o ciclo sem projeto, como a listagem, a Início e o dashboard).
    /// </summary>
    private IQueryable<BaseInstaladaCiclo> Ciclos(int businessUnitId, IReadOnlyCollection<int>? projetos)
    {
        var query = context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking().Where(c => c.BusinessUnitId == businessUnitId && c.DeletedAt == null);
        if (projetos is null) return query;
        if (projetos.Count == 0) return query.Where(c => false); // whereRaw('1=0')
        var ids = projetos.ToList();
        return query.Where(c => c.ProjetoId == null || ids.Contains(c.ProjetoId.Value)); // whereIn(...).orWhereNull(...)
    }

    public async Task<IReadOnlyList<DossieAtivoCicloDto>> ListCiclosDoAtivoAsync(int businessUnitId, int ativoId, IReadOnlyCollection<int>? projetos,
        CancellationToken cancellationToken = default) =>
        await (from c in Ciclos(businessUnitId, projetos).Where(c => c.AtivoId == ativoId)
               join cli in context.Clientes.IgnoreQueryFilters() on c.ClienteId equals (int?)cli.Id into clis
               from cli in clis.DefaultIfEmpty()
               join p in context.Projetos.IgnoreQueryFilters() on c.ProjetoId equals (int?)p.Id into ps
               from p in ps.DefaultIfEmpty()
               join ct in context.Contratos.IgnoreQueryFilters() on c.ContratoId equals (int?)ct.Id into cts
               from ct in cts.DefaultIfEmpty()
               join fil in context.Filiais.IgnoreQueryFilters().Where(f => f.DeletedAt == null) on c.FilialSaidaId equals (int?)fil.Id into fils
               from fil in fils.DefaultIfEmpty()
               orderby c.DataInicio descending, c.Id descending
               select new DossieAtivoCicloDto(c.Id, c.CicloCodigo, c.Status, c.Situacao, c.DataInicio, c.DataFim, c.Monitoramento ? 1 : 0,
                   c.MotivoMonitoramento, c.StatusOperacional, c.ValorAmortizacao, c.SaldoResidual, c.ParcelaTotal, c.ParcelaAtual, c.NfSaida,
                   c.NfSaidaSerie, c.FilialSaidaId, c.DataNfSaida, c.ChaveAcessoNfSaida, c.ObservacaoFiscal,
                   fil == null ? null : fil.Codigo, fil == null ? null : fil.Nome,
                   c.ClienteId, cli == null ? null : cli.RazaoSocial,
                   c.ProjetoId, p == null ? null : p.CodigoProjeto, p == null ? null : p.NomeProjeto,
                   c.ContratoId, ct == null ? null : ct.NumeroContrato,
                   cli == null ? null : cli.CodigoTerceiros, cli == null ? null : cli.NomeFantasia, cli == null ? null : cli.Cidade,
                   cli == null ? null : cli.Uf,
                   c.CreatedAt, 0))
            .ToListAsync(cancellationToken);

    public async Task<DateTime?> UltimaMovimentacaoAsync(int businessUnitId, int ativoId, CancellationToken cancellationToken = default) =>
        await Ciclos(businessUnitId, null).Where(c => c.AtivoId == ativoId).MaxAsync(c => (DateTime?)c.CreatedAt, cancellationToken);

    public async Task<IReadOnlyDictionary<int, int>> CountAnexosAsync(int businessUnitId, IReadOnlyCollection<int> cicloIds,
        CancellationToken cancellationToken = default)
    {
        if (cicloIds.Count == 0) return new Dictionary<int, int>();
        var ids = cicloIds.ToList();
        return await context.Attachments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.EntityType == "CICLO" && a.BusinessUnitId == businessUnitId && a.DeletedAt == null && ids.Contains(a.EntityId))
            .GroupBy(a => a.EntityId)
            .Select(g => new { g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Total, cancellationToken);
    }

    public async Task<IReadOnlyList<DossieEventoDto>> ListEventosAsync(int businessUnitId, int? ativoId, int? contratoId,
        CancellationToken cancellationToken = default)
    {
        var query = context.DomainEvents.AsNoTracking().Where(e => e.BusinessUnitId == businessUnitId);
        if (ativoId is { } ativo) query = query.Where(e => e.AtivoId == ativo);
        if (contratoId is { } contrato) query = query.Where(e => e.ContratoId == contrato);
        return await query.OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.Id).Take(EventLimit)
            .Select(e => new DossieEventoDto(e.Id, e.EventId, e.EventType, e.AggregateType, e.AggregateId, e.ActorUserId, e.ActorType, e.Source,
                e.OccurredAt, e.Status))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DossieAuditoriaDto>> ListAuditoriaAsync(string entity, int recordId, CancellationToken cancellationToken = default)
    {
        var rows = await context.AuditLogs.AsNoTracking()
            .Where(a => a.Entity == entity && a.RecordId == recordId)
            .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id).Take(AuditLimit)
            .Select(a => new { a.Id, a.ActorUserId, a.Action, a.Entity, a.RecordId, a.Result, a.CreatedAt, a.OldValues, a.NewValues })
            .ToListAsync(cancellationToken);
        // Colunas JSON: o mysql2 devolve o objeto (não o texto).
        return rows.Select(a => new DossieAuditoriaDto(a.Id, a.ActorUserId, a.Action, a.Entity, a.RecordId, a.Result, a.CreatedAt,
            Json(a.OldValues), Json(a.NewValues))).ToList();
    }

    public Task<DossieContratoDto?> GetContratoAsync(int businessUnitId, int contratoId, CancellationToken cancellationToken = default) =>
        (from ct in context.Contratos.IgnoreQueryFilters().AsNoTracking()
         where ct.Id == contratoId && ct.BusinessUnitId == businessUnitId && ct.DeletedAt == null
         join p in context.Projetos.IgnoreQueryFilters() on ct.ProjetoId equals p.Id
         join pai in context.Contratos.IgnoreQueryFilters() on ct.ContratoPaiId equals (int?)pai.Id into pais
         from pai in pais.DefaultIfEmpty()
         select new DossieContratoDto(ct.Id, ct.NumeroContrato, ct.Tipo, ct.Status, ct.Descricao, ct.DataInicio, ct.DataFim, ct.ProjetoId,
             p.CodigoProjeto, p.NomeProjeto, ct.BusinessUnitId, ct.CreatedAt)
         {
             ContratoPaiId = ct.ContratoPaiId,
             NumeroContratoPai = pai == null ? null : pai.NumeroContrato,
         })
        .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<DossieAditivoDto>> ListAditivosAsync(int businessUnitId, int contratoId, CancellationToken cancellationToken = default) =>
        await context.Contratos.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.ContratoPaiId == contratoId && c.BusinessUnitId == businessUnitId && c.DeletedAt == null)
            .OrderBy(c => c.NumeroContrato).ThenBy(c => c.Id)
            .Select(c => new DossieAditivoDto(c.Id, c.NumeroContrato, c.Status, c.Descricao, c.DataInicio, c.DataFim))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<DossieContratoCicloDto>> ListCiclosDoContratoAsync(int businessUnitId, int contratoId,
        IReadOnlyCollection<int>? projetos, CancellationToken cancellationToken = default) =>
        await (from c in Ciclos(businessUnitId, projetos).Where(c => c.ContratoId == contratoId)
               join a in context.Ativos.IgnoreQueryFilters() on c.AtivoId equals a.Id into ativos
               from a in ativos.DefaultIfEmpty()
               join cli in context.Clientes.IgnoreQueryFilters() on c.ClienteId equals (int?)cli.Id into clis
               from cli in clis.DefaultIfEmpty()
               join p in context.Projetos.IgnoreQueryFilters() on c.ProjetoId equals (int?)p.Id into ps
               from p in ps.DefaultIfEmpty()
               join fil in context.Filiais.IgnoreQueryFilters().Where(f => f.DeletedAt == null) on c.FilialSaidaId equals (int?)fil.Id into fils
               from fil in fils.DefaultIfEmpty()
               orderby c.DataInicio descending, c.Id descending
               select new DossieContratoCicloDto(c.Id, c.CicloCodigo, c.Status, c.Situacao, c.DataInicio, c.DataFim, c.AtivoId,
                   a == null ? null : a.Descricao, a == null ? null : a.NumeroSerie, a == null ? null : a.Patrimonio,
                   c.ClienteId, cli == null ? null : cli.RazaoSocial,
                   c.ProjetoId, p == null ? null : p.CodigoProjeto, p == null ? null : p.NomeProjeto,
                   cli == null ? null : cli.CodigoTerceiros, cli == null ? null : cli.NomeFantasia,
                   c.NfSaida, c.NfSaidaSerie, c.FilialSaidaId, c.DataNfSaida, c.ChaveAcessoNfSaida,
                   fil == null ? null : fil.Codigo, fil == null ? null : fil.Nome, 0))
            .Take(CicloContratoLimit)
            .ToListAsync(cancellationToken);

    public async Task<DossieContratoStats> ContratoStatsAsync(int businessUnitId, int contratoId, CancellationToken cancellationToken = default)
    {
        var rows = await Ciclos(businessUnitId, null).Where(c => c.ContratoId == contratoId)
            .Select(c => new { c.Status, c.ClienteId })
            .ToListAsync(cancellationToken);
        return new DossieContratoStats(
            rows.Count,
            rows.Count(r => r.Status == CicloStatus.Ativo),
            rows.Count(r => r.Status == CicloStatus.EmImplantacao),
            rows.Count(r => r.Status == CicloStatus.EmProcessoDevolucao),
            rows.Count(r => r.Status == CicloStatus.Devolvido),
            rows.Where(r => r.ClienteId != null).Select(r => r.ClienteId).Distinct().Count(),   // COUNT(DISTINCT) ignora nulos
            // AJ-BI-01: as lojas (Clientes) dos ciclos — a Localidade saiu.
            rows.Where(r => r.ClienteId != null).Select(r => r.ClienteId).Distinct().Count());
    }

    private static JsonElement? Json(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        using var document = JsonDocument.Parse(value);
        return document.RootElement.Clone();
    }
}
