using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Integracoes;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Integração de escopo contratado (IntegracaoEscopoService do Node). A BU é a ativa (filtro global; o Node filtra <c>business_unit_id</c> = a do
/// cabeçalho, já validada). Comparações <c>LOWER(x) = LOWER(?)</c> do Node viram <c>==</c>: no SQL Server, a collation <c>_CI_AI</c> do banco já
/// ignora caixa e acento (README; o mesmo efeito do <c>utf8mb4_0900_ai_ci</c>). As contagens e junções sem filtro no Node usam
/// <c>IgnoreQueryFilters</c> com a exclusão lógica da tabela principal conferida à mão (ADR-017).
/// </summary>
public sealed class IntegracaoRepository(BaseInstaladaDbContext context, ICurrentBusinessUnit currentBusinessUnit) : IIntegracaoRepository
{
    private static readonly string[] SoftDelete = [TechubDbContext.SoftDeleteFilter];

    // ── Importação e log ──

    public Task<IntegrationImport?> FindBlockingImportByKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default) =>
        context.IntegrationImports.Where(i => i.FlowType == Integracao.FlowType && i.IdempotencyKey == idempotencyKey && Integracao.Blocking.Contains(i.Status))
            .OrderByDescending(i => i.Id).FirstOrDefaultAsync(cancellationToken);

    public Task<IntegrationImport?> FindBlockingImportByExternalAsync(string sourceSystem, string externalId, CancellationToken cancellationToken = default) =>
        context.IntegrationImports.Where(i => i.FlowType == Integracao.FlowType && i.SourceSystem == sourceSystem && i.ExternalId == externalId
                                              && Integracao.Blocking.Contains(i.Status))
            .OrderByDescending(i => i.Id).FirstOrDefaultAsync(cancellationToken);

    public Task<IntegrationImport?> FindImportAsync(int importId, CancellationToken cancellationToken = default) =>
        context.IntegrationImports.FirstOrDefaultAsync(i => i.Id == importId, cancellationToken);

    public void AddImport(IntegrationImport import) => context.IntegrationImports.Add(import);

    public void AddLog(IntegrationLog log) => context.IntegrationLogs.Add(log);

    // ── Itens do escopo ──

    public Task<EscopoContratadoItem?> FindItemAsync(int importId, string externalItemId, CancellationToken cancellationToken = default) =>
        context.EscopoContratadoItens.Where(i => i.IntegrationImportId == importId && i.ExternalItemId == externalItemId)
            .OrderBy(i => i.Id).FirstOrDefaultAsync(cancellationToken);

    public Task<EscopoContratadoItem?> FindPriorBatchItemAsync(int importId, string externalItemId, string? sourceSystem, string? externalId,
        string? idempotencyKey, CancellationToken cancellationToken = default)
    {
        var byExternal = !string.IsNullOrEmpty(sourceSystem) && !string.IsNullOrEmpty(externalId);
        var byKey = !string.IsNullOrEmpty(idempotencyKey);
        if (!byExternal && !byKey) return Task.FromResult<EscopoContratadoItem?>(null);

        // Importações do mesmo lote (filtros globais: BU ativa e não excluídas): sistema + id externo do lote, ou a chave de idempotência.
        var batch = context.IntegrationImports.Where(ii => ii.FlowType == Integracao.FlowType);
        batch = byExternal && byKey
            ? batch.Where(ii => (ii.SourceSystem == sourceSystem && ii.ExternalId == externalId) || ii.IdempotencyKey == idempotencyKey)
            : byExternal
                ? batch.Where(ii => ii.SourceSystem == sourceSystem && ii.ExternalId == externalId)
                : batch.Where(ii => ii.IdempotencyKey == idempotencyKey);
        var batchIds = batch.Select(ii => ii.Id);
        return context.EscopoContratadoItens
            .Where(ei => ei.ExternalItemId == externalItemId && ei.Status == Integracao.Validado && ei.IntegrationImportId != importId
                         && batchIds.Contains(ei.IntegrationImportId))
            .OrderBy(ei => ei.Id).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> ListImportExternalItemIdsAsync(int importId, CancellationToken cancellationToken = default) =>
        await context.EscopoContratadoItens.IgnoreQueryFilters()
            .Where(i => i.IntegrationImportId == importId && i.ExternalItemId != null)
            .OrderBy(i => i.Id).Select(i => i.ExternalItemId!).ToListAsync(cancellationToken);

    public Task<bool> ImportHasItemOutsideProjectsAsync(int importId, IReadOnlyCollection<int> allowedProjectIds,
        CancellationToken cancellationToken = default) =>
        context.EscopoContratadoItens.AnyAsync(i => i.IntegrationImportId == importId && i.ProjetoId != null && !allowedProjectIds.Contains(i.ProjetoId.Value),
            cancellationToken);

    public void AddItem(EscopoContratadoItem item) => context.EscopoContratadoItens.Add(item);

    public async Task<IReadOnlyList<EscopoContratadoItem>> ListImportItemsAsync(int importId, CancellationToken cancellationToken = default) =>
        await context.EscopoContratadoItens.Where(i => i.IntegrationImportId == importId).OrderBy(i => i.Id).ToListAsync(cancellationToken);

    // ── Cadastros ──

    public Task<Cliente?> FindLojaPorCodigoAsync(IReadOnlyCollection<string> codigos, CancellationToken cancellationToken = default)
    {
        var lista = codigos.ToList();
        return context.Clientes.Where(c => c.CodigoTerceiros != null && lista.Contains(c.CodigoTerceiros)).OrderBy(c => c.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Application.Clientes.ClienteEnderecoRow>> ListEnderecosDoCnpjAsync(string cnpj,
        CancellationToken cancellationToken = default) =>
        await context.Clientes.AsNoTracking().Where(c => c.Cnpj == cnpj && c.Numero != null)
            .Select(c => new Application.Clientes.ClienteEnderecoRow(c.Id, c.Endereco, c.Numero, c.Complemento, c.Cep))
            .ToListAsync(cancellationToken);

    public Task<Projeto?> FindProjetoByCodigoAsync(string codigoProjeto, CancellationToken cancellationToken = default) =>
        context.Projetos.Where(p => p.CodigoProjeto == codigoProjeto).OrderBy(p => p.Id).FirstOrDefaultAsync(cancellationToken);

    public Task<bool> ProjetoNomeExistsAsync(string nomeProjeto, CancellationToken cancellationToken = default)
    {
        var upper = nomeProjeto.Trim().ToUpperInvariant();
        return context.Projetos.AnyAsync(p => p.NomeProjeto.ToUpper() == upper, cancellationToken);
    }

    public async Task<(string Codigo, string Status)?> FindProjetoSituacaoAsync(int projetoId, CancellationToken cancellationToken = default)
    {
        var row = await context.Projetos.AsNoTracking().Where(p => p.Id == projetoId)
            .Select(p => new { p.CodigoProjeto, p.Status }).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : (row.CodigoProjeto, row.Status);
    }

    /// <summary>Bloco B10 (ABI-12): o número do Contrato é único no Projeto sem diferença entre maiúsculas e minúsculas (o mesmo critério da tela).</summary>
    public Task<Contrato?> FindContratoPorIdAsync(int contratoId, CancellationToken cancellationToken = default) =>
        context.Contratos.FirstOrDefaultAsync(c => c.Id == contratoId, cancellationToken);

    public Task<Contrato?> FindContratoAsync(string numeroContrato, int projetoId, CancellationToken cancellationToken = default)
    {
        var chave = numeroContrato.Trim().ToUpperInvariant();
        return context.Contratos.Where(c => c.NumeroContrato.ToUpper() == chave && c.ProjetoId == projetoId).OrderBy(c => c.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<T?> FindCadastroByCodigoTerceirosAsync<T>(string codigoTerceiros, CancellationToken cancellationToken = default) where T : class, ICadastroSimples =>
        context.Set<T>().Where(c => c.CodigoTerceiros == codigoTerceiros).OrderBy(c => c.Id).FirstOrDefaultAsync(cancellationToken);

    public Task<T?> FindCadastroByNomeAsync<T>(string nome, CancellationToken cancellationToken = default) where T : class, ICadastroSimples =>
        context.Set<T>().Where(c => c.Nome == nome).OrderBy(c => c.Id).FirstOrDefaultAsync(cancellationToken);

    public Task<ModeloAtivo?> FindModeloByPartNumberAsync(int fabricanteId, string partNumber, CancellationToken cancellationToken = default) =>
        context.ModelosAtivo.Where(m => m.FabricanteId == fabricanteId && m.PartNumber == partNumber).OrderBy(m => m.Id).FirstOrDefaultAsync(cancellationToken);

    public Task<ModeloAtivo?> FindModeloByCodigoTerceirosAsync(string codigoTerceiros, CancellationToken cancellationToken = default) =>
        context.ModelosAtivo.Where(m => m.CodigoTerceiros == codigoTerceiros).OrderBy(m => m.Id).FirstOrDefaultAsync(cancellationToken);

    public Task<ModeloAtivo?> FindModeloByNomeAsync(int fabricanteId, int tipoAtivoId, string nome, CancellationToken cancellationToken = default) =>
        context.ModelosAtivo.Where(m => m.FabricanteId == fabricanteId && m.TipoAtivoId == tipoAtivoId && m.Nome == nome).OrderBy(m => m.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<ModeloAtivo?> FindModeloAsync(int modeloId, CancellationToken cancellationToken = default) =>
        // Reparo do Node de 30/11: modelo da BU da importação e não excluído (os filtros globais).
        context.ModelosAtivo.AsNoTracking().FirstOrDefaultAsync(m => m.Id == modeloId, cancellationToken);

    public void Add<T>(T entity) where T : class => context.Set<T>().Add(entity);

    public void Detach(object entity) => context.Entry(entity).State = EntityState.Detached;

    // ── Ativos e ciclos ──

    public async Task<IReadOnlyList<Ativo>> ListItemAtivosAsync(int escopoItemId, CancellationToken cancellationToken = default) =>
        await context.Ativos.Where(a => a.EscopoContratadoItemId == escopoItemId).OrderBy(a => a.Id).ToListAsync(cancellationToken);

    public Task<int> CountItemAtivosAsync(int escopoItemId, CancellationToken cancellationToken = default) =>
        context.Ativos.CountAsync(a => a.EscopoContratadoItemId == escopoItemId, cancellationToken);

    public Task<BaseInstaladaCiclo?> FindPendingIntegrationCicloAsync(int ativoId, CancellationToken cancellationToken = default) =>
        context.BaseInstaladaCiclos.Where(c => c.AtivoId == ativoId && c.Status == CicloStatus.Pendente && c.OrigemIntegracao == Integracao.FlowType)
            .OrderBy(c => c.Id).FirstOrDefaultAsync(cancellationToken);

    // ── Acesso por projeto ──

    public async Task<IReadOnlyList<int>> ListRestrictedProjectIdsAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default) =>
        await context.UserProjectAccesses
            .Where(a => a.UserId == userId && a.BusinessUnitId == businessUnitId && a.AccessType == AccessModes.ProjectRestricted && a.Ativo)
            .OrderBy(a => a.ProjetoId).Select(a => a.ProjetoId ?? 0).ToListAsync(cancellationToken);

    public Task<bool> RestrictedAccessExistsAsync(int userId, int businessUnitId, int projetoId, CancellationToken cancellationToken = default) =>
        context.UserProjectAccesses.AnyAsync(a => a.UserId == userId && a.BusinessUnitId == businessUnitId && a.ProjetoId == projetoId
                                                  && a.AccessType == AccessModes.ProjectRestricted && a.Ativo, cancellationToken);

    public void AddProjectAccess(UserProjectAccess access) => context.UserProjectAccesses.Add(access);

    public void DiscardChanges() => context.ChangeTracker.Clear();

    // ── Consultas ──

    private IQueryable<Ativo> AtivosSemFiltro => context.Ativos.IgnoreQueryFilters().Where(a => a.DeletedAt == null);

    private IQueryable<BaseInstaladaCiclo> CiclosSemFiltro => context.BaseInstaladaCiclos.IgnoreQueryFilters().Where(c => c.DeletedAt == null);

    public async Task<(int Total, IReadOnlyList<ImportListItemDto> Data)> ListImportsAsync(ImportListFilter filter, CancellationToken cancellationToken = default)
    {
        var query = context.IntegrationImports.AsNoTracking();
        if (filter.AllowedProjectIds is { } allowed)
        {
            // applyImportProjectScope: nenhum item (não excluído) da importação é de projeto fora dos liberados; item sem projeto não restringe.
            query = query.Where(i => !context.EscopoContratadoItens.Any(esc => esc.IntegrationImportId == i.Id && esc.ProjetoId != null
                                                                              && !allowed.Contains(esc.ProjetoId.Value)));
        }
        // Projeto ativo (AJ-API-02): só as importações com item desse Projeto (a de itens só recusados, sem Projeto, não é do Projeto ativo).
        if (filter.SomenteDoProjetoId is { } projetoAtivo)
            query = query.Where(i => context.EscopoContratadoItens.Any(esc => esc.IntegrationImportId == i.Id && esc.ProjetoId == projetoAtivo));
        if (filter.FlowType is { } flowType) query = query.Where(i => i.FlowType == flowType);
        if (filter.SourceSystem is { } source) query = query.Where(i => EF.Functions.Like(i.SourceSystem, $"%{source}%")); // sem escapar, como o Node
        if (filter.ExternalId is { } external) query = query.Where(i => i.ExternalId != null && EF.Functions.Like(i.ExternalId, $"%{external}%"));
        if (filter.Status is { } status) query = query.Where(i => i.Status == status);
        if (filter.From is { } from) query = query.Where(i => i.ReceivedAt >= from);
        if (filter.To is { } to) query = query.Where(i => i.ReceivedAt <= to);
        if (filter.Search is { } search)
        {
            // Busca única do cabeçalho: ID externo, sistema de origem, ID de correlação ou descrição (sem escapar, como os filtros acima).
            var pattern = $"%{search}%";
            query = query.Where(i => EF.Functions.Like(i.SourceSystem, pattern)
                                     || (i.ExternalId != null && EF.Functions.Like(i.ExternalId, pattern))
                                     || (i.CorrelationId != null && EF.Functions.Like(i.CorrelationId, pattern))
                                     || (i.Description != null && EF.Functions.Like(i.Description, pattern)));
        }

        var total = await query.CountAsync(cancellationToken);
        if (filter.Offset > int.MaxValue) return (total, []); // além de qualquer tabela: página vazia (o OFFSET do Node não cabe no Skip)
        IQueryable<IntegrationImport> page = query.OrderByDescending(i => i.Id);
        if (filter.Offset > 0) page = page.Skip((int)filter.Offset);
        page = page.Take(filter.Take);
        var ativos = AtivosSemFiltro;
        var ciclos = CiclosSemFiltro;
        var data = await page.Select(i => new ImportListItemDto(i.Id, i.FlowType, i.SourceSystem, i.ExternalId, i.CorrelationId, i.Status, i.Description,
                i.TotalItems, i.ProcessedItems, i.FailedItems, i.RequestedBy, i.ReceivedAt, i.ProcessedAt, i.CreatedAt,
                ativos.Count(a => a.IntegrationImportId == i.Id), ciclos.Count(c => c.IntegrationImportId == i.Id)))
            .ToListAsync(cancellationToken);
        return (total, data);
    }

    public Task<ImportDetailDto?> GetImportAsync(int importId, CancellationToken cancellationToken = default) =>
        context.IntegrationImports.AsNoTracking().Where(i => i.Id == importId)
            .Select(i => new ImportDetailDto(i.Id, i.FlowType, i.SourceSystem, i.ExternalId, i.CorrelationId, i.IdempotencyKey, i.Status, i.Description,
                i.TotalItems, i.ProcessedItems, i.FailedItems, i.RequestedBy, i.ReceivedAt, i.ProcessedAt, i.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<DiagnosticoImportDto?> GetDiagnosticoImportAsync(int importId, CancellationToken cancellationToken = default) =>
        context.IntegrationImports.AsNoTracking().Where(i => i.Id == importId)
            .Select(i => new DiagnosticoImportDto(i.Id, i.FlowType, i.SourceSystem, i.ExternalId, i.Status, i.TotalItems, i.ProcessedItems, i.FailedItems,
                i.ReceivedAt, i.ProcessedAt, i.RequestedBy))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<DiagnosticoItemDto>> ListDiagnosticoItensAsync(int importId, CancellationToken cancellationToken = default)
    {
        // LEFT JOINs sem filtro (como o Node): o IgnoreQueryFilters vale para a consulta inteira, então a BU e a exclusão do item vão à mão.
        var bu = currentBusinessUnit.Id ?? -1;
        var ativos = AtivosSemFiltro;
        var ciclos = CiclosSemFiltro;
        return await (from ei in context.EscopoContratadoItens.IgnoreQueryFilters()
                      where ei.IntegrationImportId == importId && ei.BusinessUnitId == bu && ei.DeletedAt == null
                      join cli in context.Clientes.IgnoreQueryFilters() on ei.ClienteId equals cli.Id into clis
                      from cli in clis.DefaultIfEmpty()
                      join proj in context.Projetos.IgnoreQueryFilters() on ei.ProjetoId equals proj.Id into projs
                      from proj in projs.DefaultIfEmpty()
                      join mod in context.ModelosAtivo.IgnoreQueryFilters() on ei.ModeloAtivoId equals mod.Id into mods
                      from mod in mods.DefaultIfEmpty()
                      orderby ei.Id
                      select new DiagnosticoItemDto(ei.Id, ei.ExternalItemId, ei.Status, ei.ErrorMessage, ei.ClienteId, ei.ProjetoId, ei.ContratoId,
                          ei.ModeloAtivoId, ei.QuantidadeContratada, ei.QuantidadeImplantada, ei.QuantidadePendente,
                          cli == null ? null : cli.RazaoSocial, proj == null ? null : proj.NomeProjeto, cli == null ? null : cli.CodigoTerceiros,
                          cli == null ? null : cli.NomeFantasia, mod == null ? null : mod.Nome,
                          ativos.Count(a => a.EscopoContratadoItemId == ei.Id), ciclos.Count(c => c.EscopoContratadoItemId == ei.Id),
                          ciclos.Count(c => c.EscopoContratadoItemId == ei.Id && c.ClienteId == null)))
            .ToListAsync(cancellationToken);
    }

    public async Task<(int Total, IReadOnlyList<EscopoItemListDto> Data)> ListEscopoItensAsync(EscopoItemFilter filter, CancellationToken cancellationToken = default)
    {
        var bu = currentBusinessUnit.Id ?? -1;
        var query = from ei in context.EscopoContratadoItens.IgnoreQueryFilters()
                    where ei.BusinessUnitId == bu && ei.DeletedAt == null
                    join cli in context.Clientes.IgnoreQueryFilters() on ei.ClienteId equals cli.Id into clis
                    from cli in clis.DefaultIfEmpty()
                    join proj in context.Projetos.IgnoreQueryFilters() on ei.ProjetoId equals proj.Id into projs
                    from proj in projs.DefaultIfEmpty()
                    join con in context.Contratos.IgnoreQueryFilters() on ei.ContratoId equals con.Id into cons
                    from con in cons.DefaultIfEmpty()
                    join mod in context.ModelosAtivo.IgnoreQueryFilters() on ei.ModeloAtivoId equals mod.Id into mods
                    from mod in mods.DefaultIfEmpty()
                    join fab in context.Fabricantes.IgnoreQueryFilters() on ei.FabricanteId equals fab.Id into fabs
                    from fab in fabs.DefaultIfEmpty()
                    join ta in context.TiposAtivo.IgnoreQueryFilters() on ei.TipoAtivoId equals ta.Id into tas
                    from ta in tas.DefaultIfEmpty()
                    join tec in context.Tecnologias.IgnoreQueryFilters() on ei.TecnologiaId equals tec.Id into tecs
                    from tec in tecs.DefaultIfEmpty()
                    select new EscopoItemRow
                    {
                        Item = ei,
                        ClienteNome = cli == null ? null : cli.RazaoSocial,
                        NomeProjeto = proj == null ? null : proj.NomeProjeto,
                        CodigoProjeto = proj == null ? null : proj.CodigoProjeto,
                        NumeroContrato = con == null ? null : con.NumeroContrato,
                        LojaCodigoTerceiros = cli == null ? null : cli.CodigoTerceiros,
                        LojaNomeFantasia = cli == null ? null : cli.NomeFantasia,
                        Cidade = cli == null ? null : cli.Cidade,
                        Uf = cli == null ? null : cli.Uf,
                        ModeloNome = mod == null ? null : mod.Nome,
                        ModeloPartNumber = mod == null ? null : mod.PartNumber,
                        FabricanteNome = fab == null ? null : fab.Nome,
                        TipoAtivoNome = ta == null ? null : ta.Nome,
                        TecnologiaNome = tec == null ? null : tec.Nome,
                    };

        if (filter.AllowedProjectIds is { } allowed)
        {
            // Projeto liberado, ou item sem projeto (recusado) de importação visível (o applyImportProjectScope sobre ei.integration_import_id). A
            // consulta inteira está sem os filtros globais: a exclusão lógica dos itens da subconsulta vai à mão.
            query = query.Where(r => (r.Item.ProjetoId != null && allowed.Contains(r.Item.ProjetoId.Value))
                                     || (r.Item.ProjetoId == null
                                         && !context.EscopoContratadoItens.IgnoreQueryFilters().Any(esc => esc.IntegrationImportId == r.Item.IntegrationImportId
                                             && esc.DeletedAt == null && esc.ProjetoId != null && !allowed.Contains(esc.ProjetoId.Value))));
        }
        // Projeto ativo (AJ-API-02): só os itens desse Projeto.
        if (filter.SomenteDoProjetoId is { } projetoAtivo) query = query.Where(r => r.Item.ProjetoId == projetoAtivo);
        if (filter.FilterImport) query = query.Where(r => r.Item.IntegrationImportId == filter.ImportId);
        if (filter.FilterCliente) query = query.Where(r => r.Item.ClienteId == filter.ClienteId);
        if (filter.FilterProjeto) query = query.Where(r => r.Item.ProjetoId == filter.ProjetoId);
        if (filter.FilterContrato) query = query.Where(r => r.Item.ContratoId == filter.ContratoId);
        if (filter.FilterModelo) query = query.Where(r => r.Item.ModeloAtivoId == filter.ModeloAtivoId);
        if (filter.Status is { } status) query = query.Where(r => r.Item.Status == status);
        if (filter.Search is { } search)
        {
            var pattern = $"%{search}%"; // sem escapar, como o Node
            query = query.Where(r => (r.ModeloNome != null && EF.Functions.Like(r.ModeloNome, pattern))
                                     || (r.ClienteNome != null && EF.Functions.Like(r.ClienteNome, pattern))
                                     || (r.LojaCodigoTerceiros != null && EF.Functions.Like(r.LojaCodigoTerceiros, pattern))
                                     || (r.LojaNomeFantasia != null && EF.Functions.Like(r.LojaNomeFantasia, pattern))
                                     || (r.NomeProjeto != null && EF.Functions.Like(r.NomeProjeto, pattern))
                                     || (r.Item.ExternalItemId != null && EF.Functions.Like(r.Item.ExternalItemId, pattern))
                                     || (r.Item.PartNumber != null && EF.Functions.Like(r.Item.PartNumber, pattern)));
        }

        var total = await query.CountAsync(cancellationToken);
        if (filter.Offset > int.MaxValue) return (total, []);
        var page = query.OrderByDescending(r => r.Item.Id).AsQueryable();
        if (filter.Offset > 0) page = page.Skip((int)filter.Offset);
        page = page.Take(filter.Take);
        var ativos = AtivosSemFiltro;
        var ciclos = CiclosSemFiltro;
        var data = await page.Select(r => new EscopoItemListDto(r.Item.Id, r.Item.IntegrationImportId, r.Item.ExternalItemId, r.Item.ClienteId,
                r.Item.ProjetoId, r.Item.ContratoId, r.Item.ModeloAtivoId, r.Item.FabricanteId, r.Item.TipoAtivoId, r.Item.TecnologiaId,
                r.Item.PartNumber, r.Item.CodigoTerceirosModelo, r.Item.QuantidadeContratada, r.Item.QuantidadeImplantada, r.Item.QuantidadePendente,
                r.Item.Status, r.Item.Observacao, r.Item.ErrorMessage, r.Item.CreatedAt, r.ClienteNome, r.NomeProjeto, r.CodigoProjeto, r.NumeroContrato,
                r.LojaCodigoTerceiros, r.LojaNomeFantasia, r.Cidade, r.Uf, r.ModeloNome, r.ModeloPartNumber, r.FabricanteNome, r.TipoAtivoNome, r.TecnologiaNome,
                ativos.Count(a => a.EscopoContratadoItemId == r.Item.Id), ciclos.Count(c => c.EscopoContratadoItemId == r.Item.Id)))
            .ToListAsync(cancellationToken);
        return (total, data);
    }

    /// <summary>Projeção intermediária (classe com inicializador, para compor filtros e ordenação depois — guia do arquitetura.md).</summary>
    private sealed class EscopoItemRow
    {
        public EscopoContratadoItem Item { get; init; } = null!;
        public string? ClienteNome { get; init; }
        public string? NomeProjeto { get; init; }
        public string? CodigoProjeto { get; init; }
        public string? NumeroContrato { get; init; }
        public string? LojaCodigoTerceiros { get; init; }
        public string? LojaNomeFantasia { get; init; }
        public string? Cidade { get; init; }
        public string? Uf { get; init; }
        public string? ModeloNome { get; init; }
        public string? ModeloPartNumber { get; init; }
        public string? FabricanteNome { get; init; }
        public string? TipoAtivoNome { get; init; }
        public string? TecnologiaNome { get; init; }
    }
}
