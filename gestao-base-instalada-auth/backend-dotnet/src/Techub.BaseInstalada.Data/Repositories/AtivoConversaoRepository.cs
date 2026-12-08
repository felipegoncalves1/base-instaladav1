using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Ativos;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Configuracoes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Conversão da ABI-12 (bloco B10), de todas as empresas: leituras sem os filtros globais; a gravação é processo de sistema (o escopo da requisição —
/// só do administrador global — passa a processo de sistema para cada registro gravar com a própria empresa), como as conversões dos blocos B02/B05.
/// </summary>
public sealed class AtivoConversaoRepository(BaseInstaladaDbContext context, BusinessUnitContext businessUnit) : IAtivoConversaoRepository
{
    private static readonly string[] Vigentes = [CicloStatus.Pendente, CicloStatus.EmImplantacao, CicloStatus.Ativo];

    public async Task<IReadOnlyList<ContratoConversaoRow>> ListContratosAsync(CancellationToken cancellationToken = default) =>
        await (from c in context.Contratos.IgnoreQueryFilters().AsNoTracking()
               where c.DeletedAt == null
               join b in context.BusinessUnits.IgnoreQueryFilters() on c.BusinessUnitId equals b.Id into bs
               from b in bs.DefaultIfEmpty()
               orderby c.BusinessUnitId, c.Id
               select new ContratoConversaoRow(c.Id, c.BusinessUnitId, b == null ? null : b.Code, c.ProjetoId, c.NumeroContrato))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AtivoConversaoRow>> ListAtivosAsync(CancellationToken cancellationToken = default) =>
        await (from a in context.Ativos.IgnoreQueryFilters().AsNoTracking()
               join b in context.BusinessUnits.IgnoreQueryFilters() on a.BusinessUnitId equals b.Id into bs
               from b in bs.DefaultIfEmpty()
               orderby a.BusinessUnitId, a.Id
               select new AtivoConversaoRow(a.Id, a.BusinessUnitId, b == null ? null : b.Code, a.NumeroSerie, a.Status, a.DeletedAt != null))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Contrato>> ListContratosParaConverterAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        businessUnit.RunAsSystemProcess();
        if (ids.Count == 0) return [];
        var lista = ids.ToList();
        return await context.Contratos.IgnoreQueryFilters().Where(c => lista.Contains(c.Id)).OrderBy(c => c.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Ativo>> ListAtivosParaConverterAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        businessUnit.RunAsSystemProcess();
        if (ids.Count == 0) return [];
        var lista = ids.ToList();
        return await context.Ativos.IgnoreQueryFilters().Where(a => lista.Contains(a.Id)).OrderBy(a => a.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BaseInstaladaCiclo>> ListCiclosVigentesAsync(IReadOnlyCollection<int> ativoIds, CancellationToken cancellationToken = default)
    {
        businessUnit.RunAsSystemProcess();
        if (ativoIds.Count == 0) return [];
        var lista = ativoIds.ToList();
        return await context.BaseInstaladaCiclos.IgnoreQueryFilters()
            .Where(c => lista.Contains(c.AtivoId) && c.DeletedAt == null && Vigentes.Contains(c.Status))
            .OrderBy(c => c.Id).ToListAsync(cancellationToken);
    }

    public Task<string?> FindMarcaAsync(CancellationToken cancellationToken = default) =>
        context.SystemConfigs.Where(c => c.ConfigKey == AtivoConversaoService.MarcaConfigKey).OrderBy(c => c.Id)
            .Select(c => c.ConfigValue).FirstOrDefaultAsync(cancellationToken);

    public void AddMarca(string value) =>
        context.SystemConfigs.Add(new SystemConfig { ConfigKey = AtivoConversaoService.MarcaConfigKey, ConfigValue = value });

    public void AddAuditLog(AuditLog log) => context.AuditLogs.Add(log);
}
