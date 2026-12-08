using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Dashboard;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Consultas do dashboard (DashboardService do Node). As bases <c>cicloBase()</c> e <c>ativoBase()</c> conferem BU e exclusão
/// lógica à mão (as junções seguem o Node: tipo, fabricante e projeto só se não excluídos; ativo e cliente dos alertas sem olhar
/// <c>deleted_at</c>). Sem ORDER BY no Node (alertas): ordem do id; empate nas distribuições e nos recentes: pela chave/id.
/// O tempo médio vem das datas dos ciclos encerrados (o <c>DATEDIFF</c> não é portável para o EF InMemory dos testes).
/// </summary>
public sealed class DashboardRepository(BaseInstaladaDbContext context) : IDashboardRepository
{
    private const int AlertLimit = 20;
    private const int RecentLimit = 10;

    private IQueryable<BaseInstaladaCiclo> Ciclos(DashboardFilter f)
    {
        var query = context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.BusinessUnitId == f.BusinessUnitId && c.DeletedAt == null);
        if (f.SemCiclos || f.RestrictToProjetoIds is { Count: 0 }) return query.Where(c => false); // whereRaw('1 = 0')
        if (f.RestrictToProjetoIds is { } allowed)
        {
            var ids = allowed.ToList();
            query = query.Where(c => c.ProjetoId == null || ids.Contains(c.ProjetoId.Value));
        }
        if (f.ClienteId is { } clienteId) query = query.Where(c => c.ClienteId == clienteId);
        if (f.ProjetoId is { } projetoId) query = query.Where(c => c.ProjetoId == projetoId);
        if (f.ContratoId is { } contratoId) query = query.Where(c => c.ContratoId == contratoId);
        if (f.AtivoId is { } ativoId) query = query.Where(c => c.AtivoId == ativoId);
        if (f.Status is { } status) query = query.Where(c => c.Status == status);
        if (f.Situacao is { } situacao) query = query.Where(c => c.Situacao == situacao);
        if (f.StatusOperacional is { } operacional) query = query.Where(c => c.StatusOperacional == operacional);
        if (f.DataInicio is { } inicio) query = query.Where(c => c.DataInicio >= inicio);
        if (f.DataFim is { } fim) query = query.Where(c => c.DataInicio <= fim); // o Node compara data_fim com a data de INÍCIO
        return query;
    }

    private IQueryable<Ativo> Ativos(DashboardFilter f)
    {
        var query = context.Ativos.IgnoreQueryFilters().AsNoTracking().Where(a => a.BusinessUnitId == f.BusinessUnitId && a.DeletedAt == null);
        // Projeto ativo (AJ-BI-02): só os Ativos com ciclo (não excluído) no Projeto.
        if (f.ProjetoAtivoId is { } ativo)
            query = query.Where(a => context.BaseInstaladaCiclos.IgnoreQueryFilters()
                .Any(c => c.AtivoId == a.Id && c.BusinessUnitId == f.BusinessUnitId && c.DeletedAt == null && c.ProjetoId == ativo));
        if (f.TipoAtivoId is { } tipo) query = query.Where(a => a.TipoAtivoId == tipo);
        if (f.FabricanteId is { } fabricante) query = query.Where(a => a.FabricanteId == fabricante);
        if (f.ModeloId is { } modelo) query = query.Where(a => a.ModeloId == modelo);
        if (f.AtivoId is { } id) query = query.Where(a => a.Id == id);
        return query;
    }

    public async Task<DashboardRaw> GetAsync(DashboardFilter f, CancellationToken cancellationToken = default)
    {
        var ciclos = Ciclos(f);
        var ativos = Ativos(f);
        var bu = f.BusinessUnitId;

        // KPIs
        var totalAtivos = await ativos.CountAsync(cancellationToken);
        var projetos = context.Projetos.IgnoreQueryFilters().Where(p => p.BusinessUnitId == bu && p.DeletedAt == null && p.Status == "ATIVO");
        var contratos = context.Contratos.IgnoreQueryFilters().Where(c => c.BusinessUnitId == bu && c.DeletedAt == null && c.Status == "ATIVO");
        var clientes = context.Clientes.IgnoreQueryFilters().Where(c => c.BusinessUnitId == bu && c.DeletedAt == null && c.Status == "ATIVO");
        if (f.ProjetoAtivoId is { } projetoAtivo)
        {
            // Projeto ativo (AJ-BI-02): o próprio Projeto, os Contratos dele e os Clientes com Vínculo de Cliente Ativo nele.
            projetos = projetos.Where(p => p.Id == projetoAtivo);
            contratos = contratos.Where(c => c.ProjetoId == projetoAtivo);
            clientes = clientes.Where(c => context.VinculosClientes.IgnoreQueryFilters()
                .Any(v => v.ClienteId == c.Id && v.BusinessUnitId == bu && v.ProjetoId == projetoAtivo && v.Status == VinculoClienteStatus.Ativo));
        }
        var projetosAtivos = await projetos.CountAsync(cancellationToken);
        var contratosAtivos = await contratos.CountAsync(cancellationToken);
        var clientesAtivos = await clientes.CountAsync(cancellationToken);
        var ciclosAtivos = await ciclos.CountAsync(c => c.Status == CicloStatus.Ativo, cancellationToken); // D-15: pelo STATUS
        var ciclosEncerrados = await ciclos.CountAsync(c => c.Situacao == CicloSituacao.Encerrado, cancellationToken);
        var ciclosEmDevolucao = await ciclos.CountAsync(c => c.NfDevolucao != null && c.Situacao == CicloSituacao.Ativo, cancellationToken);
        var ativosEmCicloAtivo = await ciclos.Where(c => c.Situacao == CicloSituacao.Ativo).Select(c => c.AtivoId).Distinct().CountAsync(cancellationToken);
        var ativosEncerrados = await ciclos.Where(c => c.Situacao == CicloSituacao.Encerrado).Select(c => c.AtivoId).Distinct().CountAsync(cancellationToken);
        var periodos = await ciclos.Where(c => c.Situacao == CicloSituacao.Encerrado && c.DataFim != null)
            .Select(c => new { c.DataInicio, c.DataFim }).ToListAsync(cancellationToken);
        var valorAmortizacao = await ciclos.Where(c => c.Situacao == CicloSituacao.Ativo).SumAsync(c => c.ValorAmortizacao ?? 0m, cancellationToken);
        var saldoResidual = await ciclos.Where(c => c.Situacao == CicloSituacao.Ativo).SumAsync(c => c.SaldoResidual ?? 0m, cancellationToken);

        // Distribuições
        var ativosPorStatus = (await ativos.GroupBy(a => a.Status).Select(g => new { g.Key, Total = g.Count() }).ToListAsync(cancellationToken))
            .Select(r => ((string?)r.Key, r.Total));
        var ciclosPorStatus = (await ciclos.GroupBy(c => c.Status).Select(g => new { g.Key, Total = g.Count() }).ToListAsync(cancellationToken))
            .Select(r => ((string?)r.Key, r.Total));
        var ciclosPorOperacional = (await ciclos.GroupBy(c => c.StatusOperacional).Select(g => new { g.Key, Total = g.Count() }).ToListAsync(cancellationToken))
            .Select(r => ((string?)r.Key, r.Total));
        var ativosPorTipo = (await (from a in ativos
                                    join t in context.TiposAtivo.IgnoreQueryFilters().Where(t => t.DeletedAt == null) on a.TipoAtivoId equals (int?)t.Id into ts
                                    from t in ts.DefaultIfEmpty()
                                    group a by t == null ? null : t.Nome into g
                                    select new { g.Key, Total = g.Count() }).ToListAsync(cancellationToken))
            .Select(r => ((string?)r.Key, r.Total));
        var ativosPorFabricante = (await (from a in ativos
                                          join fa in context.Fabricantes.IgnoreQueryFilters().Where(x => x.DeletedAt == null) on a.FabricanteId equals (int?)fa.Id into fs
                                          from fa in fs.DefaultIfEmpty()
                                          group a by fa == null ? null : fa.Nome into g
                                          select new { g.Key, Total = g.Count() }).ToListAsync(cancellationToken))
            .Select(r => ((string?)r.Key, r.Total));
        var ciclosPorProjeto = (await (from c in ciclos
                                       join p in context.Projetos.IgnoreQueryFilters().Where(p => p.DeletedAt == null) on c.ProjetoId equals (int?)p.Id into ps
                                       from p in ps.DefaultIfEmpty()
                                       group c by p == null ? null : p.NomeProjeto into g
                                       select new { g.Key, Total = g.Count() }).ToListAsync(cancellationToken))
            .Select(r => ((string?)r.Key, r.Total));

        // Alertas
        var emDevolucao = await (from c in ciclos
                                 where c.NfDevolucao != null && c.Situacao == CicloSituacao.Ativo
                                 join a in context.Ativos.IgnoreQueryFilters() on c.AtivoId equals a.Id into atv
                                 from a in atv.DefaultIfEmpty()
                                 join cl in context.Clientes.IgnoreQueryFilters() on c.ClienteId equals (int?)cl.Id into cls
                                 from cl in cls.DefaultIfEmpty()
                                 orderby c.Id
                                 select new AtivoEmDevolucaoDto(c.Id, c.CicloCodigo, c.Situacao, c.NfDevolucao, a == null ? null : a.Descricao,
                                     cl == null ? null : cl.RazaoSocial))
            .Take(AlertLimit).ToListAsync(cancellationToken);
        var semVinculo = await (from c in ciclos
                                where c.Situacao == CicloSituacao.Ativo && (c.ClienteId == null || c.ProjetoId == null || c.ContratoId == null)
                                join a in context.Ativos.IgnoreQueryFilters() on c.AtivoId equals a.Id into atv
                                from a in atv.DefaultIfEmpty()
                                orderby c.Id
                                select new CicloSemVinculoDto(c.Id, c.CicloCodigo, c.Situacao, c.ClienteId, c.ProjetoId, c.ContratoId, a == null ? null : a.Descricao))
            .Take(AlertLimit).ToListAsync(cancellationToken);
        var inconsistentes = await (from c in ciclos
                                    where c.Situacao == CicloSituacao.Ativo
                                    join a in context.Ativos.IgnoreQueryFilters() on c.AtivoId equals a.Id
                                    where a.Status != "ATIVO" && a.DeletedAt == null
                                    orderby c.Id
                                    select new AtivoComInconsistenciaDto(c.Id, c.CicloCodigo, c.Situacao, a.Descricao, a.Status))
            .Take(AlertLimit).ToListAsync(cancellationToken);

        // Recentes
        var ciclosRecentes = await (from c in ciclos
                                    join a in context.Ativos.IgnoreQueryFilters() on c.AtivoId equals a.Id into atv
                                    from a in atv.DefaultIfEmpty()
                                    orderby c.UpdatedAt descending, c.Id descending
                                    select new CicloRecenteDto(c.Id, c.CicloCodigo, c.Situacao, c.Status, c.UpdatedAt, c.CreatedAt, a == null ? null : a.Descricao))
            .Take(RecentLimit).ToListAsync(cancellationToken);
        var ativosRecentes = await ativos.OrderByDescending(a => a.UpdatedAt).ThenByDescending(a => a.Id)
            .Select(a => new AtivoRecenteDto(a.Id, a.Descricao, a.Status, a.NumeroSerie, a.UpdatedAt, a.CreatedAt))
            .Take(RecentLimit).ToListAsync(cancellationToken);

        return new DashboardRaw(totalAtivos, projetosAtivos, contratosAtivos, clientesAtivos, ciclosAtivos, ciclosEncerrados, ciclosEmDevolucao,
            ativosEmCicloAtivo, ativosEncerrados,
            periodos.Select(p => (p.DataFim!.Value.Date - p.DataInicio.Date).Days).ToList(),
            valorAmortizacao, saldoResidual,
            ByTotal(ativosPorStatus), ByTotal(ciclosPorStatus), ByTotal(ciclosPorOperacional), ByTotal(ativosPorTipo), ByTotal(ativosPorFabricante),
            ByTotal(ciclosPorProjeto),
            emDevolucao, semVinculo, inconsistentes, ciclosRecentes, ativosRecentes);
    }

    /// <summary><c>ORDER BY total DESC</c> (empate: pela chave, nulo primeiro).</summary>
    private static IReadOnlyList<(string? Chave, int Total)> ByTotal(IEnumerable<(string? Chave, int Total)> rows) =>
        rows.OrderByDescending(r => r.Total).ThenBy(r => r.Chave, StringComparer.Ordinal).ToList();
}
