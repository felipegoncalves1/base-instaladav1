using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Application.Conta;
using Techub.BaseInstalada.Application.Diretorio;
using Techub.BaseInstalada.Application.Email;
using Techub.BaseInstalada.Data;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Configuracoes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Data;
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Fixtures gerados (na fase 1, com o Node ainda no ar) pelas bibliotecas do próprio Node — jsonwebtoken e bcrypt — para provar a
/// compatibilidade dos dois backends: mesmos segredos, tokens e hashes. Os valores ficam aqui; não dependem mais do backend Node
/// (desligado na B15 parte 2).
/// </summary>
public static class NodeFixtures
{
    public const string JwtSecret = "compat-test-secret-0123456789-abcdefghij";
    public const string RefreshSecret = "compat-refresh-secret-0123456789-abcdefgh";

    /// <summary>jwt.sign({ userId: 42, login: 'felipe.teste' }, JwtSecret, { expiresIn: '3650d' }).</summary>
    public const string AccessToken =
        "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJ1c2VySWQiOjQyLCJsb2dpbiI6ImZlbGlwZS50ZXN0ZSIsImlhdCI6MTc5NTcxNjU4MiwiZXhwIjoyMTExMDc2NTgyfQ.3lAG1ms2tKeB-prezhn77t5I55EW5vJ-iO2Pq4X0fCI";

    /// <summary>Mesmo token com iat/exp em 2001 (expirado).</summary>
    public const string ExpiredAccessToken =
        "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJ1c2VySWQiOjQyLCJsb2dpbiI6ImZlbGlwZS50ZXN0ZSIsImlhdCI6MTAwMDAwMDAwMCwiZXhwIjoxMDAwMDAwMDYwfQ.d5JcCNIMZtB1jSkVAtfdGa5cUZD5p94Cr4zgfSI-kTk";

    /// <summary>jwt.sign({ userId: 42, tokenId }, RefreshSecret, { expiresIn: '3650d' }) — 209 bytes.</summary>
    public const string RefreshToken =
        "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJ1c2VySWQiOjQyLCJ0b2tlbklkIjoiMGY4ZmFkNWItZDljYi00NjlmLWExNjUtNzA4Njc3Mjg5NTBlIiwiaWF0IjoxNzk1NzE2NTgyLCJleHAiOjIxMTEwNzY1ODJ9.mziCttfCAtJ6JWkUtX03hbmcchLKuNNxFoP9w5eOJGE";

    /// <summary>hashRefreshToken(RefreshToken) no Node: 'sha256:' + hex do SHA-256 do token inteiro.</summary>
    public const string RefreshTokenHash = "sha256:51197486e9844ff9ae7973c43f0b4c66489feaaa34c384c06e5c9208031ee45b";

    /// <summary>Formato antigo (bcrypt.hashSync(RefreshToken, 10)): não casa mais; a migration 20261127150000 apaga esses registros.</summary>
    public const string LegacyBcryptRefreshTokenHash = "$2b$10$KvrAq6IEjrQkwd7czYSK..VZjBkqoDHR07/kjFZTPiyFWsqo2nVle";

    public const string Password = "Senha@Forte123";

    /// <summary>bcrypt.hashSync('Senha@Forte123', 12) no Node.</summary>
    public const string PasswordHash = "$2b$12$X0f.0IsOr0m4eVRtaTwmfOXw/mDtzech2QbHS9a/4rpSrOVO0pdVy";
}

/// <summary>Ids dos dados de referência gravados a cada teste.</summary>
public sealed record SeedData(int Bu1, int Bu2, int BuExcluida, int Ana, int Admin, int Bloqueado, int Provisoria, int Felipe,
    int ProjetoAtivo, int ProjetoInativo, int ProjetoOutraBu, int Contrato);

