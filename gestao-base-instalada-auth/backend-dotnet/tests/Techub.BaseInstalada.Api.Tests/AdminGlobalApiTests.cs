using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Ciclos;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B01 — AJ-USR-01 (privilégio de administrador global): todas as permissões sem vínculo (com a escolha da empresa), as mesmas regras de
/// negócio, concessão e retirada só pelo administrador global com o último preservado, fim da passagem do <c>master</c> e do Administrador sem
/// empresa, e o relatório dos Administradores.
/// </summary>
public sealed class AdminGlobalApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await factory.ResetAsync();
        await factory.GrantAdminAsync("usuarios");
        await factory.GrantGlobalAdminAsync(_s.Admin);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonElement> SendAsync(HttpClient client, HttpMethod method, string url, string? json, HttpStatusCode status)
    {
        using var request = new HttpRequestMessage(method, url);
        if (json is not null) request.Content = Http.Body(json);
        var response = await client.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(status == response.StatusCode, $"{method} {url}: {(int)response.StatusCode} {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private Task<int> UsuarioAsync(string login, bool globalAdmin) => factory.WithDbAsync(async db =>
    {
        var user = new User
        {
            Name = $"Usuário {login}", Email = $"{login}@techub.com.br", Login = login, Status = UserStatus.Ativo, AuthType = UserAuthType.Local,
            PasswordHash = NodeFixtures.PasswordHash, IsGlobalAdmin = globalAdmin,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
        return user.Id;
    });

    private Task<List<Domain.Auditoria.AuditLog>> AuditAsync(string action) =>
        factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync(Ct));

    // ── Privilégio ────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Administrador_global_sem_vinculo_escolhe_a_empresa_e_consulta_clientes_com_a_escolha_na_trilha()
    {
        var global = await UsuarioAsync("global", globalAdmin: true);
        var client = factory.ClientFor(global, "global");
        var me = (await SendAsync(client, HttpMethod.Get, "/api/auth/me", null, HttpStatusCode.OK)).GetProperty("data");
        Assert.True(me.GetProperty("isGlobalAdmin").GetBoolean());
        // Precisa escolher a empresa: as duas Ativas (a excluída fica de fora), sem vínculo (perfil "Administrador global").
        Assert.True(me.GetProperty("requiresBusinessUnitSelection").GetBoolean());
        Assert.Equal(JsonValueKind.Null, me.GetProperty("activeBusinessUnit").ValueKind);
        var empresas = me.GetProperty("businessUnits").EnumerateArray().ToList();
        Assert.Equal([_s.Bu1, _s.Bu2], empresas.Select(e => e.GetProperty("business_unit_id").GetInt32()));
        Assert.All(empresas, e => Assert.Equal(("Administrador global", 0), (e.GetProperty("role_name").GetString(), e.GetProperty("role_id").GetInt32())));

        var escolha = (await SendAsync(client, HttpMethod.Post, "/api/v1/auth/active-business-unit", $$"""{"businessUnitId":{{_s.Bu2}}}""", HttpStatusCode.OK))
            .GetProperty("data");
        Assert.Equal(_s.Bu2, escolha.GetProperty("activeBusinessUnitId").GetInt32());
        Assert.Contains(escolha.GetProperty("permissions").EnumerateArray(), p => p.GetProperty("module_name").GetString() == "clientes"
            && p.GetProperty("can_read").GetBoolean() && p.GetProperty("can_delete").GetBoolean());
        // CTX-05: a escolha do administrador global vai para a trilha num registro só (contexto_alterado), dizendo se é "somente consulta".
        var trilha = await AuditAsync("contexto_alterado");
        Assert.Equal((global, (int?)_s.Bu2), (Assert.Single(trilha).ActorUserId!.Value, trilha[0].BusinessUnitId));
        Assert.Contains("\"administrador_global\":true,\"somente_consulta\":false", trilha[0].NewValues);

        (await SendAsync(factory.ClientFor(global, "global", _s.Bu2), HttpMethod.Get, "/api/v1/clientes", null, HttpStatusCode.OK))
            .AssertSuccess("Clientes listados com sucesso.");
        // Sem empresa escolhida (outra sessão), a consulta operacional continua pedindo a empresa.
        (await SendAsync(factory.ClientFor(global, "global"), HttpMethod.Get, "/api/v1/clientes", null, HttpStatusCode.Forbidden))
            .AssertError("FORBIDDEN", "Você não possui permissão para executar esta ação neste módulo.");
    }

    [Fact]
    public async Task Administrador_global_recebe_a_mesma_recusa_das_regras_de_negocio()
    {
        // Bloco B03 (PRJ-03): o encerramento do Projeto com ciclo não encerrado é recusado para o administrador global como para qualquer usuário
        // (o privilégio dá só autorização: as travas valem igual).
        var seed = await CicloTestData.SeedAsync(factory);
        await factory.GrantAdminAsync("projetos");
        await factory.GrantGlobalAdminAsync(seed.Base.Admin);
        var ciclo = await CicloTestData.AddCicloAsync(factory, seed.Base.Bu1, "BI-2026-000777", seed.Ativo1, c =>
        {
            c.ProjetoId = seed.Base.ProjetoAtivo;
            c.Status = CicloStatus.Pendente; // não encerrado (inclusive Pendente)
        });
        // O projeto também tem o Contrato Ativo do seed: as duas travas, as duas mensagens.
        const string recusa = "O projeto tem Ciclos da Base Instalada não encerrados e não pode ser encerrado nem cancelado. "
                              + "O projeto tem Contratos Ativos e não pode ser encerrado nem cancelado.";
        foreach (var (usuario, login) in new[] { (seed.Base.Admin, "admin"), (seed.Base.Felipe, "felipe.teste") })
        {
            var error = (await SendAsync(factory.ClientFor(usuario, login, seed.Base.Bu1), HttpMethod.Post,
                $"/api/v1/projetos/{seed.Base.ProjetoAtivo}/encerrar", """{"justificativa":"Fim do projeto"}""", HttpStatusCode.Conflict))
                .AssertError("PROJETO_COM_PENDENCIAS", recusa);
            Assert.Contains(error.GetProperty("details").EnumerateArray(), d => d.TryGetProperty("ciclo_id", out var id) && id.GetInt32() == ciclo);
        }
        Assert.Equal("ATIVO", await factory.WithDbAsync(db => db.Projetos.Where(p => p.Id == seed.Base.ProjetoAtivo).Select(p => p.Status).SingleAsync(Ct)));
    }

    // ── Concessão e retirada ──────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Concessao_por_quem_nao_tem_o_privilegio_e_negada_e_registrada()
    {
        (await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1), HttpMethod.Put, $"/api/users/{_s.Ana}/global-admin",
            """{"is_global_admin":true}""", HttpStatusCode.Forbidden)).AssertError("GLOBAL_ADMIN_REQUIRED", "Acesso restrito ao administrador global.");
        var negado = Assert.Single(await AuditAsync("acesso_negado"));
        Assert.Equal(("admin_global", _s.Felipe), (negado.Entity, negado.ActorUserId!.Value));
        Assert.False(await factory.WithDbAsync(db => db.Users.Where(u => u.Id == _s.Ana).Select(u => u.IsGlobalAdmin).SingleAsync(Ct)));
    }

    [Fact]
    public async Task Unico_administrador_global_ativo_nao_retira_o_proprio_privilegio_nem_e_inativado()
    {
        const string ultimo = "Não é possível retirar o último administrador global ativo.";
        (await SendAsync(factory.ClientFor(_s.Admin, "admin"), HttpMethod.Put, $"/api/users/{_s.Admin}/global-admin", """{"is_global_admin":false}""",
            HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", ultimo);
        Assert.True(await factory.WithDbAsync(db => db.Users.Where(u => u.Id == _s.Admin).Select(u => u.IsGlobalAdmin).SingleAsync(Ct)));

        // Outro usuário com a permissão de usuários (felipe.teste, Administrador na BU 1) também não inativa nem exclui o último.
        var felipe = factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1);
        (await SendAsync(felipe, HttpMethod.Patch, $"/api/users/{_s.Admin}/status", """{"status":"INATIVO"}""", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", ultimo);
        (await SendAsync(felipe, HttpMethod.Delete, $"/api/users/{_s.Admin}", null, HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", ultimo);
        Assert.Equal(UserStatus.Ativo, await factory.WithDbAsync(db => db.Users.Where(u => u.Id == _s.Admin).Select(u => u.Status).SingleAsync(Ct)));
    }

    [Fact]
    public async Task Com_dois_administradores_globais_um_retira_o_proprio_privilegio_e_vai_para_a_trilha()
    {
        await UsuarioAsync("outro.global", globalAdmin: true);
        var data = (await SendAsync(factory.ClientFor(_s.Admin, "admin"), HttpMethod.Put, $"/api/users/{_s.Admin}/global-admin",
            """{"is_global_admin":false}""", HttpStatusCode.OK)).AssertSuccess("Privilégio de administrador global retirado.");
        Assert.Equal(["user_id", "is_global_admin"], data.Keys());
        Assert.False(data.GetProperty("is_global_admin").GetBoolean());
        var trilha = Assert.Single(await AuditAsync("retirada_admin_global"));
        Assert.Equal((_s.Admin, _s.Admin, "{\"is_global_admin\":true}", "{\"is_global_admin\":false}"),
            (trilha.ActorUserId!.Value, trilha.TargetUserId!.Value, trilha.OldValues, trilha.NewValues));
        Assert.NotNull(trilha.CreatedAt);
    }

    // ── Acessos de hoje ───────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Master_com_o_privilegio_da_conversao_precisa_escolher_a_empresa_e_sem_ele_nao_passa()
    {
        // Dado preparado no teste (até a CTX-01): a migration B01 concede o privilégio só à conta master.
        var master = await UsuarioAsync("master", globalAdmin: true);
        var me = (await SendAsync(factory.ClientFor(master, "master"), HttpMethod.Get, "/api/auth/me", null, HttpStatusCode.OK)).GetProperty("data");
        Assert.True(me.GetProperty("isGlobalAdmin").GetBoolean());
        Assert.True(me.GetProperty("requiresBusinessUnitSelection").GetBoolean());
        Assert.Equal(JsonValueKind.Null, me.GetProperty("activeBusinessUnitId").ValueKind);

        // Sem o privilégio e sem vínculo, não há empresa disponível: a sessão é encerrada (CTX-01).
        await factory.GrantGlobalAdminAsync(master, false);
        (await SendAsync(factory.ClientFor(master, "master", _s.Bu1), HttpMethod.Get, "/api/v1/clientes", null, HttpStatusCode.Unauthorized))
            .AssertError("NO_COMPANY_AVAILABLE", "Não há empresa disponível para você. Entre em contato com o administrador.");
    }

    [Fact]
    public async Task Administrador_numa_BU_sem_o_privilegio_em_rota_administrativa_sem_empresa_e_negado()
    {
        // Mais de uma empresa disponível: a sessão sem empresa fica sem empresa (com uma só, ela seria assumida — CTX-01).
        await factory.LinkExtraCompanyAsync(_s.Felipe, "Administrador");
        (await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste"), HttpMethod.Get, "/api/users", null, HttpStatusCode.Forbidden))
            .AssertError("FORBIDDEN", "Você não possui permissão para executar esta ação neste módulo.");
        Assert.Equal(_s.Felipe, Assert.Single(await AuditAsync("violacao_isolamento")).ActorUserId);
        // Com a empresa ativa, continua valendo o vínculo e a permissão do módulo.
        (await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1), HttpMethod.Get, "/api/users", null, HttpStatusCode.OK))
            .AssertSuccess("Usuários listados com sucesso.");
    }

    // ── Relatório dos Administradores ─────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Relatorio_lista_quem_tem_o_perfil_Administrador_sem_o_privilegio_e_a_concessao_vai_para_a_trilha()
    {
        var relatorio = (await SendAsync(factory.ClientFor(_s.Admin, "admin"), HttpMethod.Get, "/api/v1/admin-global/relatorio-administradores", null,
            HttpStatusCode.OK)).AssertSuccess("Relatório dos Administradores carregado.");
        // felipe.teste: Administrador na BU 1, sem o privilégio. "admin" já é administrador global e ana é Operador: fora.
        var linha = Assert.Single(relatorio.EnumerateArray());
        Assert.Equal(["user_id", "name", "login", "email", "status", "empresas"], linha.Keys());
        Assert.Equal((_s.Felipe, UserStatus.Ativo), (linha.GetProperty("user_id").GetInt32(), linha.GetProperty("status").GetString()));
        var empresa = Assert.Single(linha.GetProperty("empresas").EnumerateArray());
        Assert.Equal((_s.Bu1, "BU1", "Unidade Alfa"), (empresa.GetProperty("id").GetInt32(), empresa.GetProperty("code").GetString(),
            empresa.GetProperty("name").GetString()));

        // Sem o privilégio: nega e registra.
        (await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1), HttpMethod.Get, "/api/v1/admin-global/relatorio-administradores", null,
            HttpStatusCode.Forbidden)).AssertError("GLOBAL_ADMIN_REQUIRED", "Acesso restrito ao administrador global.");
        Assert.Single(await AuditAsync("acesso_negado"));

        // O administrador global concede o privilégio a quem está no relatório.
        (await SendAsync(factory.ClientFor(_s.Admin, "admin"), HttpMethod.Put, $"/api/users/{_s.Felipe}/global-admin", """{"is_global_admin":true}""",
            HttpStatusCode.OK)).AssertSuccess("Privilégio de administrador global concedido.");
        Assert.True(await factory.WithDbAsync(db => db.Users.Where(u => u.Id == _s.Felipe).Select(u => u.IsGlobalAdmin).SingleAsync(Ct)));
        var concessao = Assert.Single(await AuditAsync("concessao_admin_global"));
        Assert.Equal((_s.Admin, _s.Felipe), (concessao.ActorUserId!.Value, concessao.TargetUserId!.Value));
        var detalhe = (await SendAsync(factory.ClientFor(_s.Admin, "admin"), HttpMethod.Get, $"/api/users/{_s.Felipe}", null, HttpStatusCode.OK)).GetProperty("data");
        Assert.True(detalhe.GetProperty("isGlobalAdmin").GetBoolean());
        Assert.Equal(0, (await SendAsync(factory.ClientFor(_s.Admin, "admin"), HttpMethod.Get, "/api/v1/admin-global/relatorio-administradores", null,
            HttpStatusCode.OK)).GetProperty("data").GetArrayLength());

        (await SendAsync(factory.ClientFor(_s.Admin, "admin"), HttpMethod.Put, $"/api/users/{_s.Felipe}/global-admin", """{"is_global_admin":"sim"}""",
            HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "Informe se o usuário é administrador global.");
    }
}
