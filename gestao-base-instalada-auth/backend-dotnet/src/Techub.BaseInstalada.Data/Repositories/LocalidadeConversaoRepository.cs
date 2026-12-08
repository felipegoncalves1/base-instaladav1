using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Configuracoes;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>
/// Dados da conversão da CLI-07 (relatório e execução acionados só pelo administrador global): o mesmo processo de sistema da migração
/// <c>B08_ConversaoLocalidades</c>, com todos os registros de todas as empresas, inclusive os excluídos logicamente. A data efetiva da inativação do
/// cliente vem da trilha: a última <c>inativacao_cliente</c> (CLI-06); senão a exclusão lógica anterior gravada pela conversão da CLI-06
/// (<c>conversao_cliente</c>, <c>deleted_at</c> anterior); senão a última alteração do cliente.
/// </summary>
public sealed class LocalidadeConversaoRepository(BaseInstaladaDbContext context, BusinessUnitContext businessUnit) : ILocalidadeConversaoRepository
{
    public const string LocalidadesModule = "localidades";

    public async Task<ConversaoLocalidadesDados> LoadAsync(CancellationToken cancellationToken = default)
    {
        var localidades = await context.Localidades.IgnoreQueryFilters().AsNoTracking().OrderBy(l => l.Id)
            .Select(l => new ConversaoLocalidadeRow(l.Id, l.BusinessUnitId, l.ClienteId, l.CodigoLocalidade, l.Nome, l.TipoLocalidade, l.CnpjUnidade,
                l.Endereco, l.Numero, l.Complemento, l.Bairro, l.Cidade, l.Estado, l.Cep, l.ResponsavelNome, l.ResponsavelEmail, l.ResponsavelTelefone,
                l.CodigoTerceiros, l.Status, l.DeletedAt, l.UpdatedAt))
            .ToListAsync(cancellationToken);

        var clientes = await context.Clientes.IgnoreQueryFilters().AsNoTracking().OrderBy(c => c.Id).ToListAsync(cancellationToken);
        var inativos = clientes.Where(c => c.Status == ClienteStatus.Inativo).Select(c => c.Id).ToList();
        var trilha = inativos.Count == 0
            ? []
            : await context.AuditLogs.AsNoTracking()
                .Where(a => a.Entity == "clientes" && a.RecordId != null && inativos.Contains(a.RecordId.Value)
                            && (a.Action == "inativacao_cliente" || a.Action == "conversao_cliente"))
                .Select(a => new { a.RecordId, a.Action, a.CreatedAt, a.OldValues })
                .ToListAsync(cancellationToken);
        var datas = trilha.GroupBy(a => a.RecordId!.Value).ToDictionary(g => g.Key, g =>
            g.Where(a => a.Action == "inativacao_cliente" && a.CreatedAt is not null).Select(a => (DateTime?)a.CreatedAt!.Value.Date).Max()
            ?? g.Where(a => a.Action == "conversao_cliente").Select(a => DeletedAtAnterior(a.OldValues)).Max());
        var clienteRows = clientes.Select(c => new ConversaoClienteRow(c.Id, c.BusinessUnitId, c.RazaoSocial, c.NomeFantasia, c.Cnpj, c.Endereco, c.Numero,
                c.Complemento, c.Bairro, c.Cidade, c.Uf, c.Cep, c.CodigoTerceiros, c.CodigoTerceirosConferido, c.Status,
                c.Status == ClienteStatus.Inativo ? (datas.TryGetValue(c.Id, out var d) && d is not null ? d : c.UpdatedAt.Date) : null))
            .ToList();

        var ciclos = await context.BaseInstaladaCiclos.IgnoreQueryFilters().AsNoTracking().OrderBy(y => y.Id)
            .Select(y => new ConversaoCicloRow(y.Id, y.BusinessUnitId, y.ClienteId, y.LocalidadeId, y.ProjetoId, y.ContratoId, y.Status, y.DeletedAt != null,
                y.DataNfSaida, y.DataAtivacao))
            .ToListAsync(cancellationToken);

        var ligacoes = await context.ClienteProjetos.IgnoreQueryFilters().AsNoTracking().OrderBy(o => o.Id)
            .Select(o => new ConversaoLigacaoRow(VinculoClienteOrigem.ClienteProjetos, o.Id, o.BusinessUnitId, o.ClienteId, o.ProjetoId, null, null, o.Ativo,
                o.DeletedAt, o.UpdatedAt))
            .ToListAsync(cancellationToken);
        ligacoes.AddRange(await (from o in context.ClienteContratos.IgnoreQueryFilters().AsNoTracking()
                                 join k in context.Contratos.IgnoreQueryFilters() on o.ContratoId equals k.Id
                                 orderby o.Id
                                 select new ConversaoLigacaoRow(VinculoClienteOrigem.ClienteContratos, o.Id, o.BusinessUnitId, o.ClienteId, k.ProjetoId,
                                     o.ContratoId, k.Tipo, o.Ativo, o.DeletedAt, o.UpdatedAt))
            .ToListAsync(cancellationToken));

        var vinculos = await context.VinculosClientes.IgnoreQueryFilters().AsNoTracking().OrderBy(v => v.Id)
            .Select(v => new ConversaoVinculoRow(v.Id, v.ClienteId, v.ProjetoId, v.ContratoId, v.VigenciaInicial, v.VigenciaFinal, v.EncerradoAntesDoInicio))
            .ToListAsync(cancellationToken);

        var empresas = await context.BusinessUnits.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Code, cancellationToken);
        var projetos = await context.Projetos.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.CodigoProjeto, cancellationToken);
        var contratos = await context.Contratos.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(k => k.Id, k => k.NumeroContrato, cancellationToken);
        return new ConversaoLocalidadesDados(localidades, clienteRows, ciclos, ligacoes, vinculos, empresas, projetos, contratos);
    }

    /// <summary>O <c>deleted_at</c> anterior da trilha <c>conversao_cliente</c> (CLI-06), como data; ausente ou ilegível = nulo.</summary>
    private static DateTime? DeletedAtAnterior(string? oldValues)
    {
        if (string.IsNullOrEmpty(oldValues)) return null;
        try
        {
            using var json = JsonDocument.Parse(oldValues);
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("deleted_at", out var valor)
                   && valor.ValueKind == JsonValueKind.String
                   && DateTime.TryParse(valor.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)
                ? data.Date
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public Task<string?> FindMarcaAsync(CancellationToken cancellationToken = default) =>
        context.SystemConfigs.Where(c => c.ConfigKey == LocalidadeConversaoService.MarcaConfigKey).OrderBy(c => c.Id)
            .Select(c => c.ConfigValue).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Cliente>> ListClientesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        businessUnit.RunAsSystemProcess();
        if (ids.Count == 0) return [];
        var lista = ids.ToList();
        return await context.Clientes.IgnoreQueryFilters().Where(c => lista.Contains(c.Id)).OrderBy(c => c.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BaseInstaladaCiclo>> ListCiclosAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        businessUnit.RunAsSystemProcess();
        if (ids.Count == 0) return [];
        var lista = ids.ToList();
        return await context.BaseInstaladaCiclos.IgnoreQueryFilters().Where(y => lista.Contains(y.Id)).OrderBy(y => y.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<VinculoCliente>> ListVinculosAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        businessUnit.RunAsSystemProcess();
        if (ids.Count == 0) return [];
        var lista = ids.ToList();
        return await context.VinculosClientes.IgnoreQueryFilters().Where(v => lista.Contains(v.Id)).OrderBy(v => v.Id).ToListAsync(cancellationToken);
    }

    public void Add(Cliente cliente)
    {
        businessUnit.RunAsSystemProcess();
        context.Clientes.Add(cliente);
    }

    public void Add(VinculoCliente vinculo)
    {
        businessUnit.RunAsSystemProcess();
        context.VinculosClientes.Add(vinculo);
    }

    public void Add(VinculoClienteOrigem origem)
    {
        businessUnit.RunAsSystemProcess();
        context.VinculosClientesOrigens.Add(origem);
    }

    public void AddAuditLog(AuditLog log) => context.AuditLogs.Add(log);

    public void AddMarca(string value) =>
        context.SystemConfigs.Add(new SystemConfig { ConfigKey = LocalidadeConversaoService.MarcaConfigKey, ConfigValue = value });

    public async Task RemoverModuloLocalidadesAsync(DateTime agora, CancellationToken cancellationToken = default)
    {
        var permissao = await context.Permissions.Where(p => p.ModuleName == LocalidadesModule).ToListAsync(cancellationToken);
        if (permissao.Count == 0) return;
        var ids = permissao.Select(p => p.Id).ToList();
        foreach (var concessao in await context.RolePermissions.Where(rp => ids.Contains(rp.PermissionId)).ToListAsync(cancellationToken))
            concessao.DeletedAt = agora;
        foreach (var p in permissao) p.DeletedAt = agora;
    }
}
