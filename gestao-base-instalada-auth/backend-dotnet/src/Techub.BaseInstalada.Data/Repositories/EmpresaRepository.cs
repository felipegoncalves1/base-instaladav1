using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Empresas;
using Techub.BaseInstalada.Data.Migrations;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Configuracoes;
using Techub.Core.Data;
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Empresas (<c>business_units</c>, bloco B01). A tabela não tem filtro de BU (é a raiz); o filtro de exclusão lógica vale — as BUs excluídas
/// continuam fora das telas, dos relatórios e da conversão. A unicidade do código e do CNPJ olha a tabela inteira (os índices únicos valem
/// para as excluídas também). Os registros vinculados e a trava da situação leem as outras tabelas sem o filtro de BU (a empresa vem da rota).
/// </summary>
public sealed class EmpresaRepository(BaseInstaladaDbContext context) : IEmpresaRepository
{
    private static readonly string[] BusinessUnitFilter = [TechubDbContext.BusinessUnitFilter];

    private static readonly MethodInfo AnyScopedMethod =
        typeof(EmpresaRepository).GetMethod(nameof(AnyScopedAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    public async Task<(IReadOnlyList<EmpresaListItemDto> Items, int Total)> ListAsync(EmpresaListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var query = context.BusinessUnits.AsNoTracking();
        if (filter.Search is { } search)
        {
            var upper = search.ToUpperInvariant();
            query = query.Where(b => b.Code.ToUpper().Contains(upper) || b.Name.ToUpper().Contains(upper));
        }
        if (filter.Cnpj is { } cnpj) query = query.Where(b => b.Cnpj != null && b.Cnpj.Contains(cnpj));
        if (filter.Status.Count > 0)
        {
            var statuses = filter.Status.ToList();
            query = query.Where(b => statuses.Contains(b.Status));
        }

        var total = await query.CountAsync(cancellationToken);
        IOrderedQueryable<BusinessUnit> ordered = (filter.Sort, filter.Descending) switch
        {
            ("code", false) => query.OrderBy(b => b.Code),
            ("code", true) => query.OrderByDescending(b => b.Code),
            ("razao_social", false) => query.OrderBy(b => b.RazaoSocial),
            ("razao_social", true) => query.OrderByDescending(b => b.RazaoSocial),
            ("cnpj", false) => query.OrderBy(b => b.Cnpj),
            ("cnpj", true) => query.OrderByDescending(b => b.Cnpj),
            ("data_inicio_vigencia", false) => query.OrderBy(b => b.DataInicioVigencia),
            ("data_inicio_vigencia", true) => query.OrderByDescending(b => b.DataInicioVigencia),
            ("data_fim_vigencia", false) => query.OrderBy(b => b.DataFimVigencia),
            ("data_fim_vigencia", true) => query.OrderByDescending(b => b.DataFimVigencia),
            ("status", false) => query.OrderBy(b => b.Status),
            ("status", true) => query.OrderByDescending(b => b.Status),
            ("created_at", false) => query.OrderBy(b => b.CreatedAt),
            ("created_at", true) => query.OrderByDescending(b => b.CreatedAt),
            (_, true) => query.OrderByDescending(b => b.Name),
            _ => query.OrderBy(b => b.Name),
        };
        var rows = await ordered.ThenBy(b => b.Id).Skip(filter.Offset).Take(filter.Limit)
            .Select(b => new EmpresaListItemDto(b.Id, b.Code, b.Name, b.RazaoSocial, b.Cnpj, b.DataInicioVigencia, b.DataFimVigencia, b.Status))
            .ToListAsync(cancellationToken);
        return (rows, total);
    }

    public Task<BusinessUnit?> FindAsync(int id, CancellationToken cancellationToken = default) =>
        context.BusinessUnits.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

    public Task<string?> FindUserNameAsync(int userId, CancellationToken cancellationToken = default) =>
        context.Users.Where(u => u.Id == userId).Select(u => u.Name).FirstOrDefaultAsync(cancellationToken);

    public Task<bool> CodeTakenAsync(string code, int? exceptId, CancellationToken cancellationToken = default)
    {
        var upper = code.ToUpperInvariant();
        // Tabela inteira (inclusive excluídas), como o índice único business_units_code_unique.
        return context.BusinessUnits.IgnoreQueryFilters()
            .AnyAsync(b => b.Code.ToUpper() == upper && (exceptId == null || b.Id != exceptId), cancellationToken);
    }

    public Task<bool> CnpjTakenAsync(string cnpj, int? exceptId, CancellationToken cancellationToken = default) =>
        context.BusinessUnits.IgnoreQueryFilters()
            .AnyAsync(b => b.Cnpj == cnpj && (exceptId == null || b.Id != exceptId), cancellationToken);

    public async Task<bool> HasLinkedRecordsAsync(int id, CancellationToken cancellationToken = default)
    {
        // Vínculos de usuários e acesso por projeto (sem filtro de BU) e toda tabela operacional com business_unit_id, inclusive os
        // registros excluídos logicamente. As trilhas (audit_logs, domain_events) não contam.
        if (await context.UserBusinessUnits.IgnoreQueryFilters().AnyAsync(u => u.BusinessUnitId == id, cancellationToken)) return true;
        if (await context.UserProjectAccesses.IgnoreQueryFilters().AnyAsync(u => u.BusinessUnitId == id, cancellationToken)) return true;
        foreach (var type in context.Model.GetEntityTypes()
                     .Where(e => e.BaseType is null && typeof(IBusinessUnitScoped).IsAssignableFrom(e.ClrType))
                     .Select(e => e.ClrType)
                     .OrderBy(t => t.Name, StringComparer.Ordinal))
        {
            var any = (Task<bool>)AnyScopedMethod.MakeGenericMethod(type).Invoke(this, [id, cancellationToken])!;
            if (await any) return true;
        }
        return false;
    }

    private Task<bool> AnyScopedAsync<TEntity>(int id, CancellationToken cancellationToken) where TEntity : class, IBusinessUnitScoped =>
        context.Set<TEntity>().IgnoreQueryFilters().AnyAsync(e => e.BusinessUnitId == id, cancellationToken);

    public async Task<EmpresaTravaContagem> CountActiveRecordsAsync(int id, CancellationToken cancellationToken = default)
    {
        // Filtro de BU trocado pela empresa da rota; a exclusão lógica continua (registro excluído não trava).
        var clientes = await context.Clientes.IgnoreQueryFilters(BusinessUnitFilter)
            .CountAsync(c => c.BusinessUnitId == id && c.Status == "ATIVO", cancellationToken);
        var projetos = await context.Projetos.IgnoreQueryFilters(BusinessUnitFilter)
            .CountAsync(p => p.BusinessUnitId == id && p.Status == "ATIVO", cancellationToken);
        var contratos = await context.Contratos.IgnoreQueryFilters(BusinessUnitFilter)
            .CountAsync(c => c.BusinessUnitId == id && c.Status == "ATIVO", cancellationToken);
        var ativos = await context.Ativos.IgnoreQueryFilters(BusinessUnitFilter)
            .CountAsync(a => a.BusinessUnitId == id && a.Status == "ATIVO", cancellationToken);
        var ciclos = await context.BaseInstaladaCiclos.IgnoreQueryFilters(BusinessUnitFilter)
            .CountAsync(c => c.BusinessUnitId == id && c.Status != CicloStatus.Encerrado && c.Status != CicloStatus.Cancelado, cancellationToken);
        return new EmpresaTravaContagem(clientes, projetos, contratos, ativos, ciclos);
    }

    public async Task<IReadOnlyList<EmpresaCadastroRow>> ListCadastroAsync(CancellationToken cancellationToken = default) =>
        await context.BusinessUnits.AsNoTracking().OrderBy(b => b.Id)
            .Select(b => new EmpresaCadastroRow(b.Id, b.Code, b.Name, b.Status, b.RazaoSocial, b.Cnpj))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BusinessUnit>> ListParaConversaoAsync(CancellationToken cancellationToken = default)
    {
        // A comparação do código com as maiúsculas fica no C# (o SQL Server compara sem caixa pela collation).
        var candidates = await context.BusinessUnits.OrderBy(b => b.Id).ToListAsync(cancellationToken);
        return candidates.Where(b => !string.Equals(b.Code, BusinessUnit.NormalizarCodigo(b.Code), StringComparison.Ordinal) || b.DataInicioVigencia is null)
            .ToList();
    }

    public Task<string?> FindConversaoMarcaAsync(CancellationToken cancellationToken = default) =>
        context.SystemConfigs.Where(c => c.ConfigKey == B01_EmpresasAdminGlobal.ConversaoConfigKey).OrderBy(c => c.Id)
            .Select(c => c.ConfigValue).FirstOrDefaultAsync(cancellationToken);

    public void AddConversaoMarca(string value) =>
        context.SystemConfigs.Add(new SystemConfig { ConfigKey = B01_EmpresasAdminGlobal.ConversaoConfigKey, ConfigValue = value });

    public void Add(BusinessUnit businessUnit) => context.BusinessUnits.Add(businessUnit);

    public void AddAuditLog(AuditLog log) => context.AuditLogs.Add(log);
}
