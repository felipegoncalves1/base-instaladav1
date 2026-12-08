using Microsoft.Extensions.Logging.Abstractions;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Repositório de acesso em memória: o usuário 5 tem vínculo com a BU 1 (perfil 1), que lê clientes. Empresas 1 e 2 Ativas (situação em
/// <see cref="BusinessUnitStatuses"/>); administradores globais em <see cref="GlobalAdmins"/>; abrangência "Todos os Projetos" em
/// <see cref="GlobalBuAccess"/> e "Projetos selecionados" em <see cref="RestrictedProjects"/>.
/// </summary>
internal sealed class FakeAccessRepository : IAccessRepository
{
    public Dictionary<(int User, int Bu), long> Assignments { get; } = new() { [(5, 1)] = 1 };
    public List<EffectivePermissionDto> Permissions { get; } = [new("clientes", null, false, true, false, false)];
    public Dictionary<int, string> BusinessUnitStatuses { get; } = new() { [1] = EmpresaStatus.Ativa, [2] = EmpresaStatus.Ativa };
    public HashSet<int> GlobalAdmins { get; } = [];
    public HashSet<(int User, int Bu)> GlobalBuAccess { get; } = [];
    public Dictionary<(int User, int Bu), List<int>> RestrictedProjects { get; } = [];

    public Task<IReadOnlyList<BusinessUnitRefDto>> ListBusinessUnitsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<BusinessUnitRefDto>>(BusinessUnitStatuses.Select(b => new BusinessUnitRefDto(b.Key, "BU " + b.Key, "BU" + b.Key, b.Value)).ToList());
    public Task<string?> FindBusinessUnitStatusAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
        Task.FromResult(BusinessUnitStatuses.TryGetValue(businessUnitId, out var status) ? status : null);
    public Task<bool> IsGlobalAdminAsync(int userId, CancellationToken cancellationToken = default) => Task.FromResult(GlobalAdmins.Contains(userId));
    public Task<IReadOnlyList<EffectivePermissionDto>> ListAllPermissionsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<EffectivePermissionDto>>([new("clientes", null, true, true, true, true), new("projetos", null, true, true, true, true)]);

    public Task<User?> FindUserAsync(int userId, CancellationToken cancellationToken = default) => Task.FromResult<User?>(null);
    public Task<IReadOnlyList<UserBusinessUnitDto>> ListAssignmentsAsync(int userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<UserBusinessUnitDto>>(Assignments.Where(a => a.Key.User == userId && BusinessUnitStatuses.ContainsKey(a.Key.Bu))
            .Select(a => new UserBusinessUnitDto(a.Key.Bu, "BU " + a.Key.Bu, "BU" + a.Key.Bu, a.Value, "Perfil", BusinessUnitStatuses[a.Key.Bu])).ToList());
    public Task<long?> FindActiveAssignmentRoleAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Assignments.TryGetValue((userId, businessUnitId), out var role) ? role : (long?)null);
    public Task<IReadOnlyList<EffectivePermissionDto>> ListRolePermissionsAsync(long roleId, bool onlyActiveRolePermissions,
        CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<EffectivePermissionDto>>(Permissions);
    public Task<bool> HasGlobalBuAccessAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default) =>
        Task.FromResult(GlobalBuAccess.Contains((userId, businessUnitId)));
    public Task<(bool HasRestrictedEntries, IReadOnlyList<int> AllowedProjectIds)> GetRestrictedProjectAccessAsync(int userId, int businessUnitId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<(bool, IReadOnlyList<int>)>(RestrictedProjects.TryGetValue((userId, businessUnitId), out var ids) ? (true, ids) : (false, []));
    public Task<bool> BusinessUnitExistsAsync(int businessUnitId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    public Task<string?> GetSystemConfigAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
    public Task<UserPreference?> FindPreferencesAsync(int userId, CancellationToken cancellationToken = default) => Task.FromResult<UserPreference?>(null);
    public Task<string?> FindPhotoVersionAsync(int userId, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
    public Task<int?> FindPermissionIdAsync(string moduleName, CancellationToken cancellationToken = default) => Task.FromResult<int?>(1);
    public Task<RolePermission?> FindRolePermissionAsync(long roleId, int permissionId, CancellationToken cancellationToken = default) =>
        Task.FromResult<RolePermission?>(new RolePermission { CanRead = true });
}

/// <summary>Sessões do servidor em memória (CTX-02): uma sessão por teste, com o retrato montado do <see cref="FakeAccessRepository"/>.</summary>
internal sealed class FakeSessionRepository(FakeAccessRepository access) : ISessionRepository
{
    public UserSession? Session { get; set; }
    public bool HasRefreshToken { get; set; } = true;
    public bool Ended { get; private set; }
    public Dictionary<int, ProjetoContextoRef> Projetos { get; } = [];

    public Task<SessionSnapshot?> FindSnapshotAsync(int sessionId, int userId, CancellationToken cancellationToken = default)
    {
        if (Session is not { } s || s.Id != sessionId || s.UserId != userId || !HasRefreshToken) return Task.FromResult<SessionSnapshot?>(null);
        string? status = s.BusinessUnitId is { } bu && access.BusinessUnitStatuses.TryGetValue(bu, out var st) ? st : null;
        long? role = s.BusinessUnitId is { } b && access.Assignments.TryGetValue((userId, b), out var r) ? r : null;
        return Task.FromResult<SessionSnapshot?>(new SessionSnapshot(s.Id, s.UserId, s.BusinessUnitId, s.ProjetoId, s.BusinessUnitStatus, status,
            s.BusinessUnitId is null ? null : "BU" + s.BusinessUnitId, s.BusinessUnitId is null ? null : "BU " + s.BusinessUnitId, role));
    }

    public Task<UserSession?> FindTrackedAsync(int sessionId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Session?.Id == sessionId ? Session : null);

    public Task<bool> TryChangeContextAsync(int sessionId, int? expectedBusinessUnitId, int? expectedProjetoId, int? businessUnitId, int? projetoId,
        string? businessUnitStatus, CancellationToken cancellationToken = default)
    {
        if (Session is not { } s || s.BusinessUnitId != expectedBusinessUnitId || s.ProjetoId != expectedProjetoId) return Task.FromResult(false);
        (s.BusinessUnitId, s.ProjetoId, s.BusinessUnitStatus) = (businessUnitId, projetoId, businessUnitStatus);
        return Task.FromResult(true);
    }

    public Task<bool> TryChangeStoredStatusAsync(int sessionId, int businessUnitId, string? expectedStatus, string status,
        CancellationToken cancellationToken = default)
    {
        if (Session is not { } s || s.BusinessUnitId != businessUnitId || s.BusinessUnitStatus != expectedStatus) return Task.FromResult(false);
        s.BusinessUnitStatus = status;
        return Task.FromResult(true);
    }

    public Task EndAsync(int sessionId, CancellationToken cancellationToken = default)
    {
        Ended = true;
        Session = null;
        return Task.CompletedTask;
    }

    public Task<ProjetoContextoRef?> FindProjetoAsync(int projetoId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Projetos.TryGetValue(projetoId, out var p) ? p : null);

    public Task<IReadOnlyList<ProjetoContextoRef>> ListProjetosAtivosAsync(int businessUnitId, IReadOnlyCollection<int>? restricao,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ProjetoContextoRef>>(Projetos.Values
            .Where(p => p.BusinessUnitId == businessUnitId && p.Status == "ATIVO" && (restricao is null || restricao.Contains(p.Id)))
            .OrderBy(p => p.Codigo).ToList());

    public Task<(string Codigo, string Nome)?> FindBusinessUnitRefAsync(int businessUnitId, CancellationToken cancellationToken = default) =>
        Task.FromResult<(string, string)?>(("BU" + businessUnitId, "BU " + businessUnitId));
}

/// <summary>
/// Autorização com o contexto da sessão do servidor (bloco B04, CTX-02): a conferência a cada requisição (<see cref="SessionContextService.VerifyAsync"/>)
/// seguida do <see cref="PermissionService"/> — empresa disponível (EMP-03), administrador global (AJ-USR-01), somente consulta centralizada,
/// contexto que deixou de valer (409), sem empresa ativa (403 genérico) e rotas administrativas/da Administração Global.
/// </summary>
public sealed class PermissionServiceTests
{
    private readonly FakeAuditTrail _audit = new();
    private readonly BusinessUnitContext _businessUnit = new();
    private readonly OperationalScopeContext _scope = new();
    private readonly FakeAccessRepository _access = new();
    private readonly SessionContextState _session = new();
    private readonly FakeSessionRepository _sessions;

    public PermissionServiceTests() => _sessions = new FakeSessionRepository(_access);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private User User(string login = "ana") =>
        new User { Login = login, Name = "Ana", Status = UserStatus.Ativo, IsGlobalAdmin = _access.GlobalAdmins.Contains(5) }.WithId(5);

    /// <summary>Sessão com a empresa <paramref name="bu"/> (situação vista = a atual, salvo <paramref name="storedStatus"/>) e a conferência dela.</summary>
    private async Task<(PermissionService Service, SessionVerification Verification)> CreateAsync(int? bu, string login = "ana", int? projetoId = null,
        string? storedStatus = null)
    {
        _sessions.Session = new UserSession
        {
            UserId = 5,
            BusinessUnitId = bu,
            ProjetoId = projetoId,
            BusinessUnitStatus = storedStatus ?? (bu is { } b && _access.BusinessUnitStatuses.TryGetValue(b, out var st) ? st : null),
        }.WithId(1);
        var verification = await new SessionContextService(_sessions, _access, _session, _audit).VerifyAsync(User(login), 1, Ct);
        var service = new PermissionService(new FakeCurrentUser(5, login), _session, new FakeRequestContext(),
            new OperationalScopeService(_access), _scope, _businessUnit, _access, _audit, NullLogger<PermissionService>.Instance);
        return (service, verification);
    }

    private async Task<PermissionService> Create(int? bu, string login = "ana") => (await CreateAsync(bu, login)).Service;

    private static readonly PermissionRequest ReadClientes = new("clientes", PermissionAction.Read, PermissionScope.ActiveBusinessUnit);
    private static readonly PermissionRequest CreateClientes = new("clientes", PermissionAction.Create, PermissionScope.ActiveBusinessUnit);

    [Fact]
    public async Task Sem_empresa_ativa_403_generico_com_a_tentativa_na_trilha()
    {
        _access.GlobalAdmins.Add(5); // o administrador global entra sem contexto; a rota operacional não
        var result = await (await Create(null)).AuthorizeAsync(CreateClientes, Ct);

        Assert.Equal(403, result.Error!.Status);
        Assert.Equal("Você não possui permissão para executar esta ação neste módulo.", result.Error.Message);
        Assert.Equal("FORBIDDEN", result.Error.Code);
        Assert.Equal("ACTIVE_BUSINESS_UNIT_REQUIRED", Assert.Single(result.Error.DetailsOrEmpty)["code"]);
        var entry = Assert.Single(_audit.Entries);
        Assert.Equal("violacao_isolamento", entry.Action);
        Assert.Equal("Sem empresa ativa.", Assert.IsType<Dictionary<string, object?>>(entry.OldValues)["motivo"]);
        Assert.Null(_businessUnit.Id);
    }

    [Fact]
    public async Task Empresa_sem_vinculo_na_sessao_sai_do_contexto_e_responde_409_inclusive_para_o_master_sem_o_privilegio()
    {
        var (service, verification) = await CreateAsync(2, login: "master");
        Assert.Equal(SessionVerification.Ok, verification); // ainda tem a empresa 1: a sessão continua
        Assert.Null(_sessions.Session!.BusinessUnitId);

        var result = await service.AuthorizeAsync(ReadClientes, Ct);
        Assert.Equal(409, result.Error!.Status);
        Assert.Equal("context_invalidated", result.Error.Code);
        Assert.Equal("A empresa selecionada deixou de estar disponível para você. Selecione a empresa para continuar.", result.Error.Message);
        Assert.Equal("contexto_invalidado", Assert.Single(_audit.Entries).Action);
    }

    [Fact]
    public async Task Permissao_negada_traz_modulo_e_acao()
    {
        var result = await (await Create(1)).AuthorizeAsync(CreateClientes, Ct);

        Assert.Equal(403, result.Error!.Status);
        Assert.Equal("Você não possui permissão para executar esta ação neste módulo.", result.Error.Message);
        var detail = Assert.Single(result.Error.DetailsOrEmpty);
        Assert.Equal(["code", "moduleName", "action"], detail.Entries.Select(e => e.Key));
        Assert.Equal("OPERATIONAL_PERMISSION_DENIED", detail["code"]);
        Assert.Equal("create", detail["action"]);
        Assert.Equal("Permissão create negada para o módulo clientes.",
            Assert.IsType<Dictionary<string, object?>>(Assert.Single(_audit.Entries).OldValues)["reason"]);
    }

    [Fact]
    public async Task Permitido_ativa_a_empresa_e_o_escopo_da_requisicao_com_a_abrangencia_explicita()
    {
        _access.GlobalBuAccess.Add((5, 1)); // "Todos os Projetos da empresa"
        var result = await (await Create(1)).AuthorizeAsync(ReadClientes, Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, _businessUnit.Id);
        Assert.Equal("GLOBAL_BU", _scope.Scope!.AccessMode);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Vinculo_sem_abrangencia_nao_da_acesso_a_nenhum_Projeto()
    {
        // AJ-USR-02: sem nenhuma linha de acesso a Projeto, nenhum Projeto (saiu a compatibilidade que dava a empresa inteira).
        Assert.True((await (await Create(1)).AuthorizeAsync(ReadClientes, Ct)).IsSuccess);
        Assert.Equal("PROJECT_RESTRICTED", _scope.Scope!.AccessMode);
        Assert.True(_scope.HasNoProjectAccess());
        Assert.False(_scope.CanAccessProject(10));
    }

    [Fact]
    public async Task Master_sem_o_privilegio_nao_passa_mais_pela_permissao_do_modulo()
    {
        // AJ-USR-01: o login "master" não dá passagem; só o privilégio de administrador global.
        var result = await (await Create(1, login: "master")).AuthorizeAsync(CreateClientes, Ct);
        Assert.Equal(403, result.Error!.Status);
        Assert.Equal("OPERATIONAL_PERMISSION_DENIED", Assert.Single(result.Error.DetailsOrEmpty)["code"]);
    }

    [Fact]
    public async Task Administrador_global_tem_todas_as_permissoes_sem_vinculo_mas_precisa_da_empresa()
    {
        _access.GlobalAdmins.Add(5);
        var semVinculo = await (await Create(2)).AuthorizeAsync(CreateClientes, Ct);
        Assert.True(semVinculo.IsSuccess);
        Assert.Equal(2, _businessUnit.Id);
        Assert.True(_scope.Scope!.IsGlobalAdmin);
        Assert.Equal("GLOBAL_BU", _scope.Scope.AccessMode);

        var semEmpresa = await (await Create(null)).AuthorizeAsync(ReadClientes, Ct);
        Assert.Equal("ACTIVE_BUSINESS_UNIT_REQUIRED", Assert.Single(semEmpresa.Error!.DetailsOrEmpty)["code"]);
    }

    [Fact]
    public async Task Empresa_bloqueada_encerra_a_sessao_de_quem_perde_a_ultima_e_sai_do_contexto_do_administrador_global()
    {
        _access.BusinessUnitStatuses[1] = EmpresaStatus.Bloqueada;
        var (_, comVinculo) = await CreateAsync(1);
        Assert.Equal(SessionVerification.NoCompanyAvailable, comVinculo); // a última empresa disponível: a sessão é encerrada (CTX-01)
        Assert.True(_sessions.Ended);
        var registro = Assert.Single(_audit.Entries);
        Assert.Equal("contexto_invalidado", registro.Action);
        Assert.Equal(true, Assert.IsType<Auditoria.AuditValues>(registro.NewValues)["sessao_encerrada"]);
        Assert.Equal("Empresa Bloqueada.", Assert.IsType<Auditoria.AuditValues>(registro.NewValues)["motivo"]);

        _access.GlobalAdmins.Add(5);
        var (global, verification) = await CreateAsync(1);
        Assert.Equal(SessionVerification.Ok, verification); // o administrador global fica sem contexto, com a sessão
        Assert.Equal(409, (await global.AuthorizeAsync(ReadClientes, Ct)).Error!.Status);
    }

    [Fact]
    public async Task Empresa_inativa_so_para_consulta_do_administrador_global_em_toda_gravacao()
    {
        _access.BusinessUnitStatuses[2] = EmpresaStatus.Inativa;
        _access.GlobalAdmins.Add(5);
        Assert.True((await (await Create(2)).AuthorizeAsync(ReadClientes, Ct)).IsSuccess);

        var gravacao = await (await Create(2)).AuthorizeAsync(CreateClientes, Ct);
        Assert.Equal(403, gravacao.Error!.Status);
        Assert.Equal("Empresa Inativa: somente consulta.", gravacao.Error.Message);
        Assert.Equal("acesso_negado_operacional", _audit.Entries[^1].Action);

        // Rota sem módulo (só a empresa ativa): a gravação (método diferente de GET) também é recusada.
        var semModulo = await (await Create(2)).AuthorizeAsync(PermissionRequest.ActiveBusinessUnitOnly, Ct);
        Assert.Equal("Empresa Inativa: somente consulta.", semModulo.Error!.Message);
    }

    [Fact]
    public async Task Passagem_da_empresa_do_administrador_global_para_somente_consulta_tem_aviso_e_trilha()
    {
        _access.GlobalAdmins.Add(5);
        _access.BusinessUnitStatuses[2] = EmpresaStatus.Encerrada;
        var (service, _) = await CreateAsync(2, storedStatus: EmpresaStatus.Ativa);

        Assert.Equal("context_read_only", _session.Notice!.Code);
        Assert.Equal("A empresa passou a Encerrada: somente consulta.", _session.Notice.Message);
        Assert.True(_session.SomenteConsulta);
        Assert.Equal(EmpresaStatus.Encerrada, _sessions.Session!.BusinessUnitStatus);
        var registro = Assert.Single(_audit.Entries);
        Assert.Equal("contexto_somente_consulta", registro.Action);
        Assert.Equal(EmpresaStatus.Encerrada, Assert.IsType<Auditoria.AuditValues>(registro.NewValues)["situacao"]);
        Assert.True((await service.AuthorizeAsync(ReadClientes, Ct)).IsSuccess); // o contexto continua, só de consulta
    }

    [Fact]
    public async Task Projeto_ativo_que_deixou_de_valer_passa_a_Todos_os_Projetos()
    {
        _access.GlobalBuAccess.Add((5, 1));
        _sessions.Projetos[10] = new ProjetoContextoRef(10, 1, "P1", "Projeto 1", "INATIVO");
        var (service, verification) = await CreateAsync(1, projetoId: 10);

        Assert.Equal(SessionVerification.Ok, verification);
        Assert.Null(_sessions.Session!.ProjetoId);
        Assert.Equal(1, _sessions.Session.BusinessUnitId);
        Assert.Equal("O Projeto selecionado deixou de estar disponível para você. O contexto passou para todos os Projetos.", _session.Notice!.Message);
        var result = await service.AuthorizeAsync(ReadClientes, Ct);
        Assert.Equal(409, result.Error!.Status);
        Assert.Equal("context_invalidated", result.Error.Code);
    }

    [Fact]
    public async Task Sessao_sem_refresh_token_e_sessao_invalida()
    {
        _sessions.HasRefreshToken = false;
        var (_, verification) = await CreateAsync(1);
        Assert.Equal(SessionVerification.SessionMissing, verification);
    }

    [Fact]
    public async Task Rota_administrativa_sem_empresa_ativa_so_para_o_administrador_global()
    {
        // CTX-02: quem não é administrador global precisa da empresa ativa (403 genérico e a tentativa na trilha).
        var usuarios = new PermissionRequest("usuarios", PermissionAction.Read, PermissionScope.Administrative);
        _access.Assignments.Clear(); // sem nenhuma empresa: a sessão é encerrada pela conferência, e a rota recusa
        var result = await (await Create(null)).AuthorizeAsync(usuarios, Ct);

        Assert.Equal(403, result.Error!.Status);
        Assert.Equal("ACTIVE_BUSINESS_UNIT_REQUIRED", Assert.Single(result.Error.DetailsOrEmpty)["code"]);
        Assert.Equal("violacao_isolamento", _audit.Entries[^1].Action);

        _access.GlobalAdmins.Add(5);
        Assert.True((await (await Create(null)).AuthorizeAsync(usuarios, Ct)).IsSuccess);
    }

    [Fact]
    public async Task Rota_do_administrador_global_nega_e_registra_os_demais()
    {
        var result = await (await Create(null)).AuthorizeAsync(PermissionRequest.GlobalAdministratorOnly, Ct);
        Assert.Equal(403, result.Error!.Status);
        Assert.Equal("GLOBAL_ADMIN_REQUIRED", result.Error.Code);
        // (com uma só empresa disponível, a sessão a assumiu — CTX-01 — e a escolha automática também vai para a trilha)
        var negado = Assert.Single(_audit.Entries, e => e.Action == "acesso_negado");
        Assert.Equal("admin_global", negado.Entity);
        Assert.Contains(_audit.Entries, e => e.Action == "contexto_alterado");

        _access.GlobalAdmins.Add(5);
        Assert.True((await (await Create(null)).AuthorizeAsync(PermissionRequest.GlobalAdministratorOnly, Ct)).IsSuccess);
    }

    [Fact]
    public void ErrorType_e_o_status_HTTP() => Assert.Equal(403, new Error(ErrorType.Forbidden, "x").Status);
}
