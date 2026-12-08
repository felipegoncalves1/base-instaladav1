using Techub.BaseInstalada.Application.Aprovacoes;
using Techub.BaseInstalada.Application.Diretorio;
using Techub.BaseInstalada.Application.Email;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>SMTP de mentira: guarda cada envio (conexão e mensagem) e devolve a falha programada (nulo = sucesso). Não abre conexão.</summary>
public sealed class FakeEmailTransport : IEmailTransport
{
    private readonly List<(SmtpConnection Connection, EmailMessage Message)> _sent = [];

    /// <summary>Mensagem de erro que o "servidor" devolve (nulo = enviado).</summary>
    public string? FailWith { get; set; }

    public IReadOnlyList<(SmtpConnection Connection, EmailMessage Message)> Sent
    {
        get
        {
            lock (_sent) return _sent.ToList();
        }
    }

    public Task<string?> SendAsync(SmtpConnection connection, EmailMessage message, CancellationToken cancellationToken = default)
    {
        lock (_sent) _sent.Add((connection, message));
        return Task.FromResult(FailWith);
    }

    public void Reset()
    {
        lock (_sent) _sent.Clear();
        FailWith = null;
    }
}

/// <summary>
/// AD de mentira: grava conexões, binds e pesquisas; devolve as entradas programadas e as falhas programadas (por etapa). Não abre conexão.
/// </summary>
public sealed class FakeLdapConnector : ILdapConnector
{
    private readonly object _gate = new();

    public List<LdapConnectionSettings> Connections { get; } = [];
    public List<(string Dn, string Password)> Binds { get; } = [];
    public List<(string BaseDn, string Filter, IReadOnlyList<string> Attributes, int SizeLimit, int TimeLimit)> Searches { get; } = [];

    /// <summary>Entradas que a pesquisa devolve.</summary>
    public List<LdapSearchEntry> Entries { get; } = [];

    /// <summary>Falha na conexão (TCP/TLS).</summary>
    public LdapConnectorException? ConnectFailure { get; set; }

    /// <summary>Falha no bind (credencial).</summary>
    public Func<string, string, LdapConnectorException?> BindFailure { get; set; } = (_, _) => null;

    /// <summary>Falha na pesquisa.</summary>
    public LdapConnectorException? SearchFailure { get; set; }