/// <summary>
/// Sobe a Api em memória com o provider InMemory do EF Core no lugar do SQL Server (como o ApiFactory do techub-oe). Cada
/// teste chama <see cref="ResetAsync"/>: banco novo com os dados de referência.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private volatile string _databaseName = NewName();

    private static string NewName() => $"bi-api-tests-{Guid.NewGuid():N}";

    /// <summary>
    /// Hora do relógio da aplicação (<see cref="IClock"/>, no fuso de São Paulo): a do sistema, ou um instante fixo
    /// (<see cref="AdjustableTimeProvider.Set"/>). Os tokens JWT continuam com a hora do sistema. <see cref="ResetAsync"/> volta à
    /// hora do sistema.
    /// </summary>
    public AdjustableTimeProvider Time { get; } = new();

    /// <summary>SMTP de mentira: grava as mensagens (nenhum teste envia e-mail de verdade).</summary>
    public FakeEmailTransport Email { get; } = new();

    /// <summary>AD de mentira: entradas e falhas programadas (nenhum teste conecta em LDAP de verdade).</summary>
    public FakeLdapConnector Ldap { get; } = new();

    /// <summary>Chave de teste dos segredos de webhook (32 bytes em hex — a mesma dos vetores gerados com o crypto do Node).</summary>
    public const string WebhookTestKey = "000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f";

    /// <summary>DNS de mentira para a política de destino dos webhooks (nenhum teste consulta DNS).</summary>
    public FakeHostResolver Hosts { get; } = new();

    /// <summary>Corridas simuladas nas gravações condicionais (token gasto/solicitação fechada por outra requisição); <see cref="ResetAsync"/> desliga.</summary>
    public RaceSimulator Races { get; } = new();

    /// <summary>Falha de gravação simulada na réplica do catálogo (bloco B05, CAT-03); <see cref="ResetAsync"/> limpa.</summary>
    public ReplicaFalhaSimulada ReplicaFalhas { get; } = new();

    /// <summary>Corrida simulada na cobertura dos ciclos da loja (bloco B07, CLI-05); <see cref="ResetAsync"/> desarma.</summary>
    public CorridaDaCobertura Corridas { get; } = new();

    /// <summary>Falha simulada na gravação dos eventos de domínio (bloco B10, ABI-14); <see cref="ResetAsync"/> desarma.</summary>
    public EventosFalhando EventosFalham { get; } = new();

    /// <summary>Opções das rotas públicas de conta (<c>FRONTEND_URL</c>, <c>EXPOSE_*</c>); <see cref="ResetAsync"/> volta ao padrão.</summary>
    public AccountOptions Account => Services.GetRequiredService<IOptions<AccountOptions>>().Value;

    /// <summary>Endereço do front nos testes (com a barra final que o Node tira).</summary>
    public const string FrontendUrl = "https://bi.techub.test/";

    /// <summary>Pasta dos anexos deste fixture (<c>UPLOAD_DIR</c>), apagada no fim.</summary>
    public string UploadDirectory { get; } = Path.Combine(Path.GetTempPath(), $"bi-api-uploads-{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("NODE_ENV", "test");
        builder.UseSetting("ConnectionStrings:BaseInstalada", "Server=nao-usado;Database=nao-usado");
        builder.UseSetting("JWT_SECRET", NodeFixtures.JwtSecret);
        builder.UseSetting("JWT_EXPIRES_IN", "15m");
        builder.UseSetting("REFRESH_TOKEN_SECRET", NodeFixtures.RefreshSecret);
        builder.UseSetting("REFRESH_TOKEN_EXPIRES_IN", "7d");
        builder.UseSetting("UPLOAD_DIR", UploadDirectory);
        builder.UseSetting("FRONTEND_URL", FrontendUrl);
        builder.UseSetting("SMTP_HOST", "smtp.techub.test"); // reserva do ambiente; o transporte é o dublê (nada é enviado)
        builder.UseSetting("RATE_LIMIT_ENABLED", "false"); // o limite de requisições tem testes próprios (RateLimitApiTests)
        builder.UseSetting("WEBHOOK_ENCRYPTION_KEY", WebhookTestKey); // chave de teste (nunca a do .env)

        builder.ConfigureServices(services =>
        {
            // Rota só dos testes (bloco B04, CTX-03): a verificação "Projeto no contexto" chamada por uma rota, como as telas que seguem o Projeto
            // ativo farão (AJ-CTR-02, AJ-BI-02, AJ-API-02, AJ-CLI-01).
            services.AddControllers().AddApplicationPart(typeof(ProjetoNoContextoTesteController).Assembly);

            foreach (var descriptor in services.Where(d => d.ServiceType == typeof(DbContextOptions<BaseInstaladaDbContext>)
                                                           || d.ServiceType == typeof(IDbContextOptionsConfiguration<BaseInstaladaDbContext>)).ToList())
                services.Remove(descriptor);
            // Opções por escopo: o nome do banco é lido a cada escopo (um banco por teste).
            services.AddDbContext<BaseInstaladaDbContext>((sp, options) => options
                .UseInMemoryDatabase(_databaseName)
                .AddInterceptors(sp.TechubInterceptors()));

            // InMemory não tem SEQUENCE: o código do ciclo usa o "maior sufixo + 1" (o valor com que a carga inicia a SEQUENCE).
            foreach (var descriptor in services.Where(d => d.ServiceType == typeof(Techub.BaseInstalada.Application.Ciclos.ICicloCodigoGenerator)).ToList())
                services.Remove(descriptor);
            services.AddScoped<Techub.BaseInstalada.Application.Ciclos.ICicloCodigoGenerator, InMemoryCicloCodigoGenerator>();

            // Relógio da aplicação com hora ajustável (São Paulo).
            foreach (var descriptor in services.Where(d => d.ServiceType == typeof(IClock)).ToList())
                services.Remove(descriptor);
            services.AddSingleton<IClock>(new SystemClock(Time));

            // SMTP e AD: dublês no lugar do MailKit e da biblioteca LDAP.
            foreach (var descriptor in services.Where(d => d.ServiceType == typeof(IEmailTransport) || d.ServiceType == typeof(ILdapConnector)).ToList())
                services.Remove(descriptor);
            services.AddSingleton<IEmailTransport>(Email);
            services.AddSingleton<ILdapConnector>(Ldap);

            // DNS dos webhooks: dublê.
            foreach (var descriptor in services.Where(d => d.ServiceType == typeof(Techub.BaseInstalada.Application.Webhooks.IHostAddressResolver)).ToList())
                services.Remove(descriptor);
            services.AddSingleton<Techub.BaseInstalada.Application.Webhooks.IHostAddressResolver>(Hosts);

            // Gravações condicionais com as corridas simuladas (o Data real por baixo).
            foreach (var descriptor in services.Where(d => d.ServiceType == typeof(Techub.BaseInstalada.Application.Aprovacoes.IConditionalUpdates)).ToList())
                services.Remove(descriptor);
            services.AddScoped<Techub.BaseInstalada.Data.Repositories.ConditionalUpdates>();
            services.AddScoped<Techub.BaseInstalada.Application.Aprovacoes.IConditionalUpdates>(sp =>
                new RacingConditionalUpdates(sp.GetRequiredService<Techub.BaseInstalada.Data.Repositories.ConditionalUpdates>(), Races));

            // Réplica do catálogo com a falha simulada por empresa de destino (o Data real por baixo).
            foreach (var descriptor in services.Where(d => d.ServiceType == typeof(Techub.BaseInstalada.Application.Cadastros.ICatalogoReplicaRepository)).ToList())
                services.Remove(descriptor);
            services.AddScoped<Techub.BaseInstalada.Data.Repositories.CatalogoReplicaRepository>();
            services.AddScoped<Techub.BaseInstalada.Application.Cadastros.ICatalogoReplicaRepository>(sp =>
                new FalhandoCatalogoReplicaRepository(sp.GetRequiredService<Techub.BaseInstalada.Data.Repositories.CatalogoReplicaRepository>(), ReplicaFalhas));

            // Vínculo de Cliente com a corrida simulada na cobertura dos ciclos da loja (o Data real por baixo).
            foreach (var descriptor in services.Where(d => d.ServiceType == typeof(Techub.BaseInstalada.Application.VinculosClientes.IVinculoClienteRepository)).ToList())
                services.Remove(descriptor);
            services.AddScoped<Techub.BaseInstalada.Data.Repositories.VinculoClienteRepository>();
            services.AddScoped<Techub.BaseInstalada.Application.VinculosClientes.IVinculoClienteRepository>(sp =>
                new CorrendoVinculoClienteRepository(sp.GetRequiredService<Techub.BaseInstalada.Data.Repositories.VinculoClienteRepository>(), Corridas));

            // Eventos de domínio com a falha simulada na gravação (o Data real por baixo) — bloco B10, ABI-14.
            foreach (var descriptor in services.Where(d => d.ServiceType == typeof(Techub.BaseInstalada.Application.Eventos.IDomainEventStore)).ToList())
                services.Remove(descriptor);
            services.AddScoped<Techub.BaseInstalada.Data.Auditing.DomainEventStore>();
            services.AddScoped<Techub.BaseInstalada.Application.Eventos.IDomainEventStore>(sp =>
                new FalhandoDomainEventStore(sp.GetRequiredService<Techub.BaseInstalada.Data.Auditing.DomainEventStore>(), EventosFalham));
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        try
        {
            if (Directory.Exists(UploadDirectory)) Directory.Delete(UploadDirectory, recursive: true);
        }
        catch (IOException)
        {
            // pasta temporária: sobra no máximo um arquivo de teste
        }
    }

    /// <summary>Banco novo com os dados de referência (BUs, perfis, permissões, usuários, projetos e contrato).</summary>
    public async Task<SeedData> ResetAsync()
    {
        _ = Services;
        _databaseName = NewName();
        Time.Set(null);
        Email.Reset();
        Ldap.Reset();
        Races.Reset();
        ReplicaFalhas.Reset();
        Corridas.Reset();
        EventosFalham.Reset();
        Hosts.Reset();
        Account.ExposePasswordResetToken = false;
        Account.ExposeApprovalToken = false;
        Services.GetRequiredService<AccessTokenLifetimeCache>().Clear();
        await using var scope = Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().RunAsSystemProcess();
        var db = scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>();

        var bu1 = new BusinessUnit { Name = "Unidade Alfa", Code = "BU1" };
        var bu2 = new BusinessUnit { Name = "Unidade Beta", Code = "BU2" };
        var buExcluida = new BusinessUnit { Name = "Unidade Excluída", Code = "BU9", DeletedAt = new DateTime(2026, 1, 1) };
        db.BusinessUnits.AddRange(bu1, bu2, buExcluida);
        var admin = new Role { Name = "Administrador" };
        var operador = new Role { Name = "Operador" };
        db.Roles.AddRange(admin, operador);
        var clientes = new Permission { ModuleName = "clientes", Description = "Permissoes de acesso ao modulo clientes" };
        var projetos = new Permission { ModuleName = "projetos", Description = "" };
        db.Permissions.AddRange(clientes, projetos);
        await db.SaveChangesAsync();

        db.RolePermissions.AddRange(
            new RolePermission { RoleId = admin.Id, PermissionId = clientes.Id, CanCreate = true, CanRead = true, CanUpdate = true, CanDelete = true },
            new RolePermission { RoleId = admin.Id, PermissionId = projetos.Id, CanRead = true },
            new RolePermission { RoleId = operador.Id, PermissionId = clientes.Id, CanRead = true });

        User NewUser(string login, string status = UserStatus.Ativo, bool mustChange = false) => new()
        {
            Name = $"Usuário {login}", Email = $"{login}@techub.com.br", Login = login, Status = status, AuthType = UserAuthType.Local,
            PasswordHash = NodeFixtures.PasswordHash, MustChangePassword = mustChange, Department = "TI", Position = "",
        };
        var ana = NewUser("ana");
        var adminUser = NewUser("admin");
        var bloqueado = NewUser("bloqueado", UserStatus.Bloqueado);
        var provisoria = NewUser("provisoria", mustChange: true);
        var felipe = WithId(NewUser("felipe.teste"), 42); // usuário dos tokens gerados pelo Node
        db.Users.AddRange(ana, adminUser, bloqueado, provisoria, felipe);
        await db.SaveChangesAsync();

        db.UserBusinessUnits.AddRange(
            new UserBusinessUnit { UserId = ana.Id, BusinessUnitId = bu1.Id, RoleId = operador.Id },
            new UserBusinessUnit { UserId = adminUser.Id, BusinessUnitId = bu1.Id, RoleId = admin.Id },
            new UserBusinessUnit { UserId = adminUser.Id, BusinessUnitId = bu2.Id, RoleId = admin.Id },
            new UserBusinessUnit { UserId = felipe.Id, BusinessUnitId = bu1.Id, RoleId = admin.Id });
        // AJ-USR-02: abrangência explícita — os vínculos de referência têm "Todos os Projetos da empresa" (GLOBAL_BU); sem linha, nenhum Projeto.
        db.UserProjectAccesses.AddRange(
            new UserProjectAccess { UserId = ana.Id, BusinessUnitId = bu1.Id, AccessType = "GLOBAL_BU" },
            new UserProjectAccess { UserId = adminUser.Id, BusinessUnitId = bu1.Id, AccessType = "GLOBAL_BU" },
            new UserProjectAccess { UserId = adminUser.Id, BusinessUnitId = bu2.Id, AccessType = "GLOBAL_BU" },
            new UserProjectAccess { UserId = felipe.Id, BusinessUnitId = bu1.Id, AccessType = "GLOBAL_BU" });
        db.SystemConfigs.Add(new SystemConfig { ConfigKey = "SESSION_INACTIVITY_MINUTES", ConfigValue = "45" });

        var projetoAtivo = new Projeto { BusinessUnitId = bu1.Id, CodigoProjeto = "PRJ-1", NomeProjeto = "Projeto Ativo" };
        var projetoInativo = new Projeto { BusinessUnitId = bu1.Id, CodigoProjeto = "PRJ-2", NomeProjeto = "Projeto Inativo", Status = "INATIVO" };
        var projetoOutraBu = new Projeto { BusinessUnitId = bu2.Id, CodigoProjeto = "PRJ-3", NomeProjeto = "Projeto da BU 2" };
        db.Projetos.AddRange(projetoAtivo, projetoInativo, projetoOutraBu);
        await db.SaveChangesAsync();
        var contrato = new Contrato { BusinessUnitId = bu1.Id, ProjetoId = projetoAtivo.Id, NumeroContrato = "CT-001" };
        db.Contratos.Add(contrato);
        await db.SaveChangesAsync();

        return new SeedData(bu1.Id, bu2.Id, buExcluida.Id, ana.Id, adminUser.Id, bloqueado.Id, provisoria.Id, felipe.Id,
            projetoAtivo.Id, projetoInativo.Id, projetoOutraBu.Id, contrato.Id);
    }

    private static T WithId<T>(T entity, int id) where T : Entity<int>
    {
        typeof(Entity<int>).GetProperty(nameof(Entity<int>.Id))!.SetValue(entity, id);
        return entity;
    }

    /// <summary>Executa algo direto no banco do teste (processo de sistema, sem filtro de BU).</summary>
    public async Task<T> WithDbAsync<T>(Func<BaseInstaladaDbContext, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().RunAsSystemProcess();
        return await action(scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>());
    }

    /// <summary>
    /// Concede ao perfil (Administrador: admin e felipe.teste; Operador: ana) as ações dos módulos informados, criando a
    /// permissão do módulo se ainda não existir (cada teste tem o banco próprio).
    /// </summary>
    public Task GrantAsync(string roleName, bool create, bool read, bool update, bool delete, params string[] modules) =>
        WithDbAsync(async db =>
        {
            var role = await db.Roles.SingleAsync(r => r.Name == roleName);
            foreach (var module in modules)
            {
                var permission = await db.Permissions.SingleOrDefaultAsync(p => p.ModuleName == module);
                if (permission is null)
                {
                    permission = new Permission { ModuleName = module, Description = $"Módulo {module}" };
                    db.Permissions.Add(permission);
                    await db.SaveChangesAsync();
                }
                var grant = await db.RolePermissions.SingleOrDefaultAsync(rp => rp.RoleId == role.Id && rp.PermissionId == permission.Id);
                if (grant is null)
                {
                    grant = new RolePermission { RoleId = role.Id, PermissionId = permission.Id };
                    db.RolePermissions.Add(grant);
                }
                grant.CanCreate = create;
                grant.CanRead = read;
                grant.CanUpdate = update;
                grant.CanDelete = delete;
            }
            return await db.SaveChangesAsync();
        });

    /// <summary>Concede (ou retira) o privilégio de administrador global (AJ-USR-01) direto no banco do teste.</summary>
    public Task GrantGlobalAdminAsync(int userId, bool value = true) =>
        WithDbAsync(async db =>
        {
            (await db.Users.SingleAsync(u => u.Id == userId)).IsGlobalAdmin = value;
            return await db.SaveChangesAsync();
        });

    /// <summary>
    /// Vínculo do usuário com mais uma empresa Ativa (criada aqui, "Unidade Extra", com "Todos os Projetos da empresa"): com mais de uma empresa
    /// disponível, a sessão sem empresa fica sem empresa (a escolha automática da CTX-01 vale só com uma). Devolve o id da empresa.
    /// </summary>
    public Task<int> LinkExtraCompanyAsync(int userId, string roleName = "Operador") =>
        WithDbAsync(async db =>
        {
            var extra = await db.BusinessUnits.FirstOrDefaultAsync(b => b.Code == "EXTRA");
            if (extra is null)
            {
                extra = new BusinessUnit { Name = "Unidade Extra", Code = "EXTRA" };
                db.BusinessUnits.Add(extra);
                await db.SaveChangesAsync();
            }
            var role = await db.Roles.SingleAsync(r => r.Name == roleName);
            db.UserBusinessUnits.Add(new UserBusinessUnit { UserId = userId, BusinessUnitId = extra.Id, RoleId = role.Id });
            db.UserProjectAccesses.Add(new UserProjectAccess { UserId = userId, BusinessUnitId = extra.Id, AccessType = "GLOBAL_BU" });
            await db.SaveChangesAsync();
            return extra.Id;
        });

    /// <summary>Todas as ações dos módulos para o perfil Administrador.</summary>
    public Task GrantAdminAsync(params string[] modules) => GrantAsync("Administrador", true, true, true, true, modules);

    /// <summary>Acesso PROJECT_RESTRICTED do usuário na BU, só aos projetos informados (nenhum = sem acesso a projeto).</summary>
    public Task RestrictProjectsAsync(int userId, int businessUnitId, params int[] projetoIds) =>
        WithDbAsync(async db =>
        {
            // Troca a abrangência: sai "Todos os Projetos da empresa" (GLOBAL_BU), entram os "Projetos selecionados".
            foreach (var global in await db.UserProjectAccesses
                         .Where(a => a.UserId == userId && a.BusinessUnitId == businessUnitId && a.AccessType == "GLOBAL_BU").ToListAsync())
            {
                global.Ativo = false;
                global.DeletedAt = new DateTime(2026, 1, 1);
            }
            db.UserProjectAccesses.Add(new UserProjectAccess { UserId = userId, BusinessUnitId = businessUnitId, AccessType = "PROJECT_RESTRICTED" });
            foreach (var projetoId in projetoIds)
                db.UserProjectAccesses.Add(new UserProjectAccess
                {
                    UserId = userId, BusinessUnitId = businessUnitId, ProjetoId = projetoId, AccessType = "PROJECT_RESTRICTED",
                });
            return await db.SaveChangesAsync();
        });

    /// <summary>
    /// Sessão do servidor (bloco B04, CTX-02) do usuário, com o contexto informado (empresa e Projeto ativos; nulos = sem empresa / "Todos os
    /// Projetos") e um refresh token valendo — como o login deixa. Devolve o id da sessão.
    /// </summary>
    public int CreateSession(int userId, int? businessUnitId = null, int? projetoId = null) =>
        WithDbAsync(async db =>
        {
            var status = businessUnitId is { } bu
                ? await db.BusinessUnits.IgnoreQueryFilters().Where(b => b.Id == bu).Select(b => b.Status).FirstOrDefaultAsync()
                : null;
            var session = new UserSession { UserId = userId, BusinessUnitId = businessUnitId, ProjetoId = projetoId, BusinessUnitStatus = status };
            db.UserSessions.Add(session);
            await db.SaveChangesAsync();
            db.RefreshTokens.Add(new RefreshToken
            {
                UserId = userId, SessionId = session.Id, TokenHash = $"sha256:teste-{Guid.NewGuid():N}", ExpiresAt = new DateTime(2099, 1, 1),
            });
            await db.SaveChangesAsync();
            return session.Id;
        }).GetAwaiter().GetResult();

    /// <summary>Token de acesso emitido pela própria Api (mesmo formato do Node), com uma sessão nova do servidor no contexto informado.</summary>
    public string TokenFor(int userId, string login, int? businessUnitId = null, int? projetoId = null) =>
        Services.GetRequiredService<IAuthTokenService>().CreateAccessToken(userId, login, 15, CreateSession(userId, businessUnitId, projetoId));

    /// <summary>Token de acesso de uma sessão já existente.</summary>
    public string TokenForSession(int userId, string login, int sessionId) =>
        Services.GetRequiredService<IAuthTokenService>().CreateAccessToken(userId, login, 15, sessionId);

    /// <summary>
    /// Cliente HTTP autenticado numa sessão do servidor com a empresa ativa (se informada) e o Projeto ativo (se informado) — o contexto vem só da
    /// sessão (CTX-02); o cabeçalho <c>x-business-unit-id</c> deixou de ser lido.
    /// </summary>
    public HttpClient ClientFor(int userId, string login, int? businessUnitId = null, int? projetoId = null)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TokenFor(userId, login, businessUnitId, projetoId));
        return client;
    }

    /// <summary>Cliente HTTP autenticado numa sessão já existente.</summary>
    public HttpClient ClientForSession(int userId, string login, int sessionId)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TokenForSession(userId, login, sessionId));
        return client;
    }
}

