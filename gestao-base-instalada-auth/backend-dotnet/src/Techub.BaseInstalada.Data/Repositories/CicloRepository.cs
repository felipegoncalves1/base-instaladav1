using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Filiais;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Ciclos da Base Instalada (consultas do BaseInstaladaService, TransicaoController, CicloLoteService e LookupController do Node).
/// As leituras reproduzem as junções do Node: ativo, cliente (a loja — AJ-BI-01: a Localidade saiu), projeto e contrato sem olhar
/// <c>deleted_at</c>; filial, ciclo substituído e o ativo dele só se não excluídos. Como o <c>IgnoreQueryFilters</c> vale para a consulta
/// inteira (ADR-017), essas consultas ignoram os filtros globais e conferem BU e <c>deleted_at</c> do ciclo à mão. As
/// gravações usam os filtros globais (BU ativa, sem excluídos).
/// </summary>
public sealed class CicloRepository(BaseInstaladaDbContext context) : ICicloRepository
{
    private const string Entity = "base_instalada_ciclos";
    private static readonly string[] BusinessUnit = [TechubDbContext.BusinessUnitFilter];

    /// <summary>Linha intermediária (inicializador de membros: o EF compõe filtros e ordenação depois desta projeção).</summary>
    private sealed class Row
    {
        public BaseInstaladaCiclo C { get; init; } = null!;
        public Ativo? A { get; init; }
        public Fabricante? Fab { get; init; }
        public ModeloAtivo? Mod { get; init; }
        public Cliente? Cli { get; init; }
        public Projeto? P { get; init; }
        public Contrato? Ct { get; init; }
        public Filial? Fil { get; init; }
        public BaseInstaladaCiclo? Sub { get; init; }
        public Ativo? ASub { get; init; }
        /// <summary>Bloco B11 (ABI-13): o Aditivo do ciclo.</summary>
        public Contrato? Ad { get; init; }
        /// <summary>Bloco B11 (ABI-10): os pontos do painel "Conferência para o OE" (só na listagem).</summary>
        public int Pendencias { get; init; }
    }

    private IQueryable<Row> Joined(int businessUnitId) =>
        from c in context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking()
        where c.BusinessUnitId == businessUnitId && c.DeletedAt == null
        join a in context.Ativos.IgnoreQueryFilters() on c.AtivoId equals a.Id into ativos
        from a in ativos.DefaultIfEmpty()
        join fab in context.Fabricantes.IgnoreQueryFilters() on a.FabricanteId equals (int?)fab.Id into fabs
        from fab in fabs.DefaultIfEmpty()
        join mod in context.ModelosAtivo.IgnoreQueryFilters() on a.ModeloId equals (int?)mod.Id into mods
        from mod in mods.DefaultIfEmpty()
        join cli in context.Clientes.IgnoreQueryFilters() on c.ClienteId equals (int?)cli.Id into clis
        from cli in clis.DefaultIfEmpty()
        join p in context.Projetos.IgnoreQueryFilters() on c.ProjetoId equals (int?)p.Id into ps
        from p in ps.DefaultIfEmpty()
        join ct in context.Contratos.IgnoreQueryFilters() on c.ContratoId equals (int?)ct.Id into cts
        from ct in cts.DefaultIfEmpty()
        join fil in context.Filiais.IgnoreQueryFilters().Where(f => f.DeletedAt == null) on c.FilialSaidaId equals (int?)fil.Id into fils
        from fil in fils.DefaultIfEmpty()
        join sub in context.BaseInstaladaCiclos.IgnoreQueryFilters().Where(s => s.DeletedAt == null) on c.CicloSubstitutoId equals (int?)sub.Id into subs
        from sub in subs.DefaultIfEmpty()
        join aSub in context.Ativos.IgnoreQueryFilters().Where(x => x.DeletedAt == null) on (int?)sub.AtivoId equals (int?)aSub.Id into aSubs
        from aSub in aSubs.DefaultIfEmpty()
        join ad in context.Contratos.IgnoreQueryFilters() on c.AditivoId equals (int?)ad.Id into ads
        from ad in ads.DefaultIfEmpty()
        select new Row { C = c, A = a, Fab = fab, Mod = mod, Cli = cli, P = p, Ct = ct, Fil = fil, Sub = sub, ASub = aSub, Ad = ad };

    /// <summary>
    /// Bloco B11 (ABI-10, com a verificação da ABI-13): os pontos do painel "Conferência para o OE" contados em SQL — as mesmas regras de
    /// <see cref="CicloConferenciaOe.Avaliar"/> (ciclo final sem pendência; "de Ativo em diante" = Ativo, Em movimentação, Em processo de devolução e
    /// Devolvido). A equivalência com o painel é conferida nos testes (InMemory e SQL Server).
    /// </summary>
    private IQueryable<Row> ComPendencias(IQueryable<Row> query, DateTime hoje)
    {
        var dia = hoje.Date;
        var vigentes = CicloStatus.Vigentes.ToList();
        var deAtivo = CicloStatus.DeAtivoEmDiante.ToList();
        return query.Select(r => new Row
        {
            C = r.C, A = r.A, Fab = r.Fab, Mod = r.Mod, Cli = r.Cli, P = r.P, Ct = r.Ct, Fil = r.Fil, Sub = r.Sub, ASub = r.ASub, Ad = r.Ad,
            Pendencias = r.C.Status == CicloStatus.Encerrado || r.C.Status == CicloStatus.Cancelado ? 0 :
                (deAtivo.Contains(r.C.Status) && r.C.ContratoId == null ? 1 : 0)
                + (deAtivo.Contains(r.C.Status) && r.C.ClienteId == null ? 1 : 0)
                + (deAtivo.Contains(r.C.Status) && r.C.ClienteId != null && r.Cli != null
                   && (r.Cli.CodigoTerceiros == null || r.Cli.CodigoTerceiros.Trim() == "") ? 1 : 0)
                + (r.C.ClienteId != null && r.C.ProjetoId != null
                   && !context.VinculosClientes.IgnoreQueryFilters().Any(v => v.ClienteId == r.C.ClienteId && v.ProjetoId == r.C.ProjetoId
                       && (v.ContratoId == null || v.ContratoId == r.C.ContratoId) && !v.EncerradoAntesDoInicio
                       && v.VigenciaInicial <= dia && (v.VigenciaFinal == null || v.VigenciaFinal >= dia)) ? 1 : 0)
                + (deAtivo.Contains(r.C.Status) && (r.A == null || r.A.NumeroSerie == null || r.A.NumeroSerie.Trim() == "") ? 1 : 0)
                + (deAtivo.Contains(r.C.Status) && r.C.DataAtivacao == null ? 1 : 0)
                + ((r.C.DataAtivacao != null && r.C.DataNfSaida != null && r.C.DataAtivacao < r.C.DataNfSaida)
                   || (r.C.DataAtivacao != null && r.C.DataDevolucao != null && r.C.DataDevolucao < r.C.DataAtivacao)
                   || (r.C.DataAtivacao != null && r.C.DataEncerramento != null && r.C.DataEncerramento < r.C.DataAtivacao)
                   || r.C.DataNfSaida > dia || r.C.DataAtivacao > dia || r.C.DataDevolucao > dia || r.C.DataEncerramento > dia ? 1 : 0)
                + (r.C.ContratoId != null && r.Ct != null
                   && (r.Ct.Status != ContratoStatus.Ativo || r.Ct.DeletedAt != null || (r.Ct.DataFim != null && r.Ct.DataFim < dia)) ? 1 : 0)
                + (r.C.ClienteId != null && r.Cli != null && r.Cli.Status == ClienteStatus.Inativo ? 1 : 0)
                + (r.A != null && r.A.Status == AtivoStatus.Baixado ? 1 : 0)
                + (vigentes.Contains(r.C.Status)
                   && context.BaseInstaladaCiclos.IgnoreQueryFilters().Any(o => o.AtivoId == r.C.AtivoId && o.Id != r.C.Id && o.DeletedAt == null
                       && vigentes.Contains(o.Status)) ? 1 : 0)
                + ((r.C.ContratoId != null && r.Ct != null && r.Ct.Tipo == ContratoTipo.Aditivo && r.Ct.ContratoPaiId == null)
                   || (r.C.AditivoId != null && r.Ad != null && r.Ad.ContratoPaiId == null) ? 1 : 0),
        });
    }

