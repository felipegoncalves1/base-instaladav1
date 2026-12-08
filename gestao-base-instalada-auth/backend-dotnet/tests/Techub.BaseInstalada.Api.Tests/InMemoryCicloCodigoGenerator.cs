using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Ciclos;
using Techub.BaseInstalada.Data;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Número do código do ciclo nos testes: o EF InMemory não tem SEQUENCE, então o número é o maior sufixo dos códigos "BI-…"
/// já gravados + 1 — o mesmo valor com que a carga inicializa a SEQUENCE (docs/carga-ciclo-codigo.sql).
/// </summary>
public sealed class InMemoryCicloCodigoGenerator(BaseInstaladaDbContext context) : ICicloCodigoGenerator
{
    public async Task<long> NextNumberAsync(CancellationToken cancellationToken = default)
    {
        var codigos = await context.BaseInstaladaCiclos.IgnoreQueryFilters().Select(c => c.CicloCodigo).ToListAsync(cancellationToken);
        var maior = codigos.Where(c => c.StartsWith("BI-", StringComparison.Ordinal))
            .Select(c => long.TryParse(c[(c.LastIndexOf('-') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .DefaultIfEmpty(0).Max();
        return maior + 1;
    }
}
