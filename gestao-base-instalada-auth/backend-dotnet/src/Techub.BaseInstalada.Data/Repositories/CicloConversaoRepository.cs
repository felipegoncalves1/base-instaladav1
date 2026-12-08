using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Contratos;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>O relatório da conversão do bloco B11 (ABI-07 e ABI-13) em todas as empresas, sem os filtros globais.</summary>
public sealed class CicloConversaoRepository(BaseInstaladaDbContext context) : ICicloConversaoRepository
{
    public const string Marca = "CICLOS_CONVERSAO_ABI07";

    public async Task<CicloConversaoRelatorioDto> RelatorioAsync(CancellationToken cancellationToken = default)
    {
        var ciclos = from c in context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking()
                     join b in context.BusinessUnits.IgnoreQueryFilters() on c.BusinessUnitId equals b.Id into bs
                     from b in bs.DefaultIfEmpty()
                     select new { C = c, Empresa = b == null ? null : b.Code };

        var inativos = await ciclos.Where(x => x.C.Status == CicloStatus.Inativo).OrderBy(x => x.C.Id)
            .Select(x => new CicloConversaoItemDto(x.C.Id, x.C.CicloCodigo, x.C.BusinessUnitId, x.Empresa, x.C.Status, x.C.DataFim))
            .ToListAsync(cancellationToken);
        var semData = await ciclos
            .Where(x => x.C.Status == CicloStatus.Encerrado && x.C.MotivoEncerramento == CicloConversaoInativo.Motivo && x.C.DataEncerramento == null)
            .OrderBy(x => x.C.Id)
            .Select(x => new CicloConversaoItemDto(x.C.Id, x.C.CicloCodigo, x.C.BusinessUnitId, x.Empresa, x.C.Status, null))
            .ToListAsync(cancellationToken);
        var excluidos = await ciclos.Where(x => x.C.DeletedAt != null && x.C.Status != CicloStatus.Cancelado).OrderBy(x => x.C.Id)
            .Select(x => new CicloConversaoItemDto(x.C.Id, x.C.CicloCodigo, x.C.BusinessUnitId, x.Empresa, x.C.Status, x.C.DeletedAt))
            .ToListAsync(cancellationToken);
        var emAditivo = await (from x in ciclos
                               join a in context.Contratos.IgnoreQueryFilters() on x.C.ContratoId equals (int?)a.Id
                               where a.Tipo == ContratoTipo.Aditivo && a.ContratoPaiId == null && x.C.DeletedAt == null
                               orderby x.C.Id
                               select new CicloConversaoItemDto(x.C.Id, x.C.CicloCodigo, x.C.BusinessUnitId, x.Empresa, x.C.Status, null))
            .ToListAsync(cancellationToken);

        var marca = await context.SystemConfigs.IgnoreQueryFilters().AsNoTracking().Where(s => s.ConfigKey == Marca)
            .Select(s => s.ConfigValue).FirstOrDefaultAsync(cancellationToken);
        DateTime? convertidoEm = DateTime.TryParse(marca, CultureInfo.InvariantCulture, DateTimeStyles.None, out var em) ? em : null;
        return new CicloConversaoRelatorioDto(convertidoEm, inativos, semData, excluidos, emAditivo);
    }
}
