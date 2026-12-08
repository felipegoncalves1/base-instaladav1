using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.Core.Application.Abstractions;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Leituras e gravações da análise (ABI-03) e da decisão (ABI-04) das Solicitações de Conciliação (bloco B14). Os cadastros da aplicação são lidos
/// pelos filtros globais (empresa ativa e exclusão lógica); os eventos de domínio e a trilha (sem filtro de empresa) são filtrados pela empresa da
/// solicitação. A confirmação de entrega do middleware procura a resposta pelo evento em qualquer empresa (a rota não informa o Tenant).
/// </summary>
public sealed class SolicitacaoOeAnaliseRepository(BaseInstaladaDbContext context, ICurrentBusinessUnit currentBusinessUnit) : ISolicitacaoOeAnaliseRepository
{
    public Task<SolicitacaoOe?> GetAsync(int id, CancellationToken cancellationToken = default) =>
        context.SolicitacoesOe.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public Task<bool> NaAbrangenciaAsync(int id, IReadOnlyCollection<int>? abrangencia, CancellationToken cancellationToken = default)
    {
        var query = context.SolicitacoesOe.AsNoTracking().Where(s => s.Id == id);
        if (abrangencia is not null) query = SolicitacaoOeRepository.NaAbrangencia(context, query, abrangencia);
        return query.AnyAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SolicitacaoOeVersao>> ListVersoesAsync(int solicitacaoId, CancellationToken cancellationToken = default) =>
        await context.SolicitacaoOeVersoes.AsNoTracking().Where(v => v.SolicitacaoId == solicitacaoId).OrderBy(v => v.Versao).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SolicitacaoOeItem>> ListItensAsync(int solicitacaoId, int versao, CancellationToken cancellationToken = default) =>
        await context.SolicitacaoOeItens.AsNoTracking().Where(i => i.SolicitacaoId == solicitacaoId && i.Versao == versao).OrderBy(i => i.Ordem)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SolicitacaoOeDependencia>> ListDependenciasAsync(int solicitacaoId, int versao, CancellationToken cancellationToken = default) =>
        await context.SolicitacaoOeDependencias.AsNoTracking().Where(d => d.SolicitacaoId == solicitacaoId && d.Versao == versao).OrderBy(d => d.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SolicitacaoOe>> ListPorNumerosAsync(IReadOnlyCollection<string> numeros, CancellationToken cancellationToken = default)
    {
        var lista = numeros.ToList();
        return await context.SolicitacoesOe.AsNoTracking().Where(s => lista.Contains(s.NumeroSolicitacao)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SolicitacaoOe>> ListDependentesAsync(string numero, CancellationToken cancellationToken = default) =>
        await context.SolicitacoesOe
            .Where(s => s.NumeroSolicitacao != numero
                        && context.SolicitacaoOeDependencias.Any(d => d.SolicitacaoId == s.Id && d.Versao == s.VersaoVigente
                                                                      && d.Tipo == SolicitacaoOeDependenciaTipo.Dependencia && d.NumeroSolicitacao == numero))
            .OrderBy(s => s.AbertaEm).ThenBy(s => s.Id)
            .ToListAsync(cancellationToken);

    public Task<string?> FindDesistenciaDeAsync(string numeroTroca, CancellationToken cancellationToken = default) =>
        context.SolicitacoesOe.AsNoTracking()
            .Where(s => s.TipoOperacao == SolicitacaoOeTipo.DesistenciaTrocaEndereco && s.SolicitacaoRelacionada == numeroTroca)
            .OrderBy(s => s.Id).Select(s => s.NumeroSolicitacao).FirstOrDefaultAsync(cancellationToken);

    public async Task<CicloDaAnalise?> FindCicloAsync(int cicloId, CancellationToken cancellationToken = default)
    {
        var ciclo = await context.BaseInstaladaCiclos.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cicloId, cancellationToken);
        if (ciclo is null) return null;
        var ativo = await context.Ativos.AsNoTracking().Where(a => a.Id == ciclo.AtivoId)
            .Select(a => new AtivoDaAnalise(a.Id, a.NumeroSerie, a.Status, a.ModeloId,
                context.ModelosAtivo.Where(m => m.Id == a.ModeloId).Select(m => m.PartNumber).FirstOrDefault(), a.Descricao, a.UpdatedAt))
            .FirstOrDefaultAsync(cancellationToken);
        var loja = ciclo.ClienteId is { } lojaId ? await Lojas(context.Clientes.Where(c => c.Id == lojaId)).FirstOrDefaultAsync(cancellationToken) : null;
        var projeto = ciclo.ProjetoId is { } projetoId ? await FindProjetoPorIdAsync(projetoId, cancellationToken) : null;
        var contrato = ciclo.ContratoId is { } contratoId
            ? await Contratos(context.Contratos.Where(c => c.Id == contratoId)).FirstOrDefaultAsync(cancellationToken)
            : null;
        var aditivo = ciclo.AditivoId is { } aditivoId
            ? await Contratos(context.Contratos.Where(c => c.Id == aditivoId)).FirstOrDefaultAsync(cancellationToken)
            : null;
        return new CicloDaAnalise(ciclo, ativo, loja, projeto, contrato, aditivo);
    }

    public Task<ProjetoDaAnalise?> FindProjetoPorCodigoAsync(string codigo, CancellationToken cancellationToken = default)
    {
        var chave = codigo.Trim().ToUpper();
        return Projetos(context.Projetos.Where(p => p.CodigoProjeto.ToUpper() == chave).OrderBy(p => p.Id)).FirstOrDefaultAsync(cancellationToken);
    }

    public Task<ProjetoDaAnalise?> FindProjetoPorIdAsync(int projetoId, CancellationToken cancellationToken = default) =>
        Projetos(context.Projetos.Where(p => p.Id == projetoId)).FirstOrDefaultAsync(cancellationToken);

    public Task<ContratoDaAnalise?> FindContratoPorNumeroAsync(int projetoId, string numero, CancellationToken cancellationToken = default)
    {
        var chave = numero.Trim().ToUpper();
        return Contratos(context.Contratos.Where(c => c.ProjetoId == projetoId && c.NumeroContrato.ToUpper() == chave).OrderBy(c => c.Id))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<LojaDaAnalise?> FindLojaPorCodigoAsync(string codigoTerceiros, CancellationToken cancellationToken = default) =>
        Lojas(context.Clientes.Where(c => c.CodigoTerceiros == codigoTerceiros).OrderBy(c => c.Id)).FirstOrDefaultAsync(cancellationToken);

    public Task<ModeloDaAnalise?> FindModeloPorPartNumberAsync(string partNumber, CancellationToken cancellationToken = default)
    {
        var chave = partNumber.Trim().ToUpper();
        return context.ModelosAtivo.AsNoTracking().Where(m => m.PartNumber != null && m.PartNumber.ToUpper() == chave).OrderBy(m => m.Id)
            .Select(m => new ModeloDaAnalise(m.Id, m.PartNumber, m.CodigoTerceiros, m.Nome, m.TipoAtivoId)).FirstOrDefaultAsync(cancellationToken);
    }

    public Task<AtivoPorSerie?> FindAtivoPorSerieAsync(string numeroSerie, CancellationToken cancellationToken = default) =>
        Ativos(context.Ativos.Where(a => a.NumeroSerie == numeroSerie).OrderBy(a => a.Id)).FirstOrDefaultAsync(cancellationToken);

    public Task<AtivoPorSerie?> FindAtivoAsync(int ativoId, CancellationToken cancellationToken = default) =>
        Ativos(context.Ativos.Where(a => a.Id == ativoId)).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<SolicitacaoOeOpcaoDto>> ListFabricantesAsync(CancellationToken cancellationToken = default) =>
        await context.Fabricantes.AsNoTracking().OrderBy(f => f.Nome).Select(f => new SolicitacaoOeOpcaoDto(f.Id, f.Nome)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SolicitacaoOeOpcaoDto>> ListTecnologiasAsync(CancellationToken cancellationToken = default) =>
        await context.Tecnologias.AsNoTracking().OrderBy(t => t.Nome).Select(t => new SolicitacaoOeOpcaoDto(t.Id, t.Nome)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SolicitacaoOeOpcaoDto>> ListTiposAtivoAsync(CancellationToken cancellationToken = default) =>
        await context.TiposAtivo.AsNoTracking().Where(t => t.Status == "ATIVO").OrderBy(t => t.Nome).Select(t => new SolicitacaoOeOpcaoDto(t.Id, t.Nome))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<VinculoVigencia>> ListVinculosAsync(int lojaId, int projetoId, CancellationToken cancellationToken = default) =>
        (await context.VinculosClientes.AsNoTracking().Where(v => v.ClienteId == lojaId && v.ProjetoId == projetoId).ToListAsync(cancellationToken))
        .Select(v => v.Vigencia).ToList();

    public async Task<IReadOnlyList<EventoDaAnalise>> ListEventosAsync(IReadOnlyCollection<int> cicloIds, IReadOnlyCollection<int> ativoIds, DateTime desde,
        CancellationToken cancellationToken = default)
    {
        var ciclos = cicloIds.Select(i => (int?)i).ToList();
        var ativos = ativoIds.Select(i => (int?)i).ToList();
        var empresa = currentBusinessUnit.Id;
        return await (from e in context.DomainEvents.AsNoTracking()
                      where (empresa == null || e.BusinessUnitId == empresa) && e.OccurredAt > desde
                            && ((e.AggregateType == "ciclo" && ciclos.Contains(e.AggregateId)) || (e.AggregateType == "ativo" && ativos.Contains(e.AggregateId)))
                      orderby e.OccurredAt, e.Id
                      select new EventoDaAnalise(e.EventId, e.EventType, e.AggregateType, e.AggregateId, e.OccurredAt,
                          context.Users.IgnoreQueryFilters().Where(u => u.Id == e.ActorUserId).Select(u => u.Name).FirstOrDefault(), e.PayloadJson))
            .Take(200).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TrilhaDaSolicitacao>> ListTrilhaAsync(int solicitacaoId, CancellationToken cancellationToken = default)
    {
        var empresa = currentBusinessUnit.Id;
        return await (from t in context.AuditLogs.AsNoTracking()
                      where t.Entity == "oe_solicitacoes" && t.RecordId == solicitacaoId && (empresa == null || t.BusinessUnitId == empresa)
                            && t.Action != SolicitacaoOeRecebimento.AcaoCredencialRecusada
                      orderby t.CreatedAt, t.Id
                      select new TrilhaDaSolicitacao(t.CreatedAt ?? DateTime.MinValue, t.Action, t.Result,
                          context.Users.IgnoreQueryFilters().Where(u => u.Id == t.ActorUserId).Select(u => u.Name).FirstOrDefault(), t.NewValues))
            .Take(500).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RespostaRegistrada>> ListRespostasAsync(int solicitacaoId, CancellationToken cancellationToken = default)
    {
        var empresa = currentBusinessUnit.Id;
        var eventos = await context.DomainEvents.AsNoTracking()
            .Where(e => e.AggregateType == SolicitacaoOeEventos.Agregado && e.AggregateId == solicitacaoId && (empresa == null || e.BusinessUnitId == empresa))
            .OrderBy(e => e.OccurredAt).ThenBy(e => e.Id)
            .Select(e => new { e.EventId, e.EventType, e.OccurredAt })
            .ToListAsync(cancellationToken);
        if (eventos.Count == 0) return [];
        var ids = eventos.Select(e => e.EventId).ToList();
        var entregas = await context.WebhookDeliveries.AsNoTracking().Where(d => ids.Contains(d.EventId))
            .Select(d => new { d.EventId, d.Status, d.AttemptsCount, d.LastError, d.UpdatedAt }).ToListAsync(cancellationToken);
        return eventos.Select(e =>
        {
            var doEvento = entregas.Where(d => d.EventId == e.EventId).ToList();
            return new RespostaRegistrada(e.EventId, e.EventType, e.OccurredAt, doEvento.Count(d => d.Status == WebhookDeliveryStatus.Delivered),
                doEvento.Sum(d => d.AttemptsCount), doEvento.Where(d => d.LastError != null).OrderByDescending(d => d.UpdatedAt).Select(d => d.LastError).FirstOrDefault());
        }).ToList();
    }

    public async Task<(string? Nome, string? Login)> FindUsuarioAsync(int userId, CancellationToken cancellationToken = default)
    {
        var u = await context.Users.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == userId).Select(x => new { x.Name, x.Login })
            .FirstOrDefaultAsync(cancellationToken);
        return (u?.Name, u?.Login);
    }

    public Task<string?> FindCodigoEmpresaAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
        context.BusinessUnits.IgnoreQueryFilters().AsNoTracking().Where(b => b.Id == businessUnitId).Select(b => b.Code).FirstOrDefaultAsync(cancellationToken);

    public Task<SolicitacaoOe?> FindPorRespostaEventoAsync(string eventId, CancellationToken cancellationToken = default) =>
        // A confirmação de entrega não informa o Tenant: o evento é único (UUID) e a empresa da solicitação é ativada depois, pelo serviço.
        context.SolicitacoesOe.IgnoreQueryFilters([TechubDbContext.BusinessUnitFilter]).FirstOrDefaultAsync(s => s.RespostaEventoId == eventId,
            cancellationToken);

    // ── Projeções ──────────────────────────────────────────────────────────────────────────────────────────────────

    private static IQueryable<ProjetoDaAnalise> Projetos(IQueryable<Domain.Projetos.Projeto> query) =>
        query.AsNoTracking().Select(p => new ProjetoDaAnalise(p.Id, p.CodigoProjeto, p.NomeProjeto, p.Status, p.DataInicio, p.DataFim));

    // As projeções vêm depois do filtro (o SQL Server não traduz filtro sobre o resultado de um construtor de record).
    private static IQueryable<ContratoDaAnalise> Contratos(IQueryable<Domain.Contratos.Contrato> query) =>
        query.AsNoTracking().Select(c => new ContratoDaAnalise(c.Id, c.ProjetoId, c.NumeroContrato, c.Tipo, c.Status, c.DataFim, c.ContratoPaiId));

    private static IQueryable<LojaDaAnalise> Lojas(IQueryable<Cliente> query) =>
        query.AsNoTracking().Select(c => new LojaDaAnalise(c.Id, c.CodigoTerceiros, c.RazaoSocial, c.NomeFantasia, c.Status, c.Cnpj, c.Endereco,
            c.Numero, c.Complemento, c.Bairro, c.Cidade, c.Uf, c.Cep));

    private IQueryable<AtivoPorSerie> Ativos(IQueryable<Domain.Ativos.Ativo> query) =>
        query.AsNoTracking().Select(a => new AtivoPorSerie(a.Id, a.NumeroSerie, a.Status, a.ModeloId, a.Descricao,
            context.BaseInstaladaCiclos.IgnoreQueryFilters()
                .Where(c => c.AtivoId == a.Id && c.DeletedAt == null
                            && (c.Status == CicloStatus.Pendente || c.Status == CicloStatus.EmImplantacao || c.Status == CicloStatus.Ativo))
                .OrderBy(c => c.Id).Select(c => (int?)c.Id).FirstOrDefault(),
            context.BaseInstaladaCiclos.IgnoreQueryFilters()
                .Where(c => c.AtivoId == a.Id && c.DeletedAt == null
                            && (c.Status == CicloStatus.Pendente || c.Status == CicloStatus.EmImplantacao || c.Status == CicloStatus.Ativo))
                .OrderBy(c => c.Id).Select(c => c.CicloCodigo).FirstOrDefault()));
}
