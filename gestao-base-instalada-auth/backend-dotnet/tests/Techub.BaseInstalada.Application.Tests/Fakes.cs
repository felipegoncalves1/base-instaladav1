using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Lookups;
using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Eventos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>Atribui o id gerado pelo banco (IDENTITY) numa entidade de teste.</summary>
internal static class EntityIds
{
    private static readonly PropertyInfo IntId = typeof(Entity<int>).GetProperty(nameof(Entity<int>.Id))!;

    public static T WithId<T>(this T entity, int id) where T : Entity<int>
    {
        IntId.SetValue(entity, id);
        return entity;
    }
}

internal sealed class FixedClock(DateTime now) : IClock
{
    public DateTime Now { get; set; } = now;
    public TimeSpan UtcOffset => TimeSpan.FromHours(-3);
    public DateTime UtcNow => DateTime.SpecifyKind(Now - UtcOffset, DateTimeKind.Utc);
}

internal sealed class FakeAuditTrail : IAuditTrail
{
    public List<AuditEntry> Entries { get; } = [];

    public Task LogAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        Entries.Add(entry);
        return Task.CompletedTask;
    }

    public IEnumerable<string> Actions => Entries.Select(e => e.Action);
}

internal sealed class FakeCurrentUser(int? id = 5, string? login = "ana") : ICurrentUser
{
    public bool IsAuthenticated => Id is not null;
    public int? Id { get; set; } = id;
    public string? Login { get; set; } = login;
    public string? Name => "Ana";
    public string? Email => "ana@techub.local";
}

internal sealed class FakeRequestContext : IRequestContext
{
    public string? RequestId => "req_test";
    public string? CorrelationId => "req_test";
    public string? IpAddress => "127.0.0.1";
    public string? UserAgent => "xunit";
    public string? Method => "PUT";
    public string? Path => "/api/v1/clientes/1";
}

internal sealed class FakeDomainEventStore : IDomainEventStore
{
    public List<DomainEvent> Events { get; } = [];

    public Task<(string? Code, string? Name)?> FindBusinessUnitAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
        Task.FromResult<(string? Code, string? Name)?>(("BU1", "Unidade 1"));

    public Task<string?> FindUserNameAsync(int userId, CancellationToken cancellationToken = default) => Task.FromResult<string?>("Ana");

    public Task AppendAsync(DomainEvent domainEvent, CancellationToken cancellationToken = default)
    {
        Events.Add(domainEvent);
        return Task.CompletedTask;
    }

    /// <summary>Bloco B10 (ABI-14): o evento acrescentado à transação do caso de uso.</summary>
    public void Add(DomainEvent domainEvent) => Events.Add(domainEvent);
}

/// <summary>Retratos para os eventos: cada teste informa como montar o da entidade que usa (nulo = inexistente).</summary>
internal sealed class FakeEntitySnapshotService : IEntitySnapshotService
{
    public Func<int, JsonObject?> Cliente { get; set; } = _ => null;
    public Func<int, JsonObject?> Projeto { get; set; } = _ => null;
    public Func<int, JsonObject?> Contrato { get; set; } = _ => null;
    public Func<int, JsonObject?> Localidade { get; set; } = _ => null;
    public Func<int, JsonObject?> Filial { get; set; } = _ => null;
    public Func<int, JsonObject?> Fabricante { get; set; } = _ => null;
    public Func<int, JsonObject?> Tecnologia { get; set; } = _ => null;
    public Func<int, JsonObject?> TipoAtivo { get; set; } = _ => null;
    public Func<int, JsonObject?> ModeloAtivo { get; set; } = _ => null;
    public Func<int, bool, JsonObject?> Ativo { get; set; } = (_, _) => null;
    public Func<int, bool, JsonObject?> Ciclo { get; set; } = (_, _) => null;

    public Task<JsonObject?> AtivoAsync(int id, bool includeCicloAtual = false, CancellationToken cancellationToken = default) =>
        Task.FromResult(Ativo(id, includeCicloAtual));
    public Task<JsonObject?> CicloAsync(int id, bool includeAtivo = true, CancellationToken cancellationToken = default) =>
        Task.FromResult(Ciclo(id, includeAtivo));