    public static LdapSearchEntry Entry(string dn, params (string Name, string Value)[] attributes) =>
        new(dn, attributes.GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(a => a.Value).ToList(), StringComparer.OrdinalIgnoreCase));

    public Task<ILdapSession> ConnectAsync(LdapConnectionSettings settings, CancellationToken cancellationToken = default)
    {
        lock (_gate) Connections.Add(settings);
        if (ConnectFailure is { } failure) throw failure;
        return Task.FromResult<ILdapSession>(new Session(this));
    }

    public void Reset()
    {
        lock (_gate)
        {
            Connections.Clear();
            Binds.Clear();
            Searches.Clear();
            Entries.Clear();
        }
        ConnectFailure = null;
        SearchFailure = null;
        BindFailure = (_, _) => null;
    }

    private sealed class Session(FakeLdapConnector owner) : ILdapSession
    {
        public Task BindAsync(string dn, string password, CancellationToken cancellationToken = default)
        {
            lock (owner._gate) owner.Binds.Add((dn, password));
            if (owner.BindFailure(dn, password) is { } failure) throw failure;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<LdapSearchEntry>> SearchAsync(string baseDn, string filter, IReadOnlyList<string> attributes, int sizeLimit,
            int timeLimitSeconds, CancellationToken cancellationToken = default)
        {
            lock (owner._gate) owner.Searches.Add((baseDn, filter, attributes, sizeLimit, timeLimitSeconds));
            if (owner.SearchFailure is { } failure) throw failure;
            return Task.FromResult<IReadOnlyList<LdapSearchEntry>>(owner.Entries.ToList());
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>
/// Corridas simuladas nas gravações condicionais (<c>UPDATE ... WHERE</c> + linhas afetadas): com a opção ligada, a operação responde 0 linhas, como
/// se outra requisição tivesse gasto o token ou outro administrador tivesse agido entre a conferência e a gravação. Desligada, usa a implementação
/// real do Data (InMemory).
/// </summary>
public sealed class RaceSimulator
{
    public bool ResetTokenTaken { get; set; }
    public bool ApprovalTokenTaken { get; set; }
    public bool RequestClosed { get; set; }
    public bool UserNoLongerPending { get; set; }

    public void Reset() => ResetTokenTaken = ApprovalTokenTaken = RequestClosed = UserNoLongerPending = false;
}

/// <summary>Decorador do <see cref="IConditionalUpdates"/> para o <see cref="RaceSimulator"/>.</summary>
public sealed class RacingConditionalUpdates(Techub.BaseInstalada.Data.Repositories.ConditionalUpdates inner, RaceSimulator race) : IConditionalUpdates
{
    public Task<int> ConsumeResetTokenAsync(int tokenId, DateTime usedAt, CancellationToken cancellationToken = default) =>
        race.ResetTokenTaken ? Task.FromResult(0) : inner.ConsumeResetTokenAsync(tokenId, usedAt, cancellationToken);

    public Task<int> ConsumeApprovalTokenAsync(int tokenId, DateTime usedAt, CancellationToken cancellationToken = default) =>
        race.ApprovalTokenTaken ? Task.FromResult(0) : inner.ConsumeApprovalTokenAsync(tokenId, usedAt, cancellationToken);

    public Task<int> ClosePendingRequestAsync(int requestId, string status, int? actionedBy, DateTime actionedAt, string? rejectionReason,
        CancellationToken cancellationToken = default) =>
        race.RequestClosed ? Task.FromResult(0) : inner.ClosePendingRequestAsync(requestId, status, actionedBy, actionedAt, rejectionReason, cancellationToken);

    public Task<int> ChangePendingUserStatusAsync(int userId, string status, CancellationToken cancellationToken = default) =>
        race.UserNoLongerPending ? Task.FromResult(0) : inner.ChangePendingUserStatusAsync(userId, status, cancellationToken);
}

/// <summary>DNS de mentira: nomes programados → endereços; nome desconhecido = falha de resolução (o guarda deixa passar, como o Node).</summary>
public sealed class FakeHostResolver : Techub.BaseInstalada.Application.Webhooks.IHostAddressResolver
{
    private readonly Dictionary<string, System.Net.IPAddress[]> _hosts = new(StringComparer.OrdinalIgnoreCase);

    public void Set(string host, params string[] addresses)
    {
        lock (_hosts) _hosts[host] = addresses.Select(System.Net.IPAddress.Parse).ToArray();
    }

    public void Reset()
    {
        lock (_hosts) _hosts.Clear();
    }

    public Task<IReadOnlyList<System.Net.IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken = default)
    {
        lock (_hosts)
            return _hosts.TryGetValue(host, out var addresses)
                ? Task.FromResult<IReadOnlyList<System.Net.IPAddress>>(addresses)
                : throw new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.HostNotFound);
    }
}

/// <summary>
/// Falha de gravação simulada na réplica do catálogo (bloco B05, CAT-03 — "dado preparado no teste"): a inclusão no destino de uma das empresas
/// informadas lança, como um erro do banco naquela empresa. <see cref="ApiFactory.ResetAsync"/> limpa.
/// </summary>
public sealed class ReplicaFalhaSimulada
{
    public HashSet<int> Empresas { get; } = [];

    public void Reset() => Empresas.Clear();
}

/// <summary>Decorador do <see cref="Techub.BaseInstalada.Application.Cadastros.ICatalogoReplicaRepository"/> para a <see cref="ReplicaFalhaSimulada"/>.</summary>
public sealed class FalhandoCatalogoReplicaRepository(Techub.BaseInstalada.Data.Repositories.CatalogoReplicaRepository inner, ReplicaFalhaSimulada falhas)
    : Techub.BaseInstalada.Application.Cadastros.ICatalogoReplicaRepository
{
    public Task<IReadOnlyList<Techub.BaseInstalada.Application.Cadastros.CatalogoRegistroRow>> ListCadastrosAsync(
        Techub.BaseInstalada.Application.Cadastros.CadastroTipo tipo, IReadOnlyCollection<int> empresas, CancellationToken cancellationToken = default) =>
        inner.ListCadastrosAsync(tipo, empresas, cancellationToken);

    public Task<IReadOnlyList<Techub.BaseInstalada.Application.Cadastros.ModeloChaveRow>> ListModelosAsync(IReadOnlyCollection<int> empresas,
        CancellationToken cancellationToken = default) => inner.ListModelosAsync(empresas, cancellationToken);

    public IDisposable LiberarGravacao(int empresaDestino) => inner.LiberarGravacao(empresaDestino);

    public void Add(Techub.BaseInstalada.Domain.Cadastros.ICadastroSimples cadastro)
    {
        if (falhas.Empresas.Contains(cadastro.BusinessUnitId)) throw new InvalidOperationException("Falha simulada na gravação do destino.");
        inner.Add(cadastro);
    }

    public void Add(Techub.BaseInstalada.Domain.Cadastros.ModeloAtivo modelo)
    {
        if (falhas.Empresas.Contains(modelo.BusinessUnitId)) throw new InvalidOperationException("Falha simulada na gravação do destino.");
        inner.Add(modelo);
    }

    public void AddAuditLog(Techub.BaseInstalada.Domain.Auditoria.AuditLog log) => inner.AddAuditLog(log);

    public void DescartarPendentes() => inner.DescartarPendentes();
}

/// <summary>
/// Corrida simulada na cobertura dos ciclos da loja (bloco B07, CLI-05 — operações simultâneas): na próxima vez que uma operação tocar a cobertura
/// (depois de lê-la e antes de gravar), roda antes a ação informada — a "outra operação" que termina primeiro —, uma vez só.
/// <see cref="ApiFactory.ResetAsync"/> desarma.
/// </summary>
public sealed class CorridaDaCobertura
{
    private Func<Task>? _acao;

    public void AntesDoProximoToque(Func<Task> acao) => _acao = acao;

    public void Reset() => _acao = null;

    public Func<Task>? Pegar() => Interlocked.Exchange(ref _acao, null);
}

/// <summary>Decorador do <see cref="Techub.BaseInstalada.Application.VinculosClientes.IVinculoClienteRepository"/> para a <see cref="CorridaDaCobertura"/>.</summary>
public sealed class CorrendoVinculoClienteRepository(Techub.BaseInstalada.Data.Repositories.VinculoClienteRepository inner, CorridaDaCobertura corrida)
    : Techub.BaseInstalada.Application.VinculosClientes.IVinculoClienteRepository
{
    public Task<(IReadOnlyList<Techub.BaseInstalada.Application.VinculosClientes.VinculoClienteRow> Items, int Total)> ListAsync(
        Techub.BaseInstalada.Application.VinculosClientes.VinculoClienteListFilter filter, CancellationToken cancellationToken = default) =>
        inner.ListAsync(filter, cancellationToken);

    public Task<Techub.BaseInstalada.Application.VinculosClientes.VinculoClienteRow?> GetRowAsync(int id, CancellationToken cancellationToken = default) =>
        inner.GetRowAsync(id, cancellationToken);

    public Task<Techub.BaseInstalada.Domain.Clientes.VinculoCliente?> GetAsync(int id, CancellationToken cancellationToken = default) =>
        inner.GetAsync(id, cancellationToken);

    public Task<IReadOnlyList<Techub.BaseInstalada.Domain.Clientes.VinculoCliente>> ListDaLojaAsync(int clienteId, int? projetoId, bool somenteAtivos,
        CancellationToken cancellationToken = default) => inner.ListDaLojaAsync(clienteId, projetoId, somenteAtivos, cancellationToken);

    public Task<IReadOnlyList<Techub.BaseInstalada.Domain.Clientes.VinculoCliente>> ListAtivosDoProjetoAsync(int projetoId,
        CancellationToken cancellationToken = default) => inner.ListAtivosDoProjetoAsync(projetoId, cancellationToken);

    public Task<IReadOnlyList<Techub.BaseInstalada.Domain.Clientes.VinculoCliente>> ListAtivosDoContratoAsync(int contratoId,
        CancellationToken cancellationToken = default) => inner.ListAtivosDoContratoAsync(contratoId, cancellationToken);

    public Task<IReadOnlyList<Techub.BaseInstalada.Application.VinculosClientes.CicloDaLojaRow>> ListCiclosNaoEncerradosAsync(int clienteId, int? projetoId,
        CancellationToken cancellationToken = default) => inner.ListCiclosNaoEncerradosAsync(clienteId, projetoId, cancellationToken);

    public Task<Techub.BaseInstalada.Application.VinculosClientes.VinculoClienteClienteRef?> FindClienteAsync(int clienteId,
        CancellationToken cancellationToken = default) => inner.FindClienteAsync(clienteId, cancellationToken);

    public Task<Techub.BaseInstalada.Application.VinculosClientes.VinculoClienteProjetoRef?> FindProjetoAsync(int projetoId,
        CancellationToken cancellationToken = default) => inner.FindProjetoAsync(projetoId, cancellationToken);

    public Task<Techub.BaseInstalada.Application.VinculosClientes.VinculoClienteContratoRef?> FindContratoAsync(int contratoId,
        CancellationToken cancellationToken = default) => inner.FindContratoAsync(contratoId, cancellationToken);

    public Task<IReadOnlyList<Techub.BaseInstalada.Application.VinculosClientes.VinculoClienteOpcaoClienteDto>> ListOpcoesClientesAsync(
        IReadOnlyList<Techub.BaseInstalada.Application.VinculosClientes.VinculoClienteBuscaPalavra> palavras, bool somenteAtivos, int? id, int limit,
        CancellationToken cancellationToken = default) => inner.ListOpcoesClientesAsync(palavras, somenteAtivos, id, limit, cancellationToken);

    public Task<IReadOnlyList<Techub.BaseInstalada.Application.VinculosClientes.VinculoClienteOpcaoProjetoDto>> ListOpcoesProjetosAsync(string? search,
        IReadOnlyCollection<int>? restrictToProjetoIds, int limit, bool todos = false, CancellationToken cancellationToken = default) =>
        inner.ListOpcoesProjetosAsync(search, restrictToProjetoIds, limit, todos, cancellationToken);

    public Task<IReadOnlyList<Techub.BaseInstalada.Application.VinculosClientes.VinculoClienteOpcaoContratoDto>> ListOpcoesContratosAsync(int projetoId,
        bool todos = false, CancellationToken cancellationToken = default) => inner.ListOpcoesContratosAsync(projetoId, todos, cancellationToken);

    public Task<Techub.BaseInstalada.Domain.Clientes.VinculoClienteCobertura> CoberturaAsync(int clienteId, int businessUnitId,
        CancellationToken cancellationToken = default) => inner.CoberturaAsync(clienteId, businessUnitId, cancellationToken);

    public async Task TocarCoberturaAsync(Techub.BaseInstalada.Domain.Clientes.VinculoClienteCobertura cobertura, CancellationToken cancellationToken = default)
    {
        if (corrida.Pegar() is { } outraOperacao) await outraOperacao();
        await inner.TocarCoberturaAsync(cobertura, cancellationToken);
    }

    public void DescartarRastreados() => inner.DescartarRastreados();

    public void Add(Techub.BaseInstalada.Domain.Clientes.VinculoCliente vinculo) => inner.Add(vinculo);

    public void AddAuditLog(Techub.BaseInstalada.Domain.Auditoria.AuditLog log) => inner.AddAuditLog(log);

    public void AddEvent(Techub.BaseInstalada.Domain.Eventos.DomainEvent domainEvent) => inner.AddEvent(domainEvent);
}

/// <summary>
/// Falha simulada na gravação dos eventos de domínio (bloco B10, ABI-14): armada, o acréscimo do evento à transação da operação falha — a operação é
/// desfeita e responde "Não foi possível registrar a operação. Tente de novo.". <see cref="ApiFactory.ResetAsync"/> desarma.
/// </summary>
public sealed class EventosFalhando
{
    public bool Armado { get; set; }

    /// <summary>Bloco B14: só o evento deste tipo falha (nulo = todos) — ex.: a resposta ao OE da confirmação.</summary>
    public string? SomenteTipo { get; set; }

    public void Reset()
    {
        Armado = false;
        SomenteTipo = null;
    }
}

/// <summary>Decorador do <see cref="Techub.BaseInstalada.Application.Eventos.IDomainEventStore"/> para a <see cref="EventosFalhando"/>.</summary>
public sealed class FalhandoDomainEventStore(Techub.BaseInstalada.Data.Auditing.DomainEventStore inner, EventosFalhando falha)
    : Techub.BaseInstalada.Application.Eventos.IDomainEventStore
{
    public Task<(string? Code, string? Name)?> FindBusinessUnitAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
        inner.FindBusinessUnitAsync(businessUnitId, cancellationToken);

    public Task<string?> FindUserNameAsync(int userId, CancellationToken cancellationToken = default) => inner.FindUserNameAsync(userId, cancellationToken);

    public Task AppendAsync(Techub.BaseInstalada.Domain.Eventos.DomainEvent domainEvent, CancellationToken cancellationToken = default) =>
        inner.AppendAsync(domainEvent, cancellationToken);

    public void Add(Techub.BaseInstalada.Domain.Eventos.DomainEvent domainEvent)
    {
        if (falha.Armado && (falha.SomenteTipo is null || falha.SomenteTipo == domainEvent.EventType))
            throw new InvalidOperationException("Falha simulada na gravação do evento.");
        inner.Add(domainEvent);
    }
}