    /// <summary>Filtros do listCiclos/listCiclosPorAtivo (a mesma busca nos dois).</summary>
    private static IQueryable<Row> Apply(IQueryable<Row> query, CicloListFilter f)
    {
        if (f.RestrictToProjetoIds is { } allowed) query = query.Where(r => r.C.ProjetoId == null || allowed.Contains(r.C.ProjetoId.Value));
        if (f.Status is { } status) query = query.Where(r => r.C.Status == status);
        if (f.Situacao is { } situacao) query = query.Where(r => r.C.Situacao == situacao);
        if (f.StatusOperacional is { } operacional) query = query.Where(r => r.C.StatusOperacional == operacional);
        if (f.AtivoId is { } ativoId) query = query.Where(r => r.C.AtivoId == ativoId);
        if (f.ClienteId is { } clienteId) query = query.Where(r => r.C.ClienteId == clienteId);
        if (f.ProjetoId is { } projetoId) query = query.Where(r => r.C.ProjetoId == projetoId);
        if (f.ContratoId is { } contratoId) query = query.Where(r => r.C.ContratoId == contratoId);
        if (f.DataInicio is { } inicio) query = query.Where(r => r.C.DataInicio >= inicio);
        if (f.DataFim is { } fim) query = query.Where(r => r.C.DataFim != null && r.C.DataFim <= fim);
        if (f.CicloCodigo is { } codigo)
        {
            var pattern = $"%{codigo}%";
            query = query.Where(r => EF.Functions.Like(r.C.CicloCodigo, pattern));
        }
        if (f.NumeroSerie is { } serie)
        {
            var pattern = $"%{serie}%";
            query = query.Where(r => r.A != null && r.A.NumeroSerie != null && EF.Functions.Like(r.A.NumeroSerie, pattern));
        }
        if (f.Patrimonio is { } patrimonio)
        {
            var pattern = $"%{patrimonio}%";
            query = query.Where(r => r.A != null && r.A.Patrimonio != null && EF.Functions.Like(r.A.Patrimonio, pattern));
        }
        // Filtros fiscais (só a listagem os recebe)
        if (f.NfSaida is { } nf)
        {
            var pattern = $"%{nf}%";
            query = query.Where(r => r.C.NfSaida != null && EF.Functions.Like(r.C.NfSaida, pattern));
        }
        if (f.NfSaidaSerie is { } serieNf)
        {
            var pattern = $"%{serieNf}%";
            query = query.Where(r => r.C.NfSaidaSerie != null && EF.Functions.Like(r.C.NfSaidaSerie, pattern));
        }
        if (f.FilialId is { } filialId) query = query.Where(r => r.C.FilialSaidaId == filialId);
        if (f.ChaveAcesso is { } chave)
        {
            var pattern = $"%{chave}%";
            query = query.Where(r => r.C.ChaveAcessoNfSaida != null && EF.Functions.Like(r.C.ChaveAcessoNfSaida, pattern));
        }
        if (f.Search is { } search)
        {
            // Busca única do cabeçalho de filtros — a mesma na lista plana, na exportação e no agrupado por ativo (o Node não olhava a loja, o
            // Projeto e o Contrato no agrupado; as junções já existem em Joined, então o agrupado passou a cobrir o mesmo que a lista).
            var pattern = $"%{search}%";
            query = query.Where(r => EF.Functions.Like(r.C.CicloCodigo, pattern)
                                     || (r.A != null && EF.Functions.Like(r.A.Descricao, pattern))
                                     || (r.A != null && r.A.NumeroSerie != null && EF.Functions.Like(r.A.NumeroSerie, pattern))
                                     || (r.A != null && r.A.NumeroSerieLogico != null && EF.Functions.Like(r.A.NumeroSerieLogico, pattern))
                                     || (r.A != null && r.A.Patrimonio != null && EF.Functions.Like(r.A.Patrimonio, pattern))
                                     || (r.A != null && r.A.CodigoTerceiros != null && EF.Functions.Like(r.A.CodigoTerceiros, pattern))
                                     || (r.Mod != null && EF.Functions.Like(r.Mod.Nome, pattern))
                                     || (r.Fab != null && EF.Functions.Like(r.Fab.Nome, pattern))
                                     || (r.Cli != null && EF.Functions.Like(r.Cli.RazaoSocial, pattern))
                                     || (r.Cli != null && r.Cli.NomeFantasia != null && EF.Functions.Like(r.Cli.NomeFantasia, pattern))
                                     || (r.Cli != null && r.Cli.CodigoTerceiros != null && EF.Functions.Like(r.Cli.CodigoTerceiros, pattern))
                                     || (r.P != null && EF.Functions.Like(r.P.CodigoProjeto, pattern))
                                     || (r.P != null && EF.Functions.Like(r.P.NomeProjeto, pattern))
                                     || (r.Ct != null && EF.Functions.Like(r.Ct.NumeroContrato, pattern)));
        }
        return query;
    }