    public Task<JsonObject?> ClienteAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult(Cliente(id));
    public Task<JsonObject?> ProjetoAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult(Projeto(id));
    public Task<JsonObject?> ContratoAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult(Contrato(id));
    public Task<JsonObject?> LocalidadeAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult(Localidade(id));
    public Task<JsonObject?> FilialAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult(Filial(id));
    public Task<JsonObject?> FabricanteAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult(Fabricante(id));
    public Task<JsonObject?> TecnologiaAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult(Tecnologia(id));
    public Task<JsonObject?> TipoAtivoAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult(TipoAtivo(id));
    public Task<JsonObject?> ModeloAtivoAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult(ModeloAtivo(id));
}

internal static class Fakes
{
    /// <summary>DomainEventService real sobre o outbox em memória (modo estrito opcional).</summary>
    public static DomainEventService DomainEvents(FakeDomainEventStore store, ICurrentBusinessUnit businessUnit, IClock clock,
        bool strict = false) =>
        new(store, new FakeRequestContext(), businessUnit, clock, Options.Create(new AppEnvironmentOptions { Name = "development" }),
            Options.Create(new DomainEventOptions { StrictMode = strict }), NullLogger<DomainEventService>.Instance);
}

/// <summary>Unidade de trabalho em memória: gravar = atribuir ids aos novos registros do repositório.</summary>
internal sealed class FakeUnitOfWork(Action onSave) : IUnitOfWork
{
    public int Saves { get; private set; }
    public int Transactions { get; private set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saves++;
        onSave();
        return Task.FromResult(1);
    }

    public async Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> work,
        CancellationToken cancellationToken = default) where TResult : Result
    {
        Transactions++;
        return await work(cancellationToken);
    }
}

/// <summary>
/// Repositório de clientes em memória, já "filtrado" pela BU e sem os excluídos (como os filtros globais); as unicidades e a trava consideram também os
/// excluídos, como o repositório real.
/// </summary>
internal sealed class FakeClienteRepository(int businessUnitId) : IClienteRepository
{
    private int _nextId = 100;

    public List<Cliente> Clientes { get; } = [];
    public List<ClienteProjeto> ProjetoLinks { get; } = [];
    public List<ClienteContrato> ContratoLinks { get; } = [];

    /// <summary>Vínculos de Cliente (bloco B07, CLI-04), compartilhados com o <see cref="FakeVinculoClienteRepository"/> do fixture.</summary>
    public List<VinculoCliente> Vinculos { get; } = [];
    public List<ProjetoRef> Projetos { get; } = [];
    public List<ContratoRef> Contratos { get; } = [];
    public HashSet<int> ClientesComCicloAtivo { get; } = [];
    public HashSet<int> ClientesComCiclo { get; } = [];
    public List<ClienteCicloDto> Ciclos { get; } = [];
    public List<Domain.Auditoria.AuditLog> AuditLogs { get; } = [];
    public ClienteListFilter? LastFilter { get; private set; }

    private IEnumerable<Cliente> DaEmpresa => Clientes.Where(c => c.BusinessUnitId == businessUnitId);
    private IEnumerable<Cliente> Visible => DaEmpresa.Where(c => c.DeletedAt == null);

    public void AssignIds()
    {
        foreach (var c in Clientes.Where(c => c.IsTransient)) c.WithId(_nextId++);
        foreach (var l in ProjetoLinks.Where(l => l.IsTransient)) l.WithId(_nextId++);
        foreach (var l in ContratoLinks.Where(l => l.IsTransient)) l.WithId(_nextId++);
        foreach (var v in Vinculos.Where(v => v.IsTransient)) v.WithId(_nextId++);
    }

    public Task<(IReadOnlyList<ClienteListItemDto> Items, int Total)> ListAsync(ClienteListFilter filter, CancellationToken cancellationToken = default)
    {
        LastFilter = filter;
        var items = Visible.Select(ClienteListItemDto.From).ToList();
        return Task.FromResult<(IReadOnlyList<ClienteListItemDto>, int)>((items.Skip(filter.Offset).Take(filter.Limit).ToList(), items.Count));
    }

    public Task<Cliente?> GetAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult(Visible.FirstOrDefault(c => c.Id == id));