/// <summary>Hora dos testes: a do sistema, ou um instante fixo.</summary>
public sealed class AdjustableTimeProvider : TimeProvider
{
    private DateTimeOffset? _fixed;

    /// <summary>Instante fixo (nulo = hora do sistema).</summary>
    public void Set(DateTimeOffset? instant) => _fixed = instant;

    public override DateTimeOffset GetUtcNow() => _fixed ?? base.GetUtcNow();
}

/// <summary>Leitura das respostas no formato do contrato.</summary>
public static class Http
{
    public static async Task<JsonElement> JsonAsync(this HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    /// <summary>Nomes das propriedades na ordem em que vieram.</summary>
    public static string[] Keys(this JsonElement element) => element.EnumerateObject().Select(p => p.Name).ToArray();

    public static StringContent Body(string json) => new(json, Encoding.UTF8, "application/json");

    public static Task<HttpResponseMessage> PostJsonAsync(this HttpClient client, string url, object body) =>
        client.PostAsJsonAsync(url, body);

    /// <summary>Confere o envelope de erro do Node e devolve o objeto <c>error</c>.</summary>
    public static JsonElement AssertError(this JsonElement json, string code, string message)
    {
        Assert.Equal(["success", "error", "message", "metadata"], json.Keys());
        Assert.False(json.GetProperty("success").GetBoolean());
        var error = json.GetProperty("error");
        Assert.Equal(["code", "message", "details"], error.Keys());
        Assert.Equal(code, error.GetProperty("code").GetString());
        Assert.Equal(message, error.GetProperty("message").GetString());
        Assert.Equal(message, json.GetProperty("message").GetString());
        Assert.Equal(["requestId", "correlationId"], json.GetProperty("metadata").Keys());
        return error;
    }

    /// <summary>Confere o envelope de sucesso e devolve <c>data</c>.</summary>
    public static JsonElement AssertSuccess(this JsonElement json, string message)
    {
        Assert.Equal(["success", "message", "data", "metadata"], json.Keys());
        Assert.True(json.GetProperty("success").GetBoolean());
        Assert.Equal(message, json.GetProperty("message").GetString());
        return json.GetProperty("data");
    }

    public static void AssertIsoUtc(this JsonElement value) =>
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z$", value.GetString());
}