    // ── Leitura ──────────────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<(IReadOnlyList<CicloListItemDto> Items, int Total)> ListAsync(CicloListFilter filter, CancellationToken cancellationToken = default)
    {
        var query = ComPendencias(Apply(Joined(filter.BusinessUnitId), filter),
            filter.Hoje == default ? DateTime.Today : filter.Hoje);
        if (filter.PendenciaOe) query = query.Where(r => r.Pendencias > 0);
        var total = await query.CountAsync(cancellationToken);
        var ordered = filter.Sort switch
        {
            "status" => query.OrderBy(r => r.C.Status),
            "situacao" => query.OrderBy(r => r.C.Situacao),
            "data_inicio" => query.OrderBy(r => r.C.DataInicio),
            "data_fim" => query.OrderBy(r => r.C.DataFim),
            "created_at" => query.OrderBy(r => r.C.CreatedAt),
            "ativo_id" => query.OrderBy(r => r.C.AtivoId),
            "cliente_id" => query.OrderBy(r => r.C.ClienteId),
            "projeto_id" => query.OrderBy(r => r.C.ProjetoId),
            "contrato_id" => query.OrderBy(r => r.C.ContratoId),
            _ => query.OrderBy(r => r.C.CicloCodigo),
        };
        var items = await ordered.ThenBy(r => r.C.Id).Skip(filter.Offset).Take(filter.Limit)
            .Select(r => new CicloListItemDto(
                r.C.Id, r.C.BusinessUnitId, r.C.CicloCodigo, r.C.AtivoId, r.C.ClienteId, r.C.ProjetoId, r.C.ContratoId,
                r.C.IdPricing, r.C.NumeroSerialLogico, r.C.Status, r.C.StatusOperacional, r.C.Situacao,
                r.C.Monitoramento ? "SIM" : "NAO", r.C.MotivoMonitoramento, r.C.TrocaTecnica ? "SIM" : "NAO", r.C.CicloSubstitutoId,
                r.C.DataInicio, r.C.DataFim, r.C.CreatedAt, r.C.UpdatedAt,
                r.C.NfSaida, r.C.ParcelaTotal, r.C.ParcelaAtual, r.C.ValorAmortizacao,
                r.A == null ? null : r.A.Descricao, r.A == null ? null : r.A.NumeroSerie, r.A == null ? null : r.A.Patrimonio,
                r.Fab == null ? null : r.Fab.Nome, r.Mod == null ? null : r.Mod.Nome,
                r.Cli == null ? null : r.Cli.RazaoSocial,
                r.P == null ? null : r.P.CodigoProjeto, r.P == null ? null : r.P.NomeProjeto,
                r.Ct == null ? null : r.Ct.NumeroContrato, r.Ct == null ? null : r.Ct.Tipo,
                r.Cli == null ? null : r.Cli.NomeFantasia, r.Cli == null ? null : r.Cli.CodigoTerceiros,
                r.Cli == null ? null : r.Cli.Cidade, r.Cli == null ? null : r.Cli.Uf,
                r.Sub == null ? null : r.Sub.CicloCodigo, r.ASub == null ? null : r.ASub.Descricao, r.ASub == null ? null : r.ASub.NumeroSerie)
            {
                AditivoId = r.C.AditivoId,
                NumeroAditivo = r.Ad == null ? null : r.Ad.NumeroContrato,
                PendenciasOe = r.Pendencias,
            })
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<CicloDetailDto?> GetDetailAsync(int id, int businessUnitId, CancellationToken cancellationToken = default) =>
        Joined(businessUnitId).Where(r => r.C.Id == id)
            .Select(r => new CicloDetailDto(
                r.C.Id, r.C.BusinessUnitId, r.C.CicloCodigo, r.C.AtivoId, r.C.ClienteId, r.C.ProjetoId, r.C.ContratoId,
                r.C.IdPricing, r.C.NumeroSerialLogico, r.C.Status, r.C.StatusOperacional, r.C.Situacao,
                r.C.Monitoramento ? "SIM" : "NAO", r.C.MotivoMonitoramento,
                r.C.NfSaida, r.C.NfSaidaSerie, r.C.FilialSaidaId, r.C.DataNfSaida, r.C.ChaveAcessoNfSaida, r.C.ObservacaoFiscal,
                r.C.XmlNf, r.C.NfDevolucao, r.C.TrocaTecnica ? "SIM" : "NAO", r.C.CicloSubstitutoId, r.C.Observacao, r.C.Localizacao,
                r.C.ValorAmortizacao, r.C.ParcelaTotal, r.C.ParcelaAtual, r.C.SaldoResidual,
                r.C.DataInicio, r.C.DataFim, r.C.CreatedAt, r.C.UpdatedAt,
                r.A == null ? null : r.A.Descricao, r.A == null ? null : r.A.NumeroSerie, r.A == null ? null : r.A.Patrimonio,
                r.A == null ? null : r.A.Status, r.A == null ? null : r.A.CodigoTerceiros,
                r.Fab == null ? null : r.Fab.Nome, r.Mod == null ? null : r.Mod.Nome,
                r.Cli == null ? null : r.Cli.RazaoSocial, r.Cli == null ? null : r.Cli.Cnpj, r.Cli == null ? null : r.Cli.CodigoTerceiros,
                r.P == null ? null : r.P.CodigoProjeto, r.P == null ? null : r.P.NomeProjeto, r.P == null ? null : r.P.Status,
                r.Ct == null ? null : r.Ct.NumeroContrato, r.Ct == null ? null : r.Ct.Tipo, r.Ct == null ? null : r.Ct.Status,
                r.Cli == null ? null : r.Cli.NomeFantasia, r.Cli == null ? null : r.Cli.Cidade, r.Cli == null ? null : r.Cli.Uf,
                r.Fil == null ? null : r.Fil.Codigo, r.Fil == null ? null : r.Fil.Nome, r.Fil == null ? null : r.Fil.Status,
                r.Sub == null ? null : r.Sub.CicloCodigo, r.ASub == null ? null : r.ASub.Descricao, r.ASub == null ? null : r.ASub.NumeroSerie,
                // NF de devolução e a filial de entrada (AJ-BI-03: a já gravada aparece mesmo Inativa, com a situação)
                r.C.NfDevolucaoNumero, r.C.NfDevolucaoSerie, r.C.NfDevolucaoDataEmissao, r.C.NfDevolucaoChaveAcesso, r.C.NfDevolucaoXml,
                r.C.NfDevolucaoFilialEntradaId,
                context.Filiais.IgnoreQueryFilters().Where(f => f.Id == r.C.NfDevolucaoFilialEntradaId && f.DeletedAt == null).Select(f => f.Codigo).FirstOrDefault(),
                context.Filiais.IgnoreQueryFilters().Where(f => f.Id == r.C.NfDevolucaoFilialEntradaId && f.DeletedAt == null).Select(f => f.Nome).FirstOrDefault(),
                context.Filiais.IgnoreQueryFilters().Where(f => f.Id == r.C.NfDevolucaoFilialEntradaId && f.DeletedAt == null).Select(f => f.Status).FirstOrDefault(),
                r.C.NfDevolucaoObservacao)
            {
                AditivoId = r.C.AditivoId,
                NumeroAditivo = r.Ad == null ? null : r.Ad.NumeroContrato,
                DataAtivacao = r.C.DataAtivacao,
                // Bloco B12 (ABI-08/ABI-09/ABI-17): a origem (com o código) e o substituto da troca técnica (o ciclo novo não Cancelado).
                CicloOrigemId = r.C.CicloOrigemId,
                CicloOrigemCodigo = context.BaseInstaladaCiclos.IgnoreQueryFilters().Where(o => o.Id == r.C.CicloOrigemId).Select(o => o.CicloCodigo).FirstOrDefault(),
                MotivoMovimentacao = r.C.MotivoMovimentacao,
                DataSaidaLocalidadeOrigem = r.C.DataSaidaLocalidadeOrigem,
                SubstituidoPorId = context.BaseInstaladaCiclos.IgnoreQueryFilters()
                    .Where(s => s.CicloSubstitutoId == r.C.Id && s.Id != r.C.Id && s.DeletedAt == null && s.Status != CicloStatus.Cancelado)
                    .OrderByDescending(s => s.Id).Select(s => (int?)s.Id).FirstOrDefault(),
                SubstituidoPorCodigo = context.BaseInstaladaCiclos.IgnoreQueryFilters()
                    .Where(s => s.CicloSubstitutoId == r.C.Id && s.Id != r.C.Id && s.DeletedAt == null && s.Status != CicloStatus.Cancelado)
                    .OrderByDescending(s => s.Id).Select(s => s.CicloCodigo).FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);

    public Task<int> GetVersionAsync(int id, CancellationToken cancellationToken = default) =>
        context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking().Where(c => c.Id == id).Select(c => c.Version).FirstOrDefaultAsync(cancellationToken);

    public Task<CicloResumoRow?> FindResumoAsync(int id, int businessUnitId, CancellationToken cancellationToken = default) =>
        context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.Id == id && c.BusinessUnitId == businessUnitId && c.DeletedAt == null)
            .Select(c => new CicloResumoRow(c.Id, c.CicloCodigo, c.ProjetoId, c.Status, c.Situacao, c.DataInicio, c.DataFim, c.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Trilha do ciclo: <c>COALESCE(u.name, 'Sistema')</c>, usuários sem filtro (quem saiu continua com o nome).</summary>
    private IQueryable<AuditJoin> Audit(int cicloId) =>
        from a in context.AuditLogs.AsNoTracking()
        where a.Entity == Entity && a.RecordId == cicloId
        join u in context.Users.IgnoreQueryFilters() on a.ActorUserId equals (int?)u.Id into users
        from u in users.DefaultIfEmpty()
        select new AuditJoin { Id = a.Id, Action = a.Action, Result = a.Result, CreatedAt = a.CreatedAt, Usuario = u == null ? "Sistema" : u.Name,
            OldValues = a.OldValues, NewValues = a.NewValues };

    private sealed class AuditJoin
    {
        public int Id { get; init; }
        public string Action { get; init; } = string.Empty;
        public string Result { get; init; } = string.Empty;
        public DateTime? CreatedAt { get; init; }
        public string Usuario { get; init; } = string.Empty;
        public string? OldValues { get; init; }
        public string? NewValues { get; init; }
    }

    private static CicloAuditRow ToRow(AuditJoin a) => new(a.Id, a.Action, a.Result, a.CreatedAt, a.Usuario, a.OldValues, a.NewValues);

    public async Task<IReadOnlyList<CicloAuditRow>> ListAuditAsync(int cicloId, bool ascending, int offset, int limit,
        CancellationToken cancellationToken = default)
    {
        var query = Audit(cicloId);
        var ordered = ascending ? query.OrderBy(a => a.CreatedAt).ThenBy(a => a.Id) : query.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id);
        return (await ordered.Skip(offset).Take(limit).ToListAsync(cancellationToken)).Select(ToRow).ToList();
    }

    public Task<int> CountAuditAsync(int cicloId, CancellationToken cancellationToken = default) =>
        context.AuditLogs.CountAsync(a => a.Entity == Entity && a.RecordId == cicloId, cancellationToken);

    public async Task<IReadOnlyList<CicloAuditRow>> ListTimelineAuditAsync(int cicloId, IReadOnlyCollection<string> actions,
        CancellationToken cancellationToken = default)
    {
        var list = actions.ToList();
        return (await Audit(cicloId).Where(a => a.Result == "SUCCESS" && list.Contains(a.Action))
            .OrderBy(a => a.CreatedAt).ThenBy(a => a.Id).ToListAsync(cancellationToken)).Select(ToRow).ToList();
    }

    public async Task<(IReadOnlyList<int> AtivoIds, int Total)> PageAtivoIdsAsync(CicloListFilter filter, CancellationToken cancellationToken = default)
    {
        var ids = Apply(Joined(filter.BusinessUnitId), filter).Select(r => r.C.AtivoId).Distinct();
        var total = await ids.CountAsync(cancellationToken);
        var page = await ids.OrderBy(id => id).Skip(filter.Offset).Take(filter.Limit).ToListAsync(cancellationToken);
        return (page, total);
    }

    public async Task<IReadOnlyList<AtivoDoGrupoRow>> ListAtivosDoGrupoAsync(IReadOnlyCollection<int> ativoIds, CancellationToken cancellationToken = default)
    {
        var ids = ativoIds.ToList();
        return await (from a in context.Ativos.IgnoreQueryFilters().AsNoTracking()
                      where ids.Contains(a.Id)
                      join ta in context.TiposAtivo.IgnoreQueryFilters().Where(t => t.DeletedAt == null) on a.TipoAtivoId equals (int?)ta.Id into tas
                      from ta in tas.DefaultIfEmpty()
                      join f in context.Fabricantes.IgnoreQueryFilters().Where(x => x.DeletedAt == null) on a.FabricanteId equals (int?)f.Id into fs
                      from f in fs.DefaultIfEmpty()
                      join ma in context.ModelosAtivo.IgnoreQueryFilters().Where(m => m.DeletedAt == null) on a.ModeloId equals (int?)ma.Id into mas
                      from ma in mas.DefaultIfEmpty()
                      select new AtivoDoGrupoRow(a.Id, a.Descricao, a.NumeroSerie, a.NumeroSerieLogico, a.Patrimonio, a.Status,
                          ta == null ? null : ta.Nome, f == null ? null : f.Nome, ma == null ? null : ma.Nome))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CicloDoAtivoDto>> ListCiclosDosAtivosAsync(IReadOnlyCollection<int> ativoIds, int businessUnitId,
        int? somenteDoProjetoId = null, CancellationToken cancellationToken = default)
    {
        var ids = ativoIds.ToList();
        var query = Joined(businessUnitId).Where(r => ids.Contains(r.C.AtivoId));
        if (somenteDoProjetoId is { } projetoId) query = query.Where(r => r.C.ProjetoId == projetoId);
        return await query
            .OrderBy(r => r.C.AtivoId).ThenByDescending(r => r.C.DataInicio).ThenByDescending(r => r.C.Id)
            .Select(r => new CicloDoAtivoDto(
                r.C.Id, r.C.CicloCodigo, r.C.AtivoId, r.C.Status, r.C.StatusOperacional, r.C.Situacao,
                r.C.Monitoramento ? "SIM" : "NAO", r.C.TrocaTecnica ? "SIM" : "NAO", r.C.NfSaida, r.C.NfDevolucao,
                r.C.ValorAmortizacao, r.C.ParcelaTotal, r.C.ParcelaAtual, r.C.SaldoResidual, r.C.DataInicio, r.C.DataFim,
                r.C.ClienteId, r.C.ProjetoId, r.C.ContratoId, r.C.CicloSubstitutoId, r.C.Observacao,
                r.C.CreatedAt, r.C.UpdatedAt,
                r.Cli == null ? null : r.Cli.RazaoSocial,
                r.P == null ? null : r.P.CodigoProjeto, r.P == null ? null : r.P.NomeProjeto,
                r.Ct == null ? null : r.Ct.NumeroContrato, r.Ct == null ? null : r.Ct.Tipo,
                r.Cli == null ? null : r.Cli.NomeFantasia, r.Cli == null ? null : r.Cli.CodigoTerceiros,
                r.Cli == null ? null : r.Cli.Cidade, r.Cli == null ? null : r.Cli.Uf,
                r.Sub == null ? null : r.Sub.CicloCodigo, r.ASub == null ? null : r.ASub.Descricao, r.ASub == null ? null : r.ASub.NumeroSerie)
            {
                AditivoId = r.C.AditivoId,
                NumeroAditivo = r.Ad == null ? null : r.Ad.NumeroContrato,
                DataAtivacao = r.C.DataAtivacao,
                CicloOrigemId = r.C.CicloOrigemId,
                MotivoMovimentacao = r.C.MotivoMovimentacao,
                DataSaidaLocalidadeOrigem = r.C.DataSaidaLocalidadeOrigem,
            })
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Contagem por ciclo (cada ciclo uma vez — o <c>COUNT(DISTINCT c.id)</c> que o Node passou a usar em 29/11, porque a junção
    /// com os clientes vinculados repetia cada ciclo); aqui os clientes vêm à parte em <see cref="ListProjetoClientesAsync"/>.
    /// </summary>
    public async Task<IReadOnlyList<ProjetoComAtivosRow>> ListProjetosComAtivosAsync(int businessUnitId, IReadOnlyCollection<int>? restrictToProjetoIds,
        CancellationToken cancellationToken = default)
    {
        var encerrados = CicloStatus.Encerrados.ToList();
        var query = from c in context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking()
                    where c.DeletedAt == null && !encerrados.Contains(c.Status)
                    join p in context.Projetos.IgnoreQueryFilters() on c.ProjetoId equals (int?)p.Id
                    where p.BusinessUnitId == businessUnitId && p.DeletedAt == null
                    select new { p.Id, p.CodigoProjeto, p.NomeProjeto, p.Status, CicloStatus = c.Status };
        if (restrictToProjetoIds is { } allowed)
        {
            var list = allowed.ToList();
            query = query.Where(x => list.Contains(x.Id));
        }
        var rows = await query
            .GroupBy(x => new { x.Id, x.CodigoProjeto, x.NomeProjeto, x.Status })
            .Select(g => new
            {
                g.Key.Id, g.Key.CodigoProjeto, g.Key.NomeProjeto, g.Key.Status,
                Pendente = g.Count(x => x.CicloStatus == CicloStatus.Pendente),
                EmImplantacao = g.Count(x => x.CicloStatus == CicloStatus.EmImplantacao),
                Ativo = g.Count(x => x.CicloStatus == CicloStatus.Ativo),
                EmProcessoDevolucao = g.Count(x => x.CicloStatus == CicloStatus.EmProcessoDevolucao),
                Total = g.Count(),
            })
            .OrderBy(x => x.NomeProjeto).ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        return rows.Select(r => new ProjetoComAtivosRow(r.Id, r.CodigoProjeto, r.NomeProjeto, r.Status, r.Pendente, r.EmImplantacao, r.Ativo,
            r.EmProcessoDevolucao, r.Total)).ToList();
    }

    public async Task<IReadOnlyList<ProjetoClienteRow>> ListProjetoClientesAsync(IReadOnlyCollection<int> projetoIds, int businessUnitId,
        CancellationToken cancellationToken = default)
    {
        var ids = projetoIds.ToList();
        return await (from v in context.VinculosClientes.IgnoreQueryFilters().AsNoTracking()
                      where ids.Contains(v.ProjetoId) && v.BusinessUnitId == businessUnitId && v.Status == VinculoClienteStatus.Ativo
                      join cl in context.Clientes.IgnoreQueryFilters() on v.ClienteId equals cl.Id
                      select new ProjetoClienteRow(v.ProjetoId, cl.Cnpj, cl.RazaoSocial))
            .ToListAsync(cancellationToken);
    }

    public Task<ProjetoResumoRow?> FindProjetoAsync(int projetoId, int businessUnitId, CancellationToken cancellationToken = default) =>
        context.Projetos.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.Id == projetoId && p.BusinessUnitId == businessUnitId && p.DeletedAt == null)
            .Select(p => new ProjetoResumoRow(p.Id, p.CodigoProjeto, p.NomeProjeto, p.Status, p.Segmento, p.DataInicio, p.DataFim, p.BusinessUnitId))
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Como o Node: ciclos, vínculos e contratos do projeto sem filtro de BU (o projeto já é da BU).</summary>
    public async Task<(ProjetoCicloStats Stats, int Clientes, int Contratos)> GetProjetoOverviewCountsAsync(int projetoId,
        CancellationToken cancellationToken = default)
    {
        var ciclos = context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking().Where(c => c.ProjetoId == projetoId && c.DeletedAt == null);
        var totalAtivos = await ciclos.Select(c => c.AtivoId).Distinct().CountAsync(cancellationToken);
        var counts = await ciclos.GroupBy(c => 1).Select(g => new
        {
            Total = g.Count(),
            Ativos = g.Count(c => c.Status == CicloStatus.Ativo),
            Pendentes = g.Count(c => c.Status == CicloStatus.Pendente),
            EmImplantacao = g.Count(c => c.Status == CicloStatus.EmImplantacao),
            EmDevolucao = g.Count(c => c.Status == CicloStatus.EmProcessoDevolucao),
            Devolvidos = g.Count(c => c.Status == CicloStatus.Devolvido),
            SemMonitoramento = g.Count(c => !c.Monitoramento && c.Situacao == CicloSituacao.Ativo),
        }).FirstOrDefaultAsync(cancellationToken);
        // AJ-BI-01: as lojas com Vínculo de Cliente Ativo no Projeto (as ligações antigas saíram).
        var clientes = await context.VinculosClientes.IgnoreQueryFilters()
            .Where(v => v.ProjetoId == projetoId && v.Status == VinculoClienteStatus.Ativo).Select(v => v.ClienteId).Distinct().CountAsync(cancellationToken);
        var contratos = await context.Contratos.IgnoreQueryFilters().CountAsync(c => c.ProjetoId == projetoId && c.DeletedAt == null, cancellationToken);
        var stats = counts is null
            ? new ProjetoCicloStats(totalAtivos, 0, 0, 0, 0, 0, 0, 0)
            : new ProjetoCicloStats(totalAtivos, counts.Total, counts.Ativos, counts.Pendentes, counts.EmImplantacao, counts.EmDevolucao,
                counts.Devolvidos, counts.SemMonitoramento);
        return (stats, clientes, contratos);
    }

    public async Task<IReadOnlyList<CicloStatusHistoryRow>> ListStatusHistoryAsync(int cicloId, int businessUnitId, CancellationToken cancellationToken = default) =>
        await (from h in context.CicloStatusHistories.IgnoreQueryFilters().AsNoTracking()
               where h.CicloId == cicloId && h.BusinessUnitId == businessUnitId
               join u in context.Users.IgnoreQueryFilters() on h.ChangedBy equals (int?)u.Id into users
               from u in users.DefaultIfEmpty()
               orderby h.ChangedAt, h.Id
               select new CicloStatusHistoryRow(h.Id, h.StatusAnterior, h.StatusNovo, h.Motivo, h.Justificativa, h.ChangedAt,
                   // CONCAT(IFNULL(u.name, ''), ' (', IFNULL(u.login, ''), ')')
                   (u == null ? "" : u.Name) + " (" + (u == null ? "" : u.Login) + ")",
                   h.MetadataJson))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<LookupItemDto<LojaCicloMeta>>> ListLojasParaCicloAsync(LojaCicloFilter filter,
        CancellationToken cancellationToken = default)
    {
        var query = context.Clientes.IgnoreQueryFilters().AsNoTracking().Where(c => c.BusinessUnitId == filter.BusinessUnitId);
        if (filter.Id is { } id) query = query.Where(c => c.Id == id);
        else
        {
            var data = filter.Data.Date;
            var projetoId = filter.ProjetoId;
            var contratoId = filter.ContratoId;
            query = query.Where(c => c.Status == ClienteStatus.Ativo
                && context.VinculosClientes.IgnoreQueryFilters().Any(v => v.ClienteId == c.Id && v.BusinessUnitId == filter.BusinessUnitId
                    && v.ProjetoId == projetoId && (v.ContratoId == null || v.ContratoId == contratoId) && !v.EncerradoAntesDoInicio
                    && v.VigenciaInicial <= data && (v.VigenciaFinal == null || v.VigenciaFinal >= data)));
            if (filter.Search is { } search)
            {
                var pattern = $"%{search}%";
                query = query.Where(c => (c.CodigoTerceiros != null && EF.Functions.Like(c.CodigoTerceiros, pattern))
                                         || (c.NomeFantasia != null && EF.Functions.Like(c.NomeFantasia, pattern))
                                         || (c.Cidade != null && EF.Functions.Like(c.Cidade, pattern)));
            }
        }
        var rows = await query.OrderBy(c => c.NomeFantasia ?? c.RazaoSocial).ThenBy(c => c.Id).Take(filter.Limit)
            .Select(c => new { c.Id, c.CodigoTerceiros, c.NomeFantasia, c.RazaoSocial, c.Cidade, c.Uf, c.Status })
            .ToListAsync(cancellationToken);
        return rows.Select(r => new LookupItemDto<LojaCicloMeta>(r.Id,
            string.Join(" — ", new[] { r.CodigoTerceiros, r.NomeFantasia ?? r.RazaoSocial, r.Cidade }.Where(s => !string.IsNullOrWhiteSpace(s))),
            new LojaCicloMeta(r.CodigoTerceiros, r.NomeFantasia, r.RazaoSocial, r.Cidade, r.Uf, r.Status))).ToList();
    }

    /// <summary>
    /// Junções sem <c>deleted_at</c>, como o Node (só o ciclo é conferido). Bloco B12 (ABI-17): só os ciclos Ativos que ainda não têm substituto (o
    /// ciclo novo Cancelado pela desistência não conta).
    /// </summary>
    public async Task<IReadOnlyList<LookupItemDto<CicloSubstituivelMeta>>> LookupSubstituiveisAsync(CicloSubstituivelFilter filter,
        CancellationToken cancellationToken = default)
    {
        var query = from c in context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking()
                    where c.BusinessUnitId == filter.BusinessUnitId && c.DeletedAt == null && c.Status == CicloStatus.Ativo && c.Situacao == CicloSituacao.Ativo
                          && !context.BaseInstaladaCiclos.IgnoreQueryFilters().Any(s => s.CicloSubstitutoId == c.Id && s.Id != c.Id && s.DeletedAt == null
                              && s.Status != CicloStatus.Cancelado)
                    join a in context.Ativos.IgnoreQueryFilters() on c.AtivoId equals a.Id into ativos
                    from a in ativos.DefaultIfEmpty()
                    join cli in context.Clientes.IgnoreQueryFilters() on c.ClienteId equals (int?)cli.Id into clis
                    from cli in clis.DefaultIfEmpty()
                    join p in context.Projetos.IgnoreQueryFilters() on c.ProjetoId equals (int?)p.Id into ps
                    from p in ps.DefaultIfEmpty()
                    join ct in context.Contratos.IgnoreQueryFilters() on c.ContratoId equals (int?)ct.Id into cts
                    from ct in cts.DefaultIfEmpty()
                    select new
                    {
                        c.Id, c.CicloCodigo, c.Status, c.Situacao, c.ProjetoId, c.ClienteId, c.AtivoId,
                        AtivoDescricao = a == null ? null : a.Descricao,
                        NumeroSerie = a == null ? null : a.NumeroSerie,
                        Patrimonio = a == null ? null : a.Patrimonio,
                        ClienteNome = cli == null ? null : cli.RazaoSocial,
                        CodigoProjeto = p == null ? null : p.CodigoProjeto,
                        NomeProjeto = p == null ? null : p.NomeProjeto,
                        NumeroContrato = ct == null ? null : ct.NumeroContrato,
                        LojaNome = cli == null ? null : cli.NomeFantasia,
                        LojaCodigo = cli == null ? null : cli.CodigoTerceiros,
                    };
        if (filter.RestrictToProjetoIds is { } allowed)
        {
            var list = allowed.ToList();
            query = query.Where(x => x.ProjetoId == null || list.Contains(x.ProjetoId.Value));
        }
        if (filter.ProjetoId is { } projetoId) query = query.Where(x => x.ProjetoId == projetoId);
        if (filter.ClienteId is { } clienteId) query = query.Where(x => x.ClienteId == clienteId);
        if (filter.AtivoId is { } ativoId) query = query.Where(x => x.AtivoId == ativoId);
        if (filter.Search is { } search)
        {
            var pattern = $"%{search}%";
            query = query.Where(x => EF.Functions.Like(x.CicloCodigo, pattern)
                                     || (x.NumeroSerie != null && EF.Functions.Like(x.NumeroSerie, pattern))
                                     || (x.Patrimonio != null && EF.Functions.Like(x.Patrimonio, pattern))
                                     || (x.AtivoDescricao != null && EF.Functions.Like(x.AtivoDescricao, pattern))
                                     || (x.ClienteNome != null && EF.Functions.Like(x.ClienteNome, pattern))
                                     || (x.CodigoProjeto != null && EF.Functions.Like(x.CodigoProjeto, pattern)));
        }
        var rows = await query.OrderByDescending(x => x.CicloCodigo).ThenByDescending(x => x.Id).Take(filter.Limit).ToListAsync(cancellationToken);
        return rows.Select(r => new LookupItemDto<CicloSubstituivelMeta>(r.Id,
            string.Join(" — ", new[] { r.CicloCodigo, r.AtivoDescricao, string.IsNullOrEmpty(r.NumeroSerie) ? null : $"SN: {r.NumeroSerie}", r.ClienteNome }
                .Where(s => !string.IsNullOrEmpty(s))),
            new CicloSubstituivelMeta(r.CicloCodigo, r.AtivoDescricao, r.NumeroSerie, r.Patrimonio, r.ClienteNome, r.CodigoProjeto, r.NomeProjeto,
                r.NumeroContrato, NomeDaLoja(r.LojaCodigo, r.LojaNome), r.Status, r.Situacao))).ToList();
    }

    /// <summary>A loja na opção do ciclo substituído (AJ-BI-01): "Código de Terceiros — Nome Fantasia" (o que houver).</summary>
    private static string? NomeDaLoja(string? codigo, string? nomeFantasia) =>
        string.Join(" — ", new[] { codigo, nomeFantasia }.Where(s => !string.IsNullOrWhiteSpace(s))) is { Length: > 0 } texto ? texto : null;

    // ── Gravação ─────────────────────────────────────────────────────────────────────────────────────────────────────

    public Task<BaseInstaladaCiclo?> GetAsync(int id, CancellationToken cancellationToken = default) =>
        context.BaseInstaladaCiclos.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    /// <summary>Bloco B11 (ABI-07): pelo status (Pendente, Em implantação ou Ativo), sem filtro de BU (como o Node); a exclusão lógica continua.</summary>
    public async Task<(int Id, string Codigo)?> FindCicloVigenteDoAtivoAsync(int ativoId, int? exceto = null, CancellationToken cancellationToken = default)
    {
        var vigentes = CicloStatus.Vigentes.ToList();
        var row = await context.BaseInstaladaCiclos.IgnoreQueryFilters(BusinessUnit)
            .Where(c => c.AtivoId == ativoId && vigentes.Contains(c.Status) && (exceto == null || c.Id != exceto))
            .OrderBy(c => c.Id).Select(c => new { c.Id, c.CicloCodigo }).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : (row.Id, row.CicloCodigo);
    }

    public async Task<(string? NumeroSerie, string Descricao)?> FindAtivoDoCicloAsync(int ativoId, CancellationToken cancellationToken = default)
    {
        var row = await context.Ativos.IgnoreQueryFilters().AsNoTracking().Where(a => a.Id == ativoId)
            .Select(a => new { a.NumeroSerie, a.Descricao }).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : (row.NumeroSerie, row.Descricao);
    }

    public async Task<CicloConferenciaDados?> FindConferenciaAsync(int cicloId, int businessUnitId, DateTime hoje, CancellationToken cancellationToken = default)
    {
        var r = await Joined(businessUnitId).Where(x => x.C.Id == cicloId).FirstOrDefaultAsync(cancellationToken);
        if (r is null) return null;
        var c = r.C;
        var dia = hoje.Date;
        var vinculoVigente = c.ClienteId is { } loja && c.ProjetoId is { } projeto && await context.VinculosClientes.IgnoreQueryFilters().AnyAsync(v =>
            v.ClienteId == loja && v.ProjetoId == projeto && (v.ContratoId == null || v.ContratoId == c.ContratoId) && !v.EncerradoAntesDoInicio
            && v.VigenciaInicial <= dia && (v.VigenciaFinal == null || v.VigenciaFinal >= dia), cancellationToken);
        var vigentes = CicloStatus.Vigentes.ToList();
        var outros = await context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.AtivoId == c.AtivoId && o.Id != c.Id && o.DeletedAt == null && vigentes.Contains(o.Status))
            .OrderBy(o => o.Id).Select(o => o.CicloCodigo).ToListAsync(cancellationToken);
        return new CicloConferenciaDados(c.Id, c.CicloCodigo, c.Status, c.AtivoId, c.ClienteId, c.ProjetoId, c.ContratoId, c.DataNfSaida, c.DataAtivacao,
            c.DataDevolucao, c.DataEncerramento, r.A?.NumeroSerie, r.A?.Status, r.A?.Descricao,
            r.Cli is null ? null : string.IsNullOrWhiteSpace(r.Cli.NomeFantasia) ? r.Cli.RazaoSocial : r.Cli.NomeFantasia, r.Cli?.CodigoTerceiros, r.Cli?.Status,
            r.P?.CodigoProjeto, r.Ct?.NumeroContrato, r.Ct?.Tipo, r.Ct?.Status, r.Ct?.DataFim, r.Ct?.DeletedAt is not null, r.Ct?.ContratoPaiId,
            c.AditivoId, r.Ad?.NumeroContrato, r.Ad?.ContratoPaiId, vinculoVigente || c.ClienteId is null || c.ProjetoId is null, outros);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CicloConferenciaDados>> ListConferenciaNaoFinaisAsync(int businessUnitId, DateTime hoje,
        CancellationToken cancellationToken = default)
    {
        var finais = new[] { CicloStatus.Encerrado, CicloStatus.Cancelado };
        var rows = await Joined(businessUnitId).Where(x => !finais.Contains(x.C.Status)).OrderBy(x => x.C.Id).ToListAsync(cancellationToken);
        if (rows.Count == 0) return [];
        var dia = hoje.Date;
        // Os vínculos vigentes hoje das lojas da BU e os ciclos vigentes da BU (por Ativo): as leituras do painel, em conjunto.
        var vinculos = await context.VinculosClientes.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.BusinessUnitId == businessUnitId && !v.EncerradoAntesDoInicio && v.VigenciaInicial <= dia && (v.VigenciaFinal == null || v.VigenciaFinal >= dia))
            .Select(v => new { v.ClienteId, v.ProjetoId, v.ContratoId }).ToListAsync(cancellationToken);
        var porLoja = vinculos.ToLookup(v => (v.ClienteId, v.ProjetoId));
        var vigentes = CicloStatus.Vigentes.ToList();
        var ciclosVigentes = (await context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking()
                .Where(o => o.BusinessUnitId == businessUnitId && o.DeletedAt == null && vigentes.Contains(o.Status))
                .Select(o => new { o.Id, o.AtivoId, o.CicloCodigo }).ToListAsync(cancellationToken))
            .ToLookup(o => o.AtivoId);
        return rows.Select(r =>
        {
            var c = r.C;
            var vinculoVigente = c.ClienteId is { } loja && c.ProjetoId is { } projeto
                                 && porLoja[(loja, projeto)].Any(v => v.ContratoId == null || v.ContratoId == c.ContratoId);
            var outros = ciclosVigentes[c.AtivoId].Where(o => o.Id != c.Id).OrderBy(o => o.Id).Select(o => o.CicloCodigo).ToList();
            return new CicloConferenciaDados(c.Id, c.CicloCodigo, c.Status, c.AtivoId, c.ClienteId, c.ProjetoId, c.ContratoId, c.DataNfSaida, c.DataAtivacao,
                c.DataDevolucao, c.DataEncerramento, r.A?.NumeroSerie, r.A?.Status, r.A?.Descricao,
                r.Cli is null ? null : string.IsNullOrWhiteSpace(r.Cli.NomeFantasia) ? r.Cli.RazaoSocial : r.Cli.NomeFantasia, r.Cli?.CodigoTerceiros, r.Cli?.Status,
                r.P?.CodigoProjeto, r.Ct?.NumeroContrato, r.Ct?.Tipo, r.Ct?.Status, r.Ct?.DataFim, r.Ct?.DeletedAt is not null, r.Ct?.ContratoPaiId,
                c.AditivoId, r.Ad?.NumeroContrato, r.Ad?.ContratoPaiId, vinculoVigente || c.ClienteId is null || c.ProjetoId is null, outros);
        }).ToList();
    }

    public Task<string?> FindClienteStatusAsync(int clienteId, CancellationToken cancellationToken = default) =>
        context.Clientes.Where(c => c.Id == clienteId).Select(c => c.Status).FirstOrDefaultAsync(cancellationToken);

    public async Task<(string Codigo, string Status)?> FindProjetoStatusAsync(int projetoId, CancellationToken cancellationToken = default)
    {
        var row = await context.Projetos.Where(p => p.Id == projetoId).Select(p => new { p.CodigoProjeto, p.Status }).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : (row.CodigoProjeto, row.Status);
    }

    public Task<int?> FindProjetoDoCicloAsync(int cicloId, CancellationToken cancellationToken = default) =>
        context.BaseInstaladaCiclos.Where(c => c.Id == cicloId).Select(c => c.ProjetoId).FirstOrDefaultAsync(cancellationToken);

    public Task<ContratoDoCicloRow?> FindContratoAsync(int contratoId, CancellationToken cancellationToken = default) =>
        context.Contratos.Where(c => c.Id == contratoId)
            .Select(c => new ContratoDoCicloRow(c.Status, c.ProjetoId, c.NumeroContrato, c.Tipo, c.ContratoPaiId))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<LojaDoCicloRow?> FindLojaAsync(int clienteId, CancellationToken cancellationToken = default) =>
        context.Clientes.Where(c => c.Id == clienteId)
            .Select(c => new LojaDoCicloRow(c.Id, c.Status, c.RazaoSocial, c.NomeFantasia, c.CodigoTerceiros))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<string?> FindSituacaoAsync(int cicloId, CancellationToken cancellationToken = default) =>
        context.BaseInstaladaCiclos.Where(c => c.Id == cicloId).Select(c => c.Situacao).FirstOrDefaultAsync(cancellationToken);

    public async Task<(string? Usuario, DateTime? Em)> FindUltimaAlteracaoAsync(int cicloId, CancellationToken cancellationToken = default)
    {
        var trilha = await (from a in context.AuditLogs.AsNoTracking()
                            where a.Entity == Entity && a.RecordId == cicloId && a.Result == "SUCCESS"
                            join u in context.Users.IgnoreQueryFilters() on a.ActorUserId equals (int?)u.Id into us
                            from u in us.DefaultIfEmpty()
                            orderby a.Id descending
                            select new { Usuario = u == null ? null : u.Name, a.CreatedAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (trilha is not null) return (trilha.Usuario, trilha.CreatedAt);
        var gravado = await context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking().Where(c => c.Id == cicloId)
            .Select(c => (DateTime?)c.UpdatedAt).FirstOrDefaultAsync(cancellationToken);
        return (null, gravado);
    }

    // ── Movimentações (bloco B12) ────────────────────────────────────────────────────────────────────────────────────

    public Task<string?> FindStatusAsync(int cicloId, CancellationToken cancellationToken = default) =>
        context.BaseInstaladaCiclos.Where(c => c.Id == cicloId).Select(c => c.Status).FirstOrDefaultAsync(cancellationToken);

    public Task<CicloRefRow?> FindDestinoDaTrocaAsync(int origemId, CancellationToken cancellationToken = default) =>
        context.BaseInstaladaCiclos.AsNoTracking()
            .Where(c => c.CicloOrigemId == origemId && c.MotivoMovimentacao == CicloMotivoMovimentacao.TrocaEndereco && c.Status != CicloStatus.Cancelado)
            .OrderByDescending(c => c.Id).Select(c => new CicloRefRow(c.Id, c.CicloCodigo, c.Status)).FirstOrDefaultAsync(cancellationToken);

    public Task<bool> TemOperacaoPosteriorAsync(int cicloId, CancellationToken cancellationToken = default) =>
        context.BaseInstaladaCiclos.AsNoTracking().AnyAsync(c => c.Id != cicloId && c.Status != CicloStatus.Cancelado
            && (c.CicloOrigemId == cicloId || c.CicloSubstitutoId == cicloId), cancellationToken);

    public Task<CicloRefRow?> FindSubstitutoAsync(int substituidoId, CancellationToken cancellationToken = default) =>
        context.BaseInstaladaCiclos.AsNoTracking()
            .Where(c => c.CicloSubstitutoId == substituidoId && c.Id != substituidoId && c.Status != CicloStatus.Cancelado)
            .OrderByDescending(c => c.Id).Select(c => new CicloRefRow(c.Id, c.CicloCodigo, c.Status)).FirstOrDefaultAsync(cancellationToken);

    public Task<CicloRefRow?> FindUltimoCicloDoAtivoAsync(int ativoId, CancellationToken cancellationToken = default) =>
        context.BaseInstaladaCiclos.AsNoTracking().Where(c => c.AtivoId == ativoId && c.Status != CicloStatus.Cancelado)
            .OrderByDescending(c => c.Id).Select(c => new CicloRefRow(c.Id, c.CicloCodigo, c.Status)).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<CicloDerivadoDto>> ListDerivadosAsync(int cicloId, int businessUnitId, CancellationToken cancellationToken = default) =>
        await context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.CicloOrigemId == cicloId && c.BusinessUnitId == businessUnitId && c.DeletedAt == null)
            .OrderBy(c => c.Id).Select(c => new CicloDerivadoDto(c.Id, c.CicloCodigo, c.Status, c.MotivoMovimentacao)).ToListAsync(cancellationToken);

    public Task<string?> FindAtivoStatusAsync(int ativoId, CancellationToken cancellationToken = default) =>
        context.Ativos.IgnoreQueryFilters().AsNoTracking().Where(a => a.Id == ativoId).Select(a => a.Status).FirstOrDefaultAsync(cancellationToken);

    /// <summary>Ativo sem filtro (o left join do Node não olha <c>deleted_at</c>).</summary>
    public async Task<IReadOnlyList<CicloLoteRow>> ListForLoteAsync(IReadOnlyCollection<int> ids, int businessUnitId, CancellationToken cancellationToken = default)
    {
        var list = ids.ToList();
        return await (from c in context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking()
                      where list.Contains(c.Id) && c.BusinessUnitId == businessUnitId && c.DeletedAt == null
                      join a in context.Ativos.IgnoreQueryFilters() on c.AtivoId equals a.Id into ativos
                      from a in ativos.DefaultIfEmpty()
                      select new CicloLoteRow(c.Id, c.CicloCodigo, c.Status, c.Situacao, c.ProjetoId, a == null ? null : a.Descricao))
            .ToListAsync(cancellationToken);
    }

    public void DiscardChanges() => context.ChangeTracker.Clear();

    public void Add(BaseInstaladaCiclo ciclo) => context.BaseInstaladaCiclos.Add(ciclo);

    public void AddStatusHistory(CicloStatusHistory history) => context.CicloStatusHistories.Add(history);
}