    public Task<ClienteCodigoOwner?> FindCodigoTerceirosOwnerAsync(IReadOnlyCollection<string> codigos, int? exceptId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(DaEmpresa.Where(c => c.CodigoTerceiros != null && codigos.Contains(c.CodigoTerceiros) && c.Id != exceptId)
            .Select(c => new ClienteCodigoOwner(c.Id, c.RazaoSocial, c.NomeFantasia)).FirstOrDefault());

    public Task<IReadOnlyList<ClienteEnderecoRow>> ListEnderecosDoCnpjAsync(string cnpj, int? exceptId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ClienteEnderecoRow>>(DaEmpresa.Where(c => c.Cnpj == cnpj && c.Numero != null && c.Id != exceptId)
            .Select(c => new ClienteEnderecoRow(c.Id, c.Endereco, c.Numero, c.Complemento, c.Cep)).ToList());

    public Task<bool> HasVinculoAsync(int clienteId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Vinculos.Any(v => v.ClienteId == clienteId));

    public Task<bool> HasCicloAsync(int clienteId, CancellationToken cancellationToken = default) =>
        Task.FromResult(ClientesComCiclo.Contains(clienteId) || ClientesComCicloAtivo.Contains(clienteId));

    public Task<IReadOnlyList<ClienteVinculoDto>> ListVinculosAsync(int clienteId, IReadOnlyCollection<int>? restrictToProjetoIds,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ClienteVinculoDto>>(Vinculos
            .Where(v => v.ClienteId == clienteId && (restrictToProjetoIds is null || restrictToProjetoIds.Contains(v.ProjetoId)))
            .OrderBy(v => v.VigenciaInicial).ThenBy(v => v.Id)
            .Select(v => new ClienteVinculoDto(v.Id, v.ProjetoId, $"P{v.ProjetoId}", $"Projeto {v.ProjetoId}", v.ContratoId, null,
                VinculoDatas.Texto(v.VigenciaInicial), VinculoDatas.Texto(v.VigenciaFinal), v.Status, v.EncerradoAntesDoInicio))
            .ToList());

    public Task<(int Total, IReadOnlyList<ClienteCicloDto> Items)> ListCiclosAsync(int clienteId, IReadOnlyCollection<int>? restrictToProjetoIds, int limit,
        CancellationToken cancellationToken = default)
    {
        var ciclos = Ciclos.Where(c => restrictToProjetoIds is null || (c.ProjetoId is { } p && restrictToProjetoIds.Contains(p))).ToList();
        return Task.FromResult<(int, IReadOnlyList<ClienteCicloDto>)>((ciclos.Count, ciclos.Take(limit).ToList()));
    }

    public Task<ContratoRef?> FindContratoAsync(int contratoId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Contratos.FirstOrDefault(c => c.Id == contratoId));

    public (string? Search, int Limit)? LastLookup { get; private set; }

    public Task<IReadOnlyList<LookupItemDto<ClienteLookupMeta>>> LookupAsync(string? search, int limit, CancellationToken cancellationToken = default)
    {
        LastLookup = (search, limit);
        return Task.FromResult<IReadOnlyList<LookupItemDto<ClienteLookupMeta>>>(Visible.Where(c => c.Status == "ATIVO")
            .Where(c => search is null || c.RazaoSocial.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.RazaoSocial).Take(limit)
            .Select(c => new LookupItemDto<ClienteLookupMeta>(c.Id, c.RazaoSocial, new ClienteLookupMeta(c.NomeFantasia, c.Cnpj, c.CodigoTerceiros))).ToList());
    }

    public void Add(Cliente cliente) => Clientes.Add(cliente);

    public void AddAuditLog(Domain.Auditoria.AuditLog log) => AuditLogs.Add(log);
}

/// <summary>
/// Vínculos de Cliente em memória (bloco B07) para o <see cref="ClienteService"/> (CLI-06): os vínculos da loja, os ciclos não encerrados por loja,
/// a cobertura (o token das operações simultâneas) e a trilha/eventos gravados na transação. A tela "Vínculos de Clientes" é testada de ponta a ponta
/// (Api, EF InMemory).
/// </summary>
internal sealed class FakeVinculoClienteRepository(List<VinculoCliente> vinculos, List<Domain.Auditoria.AuditLog> auditLogs) : IVinculoClienteRepository
{
    public List<VinculoCliente> Vinculos => vinculos;
    public Dictionary<int, List<CicloDaLojaRow>> CiclosDaLoja { get; } = [];
    public List<VinculoClienteCobertura> Coberturas { get; } = [];
    public List<DomainEvent> Events { get; } = [];
    public int Toques { get; private set; }
    public int Descartes { get; private set; }

    public Task<(IReadOnlyList<VinculoClienteRow> Items, int Total)> ListAsync(VinculoClienteListFilter filter, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<VinculoClienteRow?> GetRowAsync(int id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<VinculoCliente?> GetAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult(vinculos.FirstOrDefault(v => v.Id == id));

    public Task<IReadOnlyList<VinculoCliente>> ListDaLojaAsync(int clienteId, int? projetoId, bool somenteAtivos, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<VinculoCliente>>(vinculos
            .Where(v => v.ClienteId == clienteId && (projetoId is null || v.ProjetoId == projetoId) && (!somenteAtivos || v.IsAtivo))
            .OrderBy(v => v.VigenciaInicial).ThenBy(v => v.Id).ToList());

    public Task<IReadOnlyList<VinculoCliente>> ListAtivosDoProjetoAsync(int projetoId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<VinculoCliente>>(vinculos.Where(v => v.ProjetoId == projetoId && v.IsAtivo).ToList());

    public Task<IReadOnlyList<VinculoCliente>> ListAtivosDoContratoAsync(int contratoId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<VinculoCliente>>(vinculos.Where(v => v.ContratoId == contratoId && v.IsAtivo).ToList());

    public Task<IReadOnlyList<CicloDaLojaRow>> ListCiclosNaoEncerradosAsync(int clienteId, int? projetoId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CicloDaLojaRow>>((CiclosDaLoja.GetValueOrDefault(clienteId) ?? [])
            .Where(c => c.Status is not ("ENCERRADO" or "CANCELADO") && (projetoId is null || c.ProjetoId == projetoId)).ToList());

    public Task<VinculoClienteClienteRef?> FindClienteAsync(int clienteId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<VinculoClienteProjetoRef?> FindProjetoAsync(int projetoId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<VinculoClienteContratoRef?> FindContratoAsync(int contratoId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<IReadOnlyList<VinculoClienteOpcaoClienteDto>> ListOpcoesClientesAsync(IReadOnlyList<VinculoClienteBuscaPalavra> palavras, bool somenteAtivos,
        int? id, int limit, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<IReadOnlyList<VinculoClienteOpcaoProjetoDto>> ListOpcoesProjetosAsync(string? search, IReadOnlyCollection<int>? restrictToProjetoIds,
        int limit, bool todos = false, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<IReadOnlyList<VinculoClienteOpcaoContratoDto>> ListOpcoesContratosAsync(int projetoId, bool todos = false,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<VinculoClienteCobertura> CoberturaAsync(int clienteId, int businessUnitId, CancellationToken cancellationToken = default)
    {
        var cobertura = Coberturas.FirstOrDefault(c => c.ClienteId == clienteId);
        if (cobertura is null)
        {
            cobertura = new VinculoClienteCobertura { ClienteId = clienteId, BusinessUnitId = businessUnitId };
            Coberturas.Add(cobertura);
        }
        return Task.FromResult(cobertura);
    }

    public Task TocarCoberturaAsync(VinculoClienteCobertura cobertura, CancellationToken cancellationToken = default)
    {
        Toques++;
        cobertura.Version++;
        return Task.CompletedTask;
    }

    public void DescartarRastreados() => Descartes++;

    public void Add(VinculoCliente vinculo) => vinculos.Add(vinculo);

    public void AddAuditLog(Domain.Auditoria.AuditLog log) => auditLogs.Add(log);

    public void AddEvent(DomainEvent domainEvent) => Events.Add(domainEvent);
}

/// <summary>Monta o <see cref="ClienteService"/> com os dublês e a BU ativa 1.</summary>
internal sealed class ClienteFixture
{
    public const int BusinessUnitId = 1;

    public FakeClienteRepository Repository { get; } = new(BusinessUnitId);
    public FakeVinculoClienteRepository VinculosRepository { get; }
    public FakeAuditTrail Audit { get; } = new();
    public FakeDomainEventStore Events { get; } = new();
    public FakeEntitySnapshotService Snapshots { get; } = new();
    public FixedClock Clock { get; } = new(new DateTime(2026, 11, 26, 10, 30, 0));
    public OperationalScopeContext Scope { get; } = new();
    public FakeUnitOfWork UnitOfWork { get; }
    public ClienteService Service { get; }

    public ClienteFixture()
    {
        UnitOfWork = new FakeUnitOfWork(Repository.AssignIds);
        var businessUnit = new BusinessUnitContext();
        businessUnit.Activate(BusinessUnitId);
        Scope.Set(new OperationalScope(5, BusinessUnitId, 1, true, [], Permissoes, AccessModes.GlobalBu));
        var domainEvents = Fakes.DomainEvents(Events, businessUnit, Clock);
        Snapshots.Cliente = id => Repository.Clientes.FirstOrDefault(x => x.Id == id) is { } c
            ? new JsonObject
            {
                ["clienteId"] = c.Id, ["clienteRazaoSocial"] = c.RazaoSocial, ["clienteNomeFantasia"] = c.NomeFantasia,
                ["clienteCnpj"] = c.Cnpj, ["clienteLogradouro"] = c.Endereco, ["clienteNumero"] = c.Numero, ["clienteCidade"] = c.Cidade,
                ["clienteCodigoTerceiros"] = c.CodigoTerceiros, ["clienteStatus"] = c.Status, ["businessUnitId"] = c.BusinessUnitId,
                ["businessUnitCodigo"] = "BU1", ["businessUnitNome"] = "Unidade 1",
            }
            : null;
        var direct = new DirectAuditLog(new FakeCurrentUser(), businessUnit, new FakeRequestContext(), Clock);
        VinculosRepository = new FakeVinculoClienteRepository(Repository.Vinculos, Repository.AuditLogs);
        var trilha = new VinculoClienteTrilha(VinculosRepository, direct, domainEvents, new FakeCurrentUser());
        Service = new ClienteService(Repository, UnitOfWork, direct, domainEvents, Snapshots, businessUnit, Scope, new FakeCurrentUser(), Clock,
            VinculosRepository, trilha);
    }

    public void RestrictTo(params int[] projetoIds) =>
        Scope.Set(new OperationalScope(5, BusinessUnitId, 1, false, projetoIds, Permissoes, AccessModes.ProjectRestricted));

    /// <summary>Permissões do usuário do fixture: consultar Vínculos de Clientes (os vínculos aparecem no detalhe — CLI-03/CLI-04).</summary>
    public static readonly IReadOnlyList<EffectivePermissionDto> Permissoes = [new("vinculos_clientes", null, false, true, false, false)];

    /// <summary>Sem a ação consultar em <c>vinculos_clientes</c> (os vínculos não aparecem no detalhe).</summary>
    public void SemConsultarVinculos() =>
        Scope.Set(new OperationalScope(5, BusinessUnitId, 1, true, [], [], AccessModes.GlobalBu));

    /// <summary>Vínculo de Cliente da loja (bloco B07): Ativo, ou Encerrado com a Vigência Final informada.</summary>
    public VinculoCliente AddVinculo(int clienteId, int projetoId, DateTime inicio, DateTime? fim = null, string status = VinculoClienteStatus.Ativo,
        int? contratoId = null)
    {
        var vinculo = VinculoCliente.Create(BusinessUnitId, clienteId, projetoId, contratoId, inicio, fim);
        vinculo.Status = status;
        Repository.Vinculos.Add(vinculo);
        Repository.AssignIds();
        return vinculo;
    }

    /// <summary>Cliente (loja) completo no modelo da CLI-01 (endereço em campos e Código de Terceiros conferido).</summary>
    public Cliente AddCliente(string cnpj = "11222333000181", string endereco = "Rua A", int businessUnitId = BusinessUnitId, string numero = "1",
        string? codigo = "000001/01", string origem = ClienteOrigem.Interno)
    {
        var cliente = Cliente.Create(businessUnitId, "Cliente Teste", "Fantasia", cnpj, endereco, codigo, "ATIVO");
        cliente.Numero = numero;
        cliente.Bairro = "Centro";
        cliente.Cidade = "Campinas";
        cliente.Uf = "SP";
        cliente.Cep = "13010-000";
        cliente.CodigoTerceirosConferido = codigo is not null;
        cliente.Origem = origem;
        Repository.Clientes.Add(cliente);
        Repository.AssignIds();
        return cliente;
    }

    /// <summary>Cliente anterior à CLI-01: endereço numa linha só, sem número, bairro, cidade, UF e CEP.</summary>
    public Cliente AddClienteLegado(string cnpj = "11222333000181", string endereco = "Rua A, 1, Campinas - SP", string? codigo = null)
    {
        var cliente = Cliente.Create(BusinessUnitId, "Cliente Legado", null, cnpj, endereco, codigo, "ATIVO");
        Repository.Clientes.Add(cliente);
        Repository.AssignIds();
        return cliente;
    }
}
