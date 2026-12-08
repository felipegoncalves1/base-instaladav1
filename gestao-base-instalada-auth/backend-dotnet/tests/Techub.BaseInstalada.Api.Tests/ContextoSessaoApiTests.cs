using System.Net;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Application.Import;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>Rota só dos testes: a verificação "Projeto no contexto" (CTX-03) chamada por uma rota operacional.</summary>
[Route("api/v1/teste-contexto/projeto-no-contexto")]
public sealed class ProjetoNoContextoTesteController(ProjetoContextoGuard guard) : ApiControllerBase
{
    [HttpGet("{projetoId}")]
    [RequireActiveBusinessUnit]
    public async Task<IActionResult> Get(int projetoId, [FromQuery] string? modo, CancellationToken cancellationToken)
    {
        var erro = await guard.VerificarAsync(projetoId, modo == "abrangencia" ? ProjetoContextoModo.Abrangencia : ProjetoContextoModo.ProjetoAtivo,
            "projetos", cancellationToken: cancellationToken);
        return erro is null ? Success(new { projeto_id = projetoId }, "No contexto.") : Failure(erro);
    }
}

/// <summary>
/// Bloco B04 (Épico 1, EMP.2): critérios de aceite da AJ-USR-02 e da CTX-01 a CTX-06 pela Api — contexto guardado na sessão do servidor e conferido a
/// cada requisição, escolha e troca da empresa e do Projeto, trilha do contexto e isolamento por empresa.
/// </summary>
public sealed class ContextoSessaoApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await factory.ResetAsync();
        await factory.GrantAdminAsync("clientes", "contratos", "projetos", "usuarios");
        await factory.GrantAsync("Operador", false, true, false, false, "clientes", "contratos", "projetos");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string EmpresaInvalidada = "A empresa selecionada deixou de estar disponível para você. Selecione a empresa para continuar.";
    private const string ProjetoInvalidado = "O Projeto selecionado deixou de estar disponível para você. O contexto passou para todos os Projetos.";
    private const string SemEmpresa = "Não há empresa disponível para você. Entre em contato com o administrador.";

    private static async Task<(HttpStatusCode Status, JsonElement Body, HttpResponseMessage Response)> SendAsync(HttpClient client, HttpMethod method,
        string url, string? json = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (json is not null) request.Content = Http.Body(json);
        var response = await client.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone(), response);
    }

    private Task<List<Domain.Auditoria.AuditLog>> AuditAsync(string action) =>
        factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync(Ct));

    private Task<UserSession> SessionAsync(int sessionId) => factory.WithDbAsync(db => db.UserSessions.AsNoTracking().SingleAsync(s => s.Id == sessionId, Ct));

    private Task SetStatusAsync(int businessUnitId, string status) => factory.WithDbAsync(async db =>
    {
        (await db.BusinessUnits.SingleAsync(b => b.Id == businessUnitId, Ct)).Status = status;
        return await db.SaveChangesAsync(Ct);
    });

    private Task<int> ProjetoAsync(int businessUnitId, string codigo, string status = "ATIVO") => factory.WithDbAsync(async db =>
    {
        var projeto = new Projeto { BusinessUnitId = businessUnitId, CodigoProjeto = codigo, NomeProjeto = $"Projeto {codigo}", Status = status };
        db.Projetos.Add(projeto);
        await db.SaveChangesAsync(Ct);
        return projeto.Id;
    });

    private Task<int> UsuarioAsync(string login, bool globalAdmin = false) => factory.WithDbAsync(async db =>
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

    // ── AJ-USR-02 ─────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AJ_USR_02_vinculo_sem_abrangencia_nao_ve_contratos_e_aparece_no_relatorio()
    {
        // O vínculo atual sem nenhuma linha de acesso a Projeto não recebe "Todos os Projetos" automaticamente.
        await factory.WithDbAsync(async db =>
        {
            db.UserProjectAccesses.RemoveRange(db.UserProjectAccesses.Where(a => a.UserId == _s.Ana));
            return await db.SaveChangesAsync(Ct);
        });
        var contratos = await SendAsync(factory.ClientFor(_s.Ana, "ana", _s.Bu1), HttpMethod.Get, "/api/v1/contratos");
        Assert.Equal(HttpStatusCode.OK, contratos.Status);
        Assert.Equal(0, contratos.Body.GetProperty("data").GetProperty("data").GetArrayLength());
        // Com a abrangência "Todos os Projetos da empresa", o contrato aparece.
        var felipe = await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1), HttpMethod.Get, "/api/v1/contratos");
        Assert.Equal(1, felipe.Body.GetProperty("data").GetProperty("data").GetArrayLength());

        // Relatório: o administrador global vê todas as empresas; o vínculo de ana aparece (usuário, empresa e papel).
        await factory.GrantGlobalAdminAsync(_s.Admin);
        var relatorio = await SendAsync(factory.ClientFor(_s.Admin, "admin"), HttpMethod.Get, "/api/v1/admin/relatorios/vinculos-sem-abrangencia");
        Assert.Equal(HttpStatusCode.OK, relatorio.Status);
        var linha = Assert.Single(relatorio.Body.AssertSuccess("Relatório dos vínculos sem abrangência carregado.").EnumerateArray());
        Assert.Equal(["user_id", "user_name", "user_login", "user_status", "business_unit_id", "business_unit_code", "business_unit_name", "role_id",
            "role_name"], linha.Keys());
        Assert.Equal((_s.Ana, "BU1", "Operador"), (linha.GetProperty("user_id").GetInt32(), linha.GetProperty("business_unit_code").GetString(),
            linha.GetProperty("role_name").GetString()));

        // Quem não é administrador global vê só a empresa ativa (CTX-02): felipe.teste na BU 2 (sem vínculo de ana) não vê a linha.
        await factory.WithDbAsync(async db =>
        {
            db.UserBusinessUnits.Add(new UserBusinessUnit { UserId = _s.Felipe, BusinessUnitId = _s.Bu2, RoleId = 1 });
            return await db.SaveChangesAsync(Ct);
        });
        var naBu2 = await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu2), HttpMethod.Get, "/api/v1/admin/relatorios/vinculos-sem-abrangencia");
        Assert.Equal(HttpStatusCode.OK, naBu2.Status);
        Assert.DoesNotContain(naBu2.Body.GetProperty("data").EnumerateArray(), l => l.GetProperty("user_id").GetInt32() == _s.Ana);
    }

    // ── CTX-01 ────────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CTX_01_usuario_com_duas_empresas_ve_a_escolha_sem_dados_e_a_lista_disponivel()
    {
        await factory.GrantGlobalAdminAsync(_s.Admin, false);
        var client = factory.ClientFor(_s.Admin, "admin");
        var me = (await SendAsync(client, HttpMethod.Get, "/api/auth/me")).Body.GetProperty("data");
        Assert.True(me.GetProperty("requiresBusinessUnitSelection").GetBoolean());
        Assert.Equal(JsonValueKind.Null, me.GetProperty("activeBusinessUnit").ValueKind);
        Assert.Empty(me.GetProperty("permissions").EnumerateArray()); // nenhum dado antes da escolha

        var empresas = (await SendAsync(client, HttpMethod.Get, "/api/auth/context/empresas")).Body.AssertSuccess("Empresas disponíveis carregadas.");
        Assert.Equal(["id", "codigo", "nome", "status", "somente_consulta", "role_name", "label"], empresas[0].Keys());
        Assert.Equal(["BU1 - Unidade Alfa", "BU2 - Unidade Beta"], empresas.EnumerateArray().Select(e => e.GetProperty("label").GetString()));

        // Nenhum dado de empresa antes da escolha: a rota operacional recusa.
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Get, "/api/v1/clientes")).Status);
    }

    [Fact]
    public async Task CTX_01_uma_so_empresa_e_assumida_com_Todos_os_Projetos_tambem_para_quem_chama_a_Api_direto()
    {
        var sessao = factory.CreateSession(_s.Ana); // sessão recém-aberta, sem empresa
        var resposta = await SendAsync(factory.ClientForSession(_s.Ana, "ana", sessao), HttpMethod.Get, "/api/v1/clientes");
        Assert.Equal(HttpStatusCode.OK, resposta.Status);
        var depois = await SessionAsync(sessao);
        Assert.Equal((_s.Bu1, (int?)null), (depois.BusinessUnitId!.Value, depois.ProjetoId));
        Assert.Contains("\"origem\":\"automatica\"", Assert.Single(await AuditAsync("contexto_alterado")).NewValues);
    }

    [Fact]
    public async Task CTX_01_bloqueada_nao_aparece_e_o_administrador_global_ve_a_inativa_como_somente_consulta()
    {
        await SetStatusAsync(_s.Bu2, EmpresaStatus.Bloqueada);
        await factory.GrantGlobalAdminAsync(_s.Admin, false);
        var empresas = (await SendAsync(factory.ClientFor(_s.Admin, "admin"), HttpMethod.Get, "/api/auth/context/empresas")).Body.GetProperty("data");
        Assert.Equal(["BU1"], empresas.EnumerateArray().Select(e => e.GetProperty("codigo").GetString()));

        var global = await UsuarioAsync("global", globalAdmin: true);
        await SetStatusAsync(_s.Bu2, EmpresaStatus.Inativa);
        var lista = (await SendAsync(factory.ClientFor(global, "global"), HttpMethod.Get, "/api/auth/context/empresas")).Body.GetProperty("data");
        var inativa = lista.EnumerateArray().Single(e => e.GetProperty("id").GetInt32() == _s.Bu2);
        Assert.True(inativa.GetProperty("somente_consulta").GetBoolean());
        Assert.Equal("BU2 - Unidade Beta (somente consulta)", inativa.GetProperty("label").GetString());
    }

    [Fact]
    public async Task CTX_01_sair_encerra_a_sessao_e_o_token_dela_deixa_de_valer()
    {
        var login = (await SendAsync(factory.CreateClient(), HttpMethod.Post, "/api/auth/login",
            $$"""{"login":"ana","password":"{{NodeFixtures.Password}}"}""")).Body.GetProperty("data");
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", login.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/api/auth/me")).Status);

        var logout = await SendAsync(factory.CreateClient(), HttpMethod.Post, "/api/auth/logout", $$"""{"refreshToken":"{{login.GetProperty("refreshToken").GetString()}}"}""");
        Assert.Equal(HttpStatusCode.OK, logout.Status);
        var depois = await SendAsync(client, HttpMethod.Get, "/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, depois.Status);
        depois.Body.AssertError("INVALID_SESSION", "Sessão inválida ou token expirado.");
        Assert.Equal(0, await factory.WithDbAsync(db => db.UserSessions.CountAsync(s => s.UserId == _s.Ana, Ct)));
    }

    [Fact]
    public async Task CTX_01_ultima_empresa_perdida_encerra_a_sessao_com_a_mensagem()
    {
        var sessao = factory.CreateSession(_s.Ana, _s.Bu1);
        var client = factory.ClientForSession(_s.Ana, "ana", sessao);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/api/v1/clientes")).Status);

        await SetStatusAsync(_s.Bu1, EmpresaStatus.Bloqueada);
        var seguinte = await SendAsync(client, HttpMethod.Get, "/api/v1/clientes");
        Assert.Equal(HttpStatusCode.Unauthorized, seguinte.Status);
        seguinte.Body.AssertError("NO_COMPANY_AVAILABLE", SemEmpresa);
        Assert.Equal(0, await factory.WithDbAsync(db => db.UserSessions.CountAsync(s => s.Id == sessao, Ct)));
        Assert.Equal(0, await factory.WithDbAsync(db => db.RefreshTokens.CountAsync(t => t.SessionId == sessao, Ct)));
        var registro = Assert.Single(await AuditAsync("contexto_invalidado"));
        Assert.Contains("\"sessao_encerrada\":true", registro.NewValues);
    }

    // ── CTX-02 ────────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CTX_02_o_cabecalho_com_outra_empresa_e_ignorado_e_os_dados_sao_da_sessao()
    {
        await factory.WithDbAsync(async db =>
        {
            db.Clientes.Add(Cliente.Create(_s.Bu1, "Cliente Alfa", null, "11222333000181", "Rua A", null, null));
            db.Clientes.Add(Cliente.Create(_s.Bu2, "Cliente Beta", null, "11444777000161", "Rua B", null, null));
            return await db.SaveChangesAsync(Ct);
        });
        var client = factory.ClientFor(_s.Admin, "admin", _s.Bu1);
        client.DefaultRequestHeaders.Add("x-business-unit-id", _s.Bu2.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var lista = (await SendAsync(client, HttpMethod.Get, "/api/v1/clientes")).Body.GetProperty("data").GetProperty("data");
        Assert.Equal(["Cliente Alfa"], lista.EnumerateArray().Select(c => c.GetProperty("razao_social").GetString()));
    }

    [Fact]
    public async Task CTX_02_empresa_bloqueada_ou_vinculo_inativado_sai_do_contexto_com_a_sessao_ativa()
    {
        await factory.GrantGlobalAdminAsync(_s.Admin, false);
        var sessao = factory.CreateSession(_s.Admin, _s.Bu1);
        var client = factory.ClientForSession(_s.Admin, "admin", sessao);

        await SetStatusAsync(_s.Bu1, EmpresaStatus.Bloqueada);
        var seguinte = await SendAsync(client, HttpMethod.Get, "/api/v1/clientes");
        Assert.Equal(HttpStatusCode.Conflict, seguinte.Status);
        seguinte.Body.AssertError("context_invalidated", EmpresaInvalidada);
        Assert.Null((await SessionAsync(sessao)).BusinessUnitId);
        // A sessão continua: a tela volta à escolha da empresa.
        var me = (await SendAsync(client, HttpMethod.Get, "/api/auth/me")).Body.GetProperty("data");
        Assert.Equal(_s.Bu2, me.GetProperty("activeBusinessUnitId").GetInt32()); // sobrou uma só: assumida (CTX-01)

        // Vínculo com a empresa ativa inativado: a requisição seguinte tira a empresa do contexto.
        await SetStatusAsync(_s.Bu1, EmpresaStatus.Ativa);
        var outra = factory.CreateSession(_s.Admin, _s.Bu1);
        await factory.WithDbAsync(async db =>
        {
            (await db.UserBusinessUnits.SingleAsync(u => u.UserId == _s.Admin && u.BusinessUnitId == _s.Bu1, Ct)).DeletedAt = new DateTime(2026, 11, 30);
            return await db.SaveChangesAsync(Ct);
        });
        var semVinculo = await SendAsync(factory.ClientForSession(_s.Admin, "admin", outra), HttpMethod.Get, "/api/v1/clientes");
        Assert.Equal(HttpStatusCode.Conflict, semVinculo.Status);
        Assert.Null((await SessionAsync(outra)).BusinessUnitId);
        var motivos = (await AuditAsync("contexto_invalidado")).Select(a => a.NewValues).ToList();
        Assert.Contains(motivos, m => m!.Contains("Empresa Bloqueada."));
        Assert.Contains(motivos, m => m!.Contains("Vínculo com a empresa não está vigente."));
    }

    [Fact]
    public async Task CTX_02_unica_empresa_inativada_encerra_a_sessao()
    {
        var client = factory.ClientFor(_s.Ana, "ana", _s.Bu1);
        await SetStatusAsync(_s.Bu1, EmpresaStatus.Inativa);
        var seguinte = await SendAsync(client, HttpMethod.Get, "/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, seguinte.Status);
        seguinte.Body.AssertError("NO_COMPANY_AVAILABLE", SemEmpresa);
    }

    [Fact]
    public async Task CTX_02_projeto_ativo_inativado_passa_a_Todos_os_Projetos_com_a_mensagem()
    {
        var p = await ProjetoAsync(_s.Bu1, "P1");
        var sessao = factory.CreateSession(_s.Ana, _s.Bu1, p);
        var client = factory.ClientForSession(_s.Ana, "ana", sessao);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/api/v1/clientes")).Status);

        await factory.WithDbAsync(async db =>
        {
            (await db.Projetos.SingleAsync(x => x.Id == p, Ct)).Status = ProjetoStatus.Inativo;
            return await db.SaveChangesAsync(Ct);
        });
        var seguinte = await SendAsync(client, HttpMethod.Get, "/api/v1/clientes");
        Assert.Equal(HttpStatusCode.Conflict, seguinte.Status);
        seguinte.Body.AssertError("context_invalidated", ProjetoInvalidado);
        var depois = await SessionAsync(sessao);
        Assert.Equal((_s.Bu1, (int?)null), (depois.BusinessUnitId!.Value, depois.ProjetoId));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/api/v1/clientes")).Status); // já em "Todos os Projetos"
    }

    [Fact]
    public async Task CTX_02_empresa_encerrada_so_consulta_para_o_administrador_global_e_a_passagem_avisa()
    {
        var global = await UsuarioAsync("global", globalAdmin: true);
        await SetStatusAsync(_s.Bu2, EmpresaStatus.Encerrada);
        var encerrada = factory.ClientFor(global, "global", _s.Bu2);
        var cadastro = await SendAsync(encerrada, HttpMethod.Post, "/api/v1/clientes",
            """{"razao_social":"Nova","cnpj":"11222333000181","endereco":"Rua 1"}""");
        Assert.Equal(HttpStatusCode.Forbidden, cadastro.Status);
        cadastro.Body.AssertError("BAD_REQUEST", "Empresa Encerrada: somente consulta.");
        Assert.Equal(0, await factory.WithDbAsync(db => db.Clientes.IgnoreQueryFilters().CountAsync(c => c.BusinessUnitId == _s.Bu2, Ct)));
        Assert.True((await SendAsync(encerrada, HttpMethod.Get, "/api/auth/me")).Body.GetProperty("data").GetProperty("somenteConsulta").GetBoolean());

        // Trabalhando na Ativa A, A é inativada: o contexto continua, só de consulta, com o aviso e a trilha (CTX-05).
        var sessao = factory.CreateSession(global, _s.Bu1);
        var client = factory.ClientForSession(global, "global", sessao);
        await SetStatusAsync(_s.Bu1, EmpresaStatus.Inativa);
        var seguinte = await SendAsync(client, HttpMethod.Get, "/api/v1/clientes");
        Assert.Equal(HttpStatusCode.OK, seguinte.Status);
        Assert.Equal("A empresa passou a Inativa: somente consulta.", Uri.UnescapeDataString(seguinte.Response.Headers.GetValues("x-context-notice").Single()));
        Assert.Equal("context_read_only:empresa", seguinte.Response.Headers.GetValues("x-context-notice-code").Single());
        Assert.Equal(_s.Bu1, (await SessionAsync(sessao)).BusinessUnitId);
        var passagem = Assert.Single(await AuditAsync("contexto_somente_consulta"));
        Assert.Contains("\"situacao\":\"INATIVA\"", passagem.NewValues);
        // Só uma vez: a requisição seguinte não registra de novo.
        await SendAsync(client, HttpMethod.Get, "/api/v1/clientes");
        Assert.Single(await AuditAsync("contexto_somente_consulta"));
    }

    [Fact]
    public async Task CTX_02_sem_empresa_ativa_a_gravacao_e_recusada_com_403_generico_e_trilha()
    {
        await factory.GrantGlobalAdminAsync(_s.Admin);
        var semEmpresa = await SendAsync(factory.ClientFor(_s.Admin, "admin"), HttpMethod.Post, "/api/v1/clientes",
            """{"razao_social":"Nova","cnpj":"11222333000181","endereco":"Rua 1"}""");
        Assert.Equal(HttpStatusCode.Forbidden, semEmpresa.Status);
        semEmpresa.Body.AssertError("FORBIDDEN", "Você não possui permissão para executar esta ação neste módulo.");
        Assert.Equal("clientes", Assert.Single(await AuditAsync("violacao_isolamento")).Entity);
    }

    [Fact]
    public async Task CTX_02_administracao_global_sem_empresa_ativa_e_no_contexto_da_inativa()
    {
        var global = await UsuarioAsync("global", globalAdmin: true);
        await SetStatusAsync(_s.Bu1, EmpresaStatus.Bloqueada);
        await SetStatusAsync(_s.Bu2, EmpresaStatus.Bloqueada);
        var client = factory.ClientFor(global, "global"); // sem nenhuma empresa Ativa
        var criada = await SendAsync(client, HttpMethod.Post, "/api/v1/empresas",
            """{"code":"NOVA1","name":"Nova","razao_social":"Nova Ltda","cnpj":"11222333000181","data_inicio_vigencia":"2026-06-01","data_fim_vigencia":null}""");
        Assert.Equal(HttpStatusCode.Created, criada.Status);
        var reativada = await SendAsync(client, HttpMethod.Post, $"/api/v1/empresas/{_s.Bu1}/situacao", """{"acao":"REATIVAR","justificativa":"Volta"}""");
        Assert.Equal(HttpStatusCode.OK, reativada.Status);

        // No contexto da Inativa I, a reativação de I é aceita (a Administração Global não segue a regra de somente consulta).
        await SetStatusAsync(_s.Bu2, EmpresaStatus.Inativa);
        var naInativa = factory.ClientFor(global, "global", _s.Bu2);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(naInativa, HttpMethod.Post, $"/api/v1/empresas/{_s.Bu2}/situacao",
            """{"acao":"REATIVAR","justificativa":"Volta"}""")).Status);
    }

    [Fact]
    public async Task CTX_02_manutencao_de_usuarios_o_global_vincula_sem_empresa_e_os_demais_so_na_empresa_ativa()
    {
        var novo = await UsuarioAsync("novo");
        var global = await UsuarioAsync("global", globalAdmin: true);
        var corpo = $$"""{"businessUnits":[{"businessUnitId":{{_s.Bu1}},"roleId":2,"accessMode":"GLOBAL_BU"}]}""";
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(factory.ClientFor(global, "global"), HttpMethod.Put, $"/api/v1/admin/users/{novo}/access", corpo)).Status);
        Assert.True(await factory.WithDbAsync(db => db.UserBusinessUnits.AnyAsync(u => u.UserId == novo && u.BusinessUnitId == _s.Bu1, Ct)));

        // felipe.teste (permissão de usuários) no contexto da BU 1 vinculando à BU 2: 403 genérico e a tentativa na trilha.
        var outra = $$"""{"businessUnits":[{"businessUnitId":{{_s.Bu1}},"roleId":2,"accessMode":"GLOBAL_BU"},{"businessUnitId":{{_s.Bu2}},"roleId":2,"accessMode":"GLOBAL_BU"}]}""";
        var recusa = await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1), HttpMethod.Put, $"/api/v1/admin/users/{novo}/access", outra);
        Assert.Equal(HttpStatusCode.Forbidden, recusa.Status);
        recusa.Body.AssertError("FORBIDDEN", "Você não possui permissão para executar esta ação neste módulo.");
        var tentativa = Assert.Single(await AuditAsync("violacao_isolamento"));
        Assert.Contains($"\"business_unit_id\":{_s.Bu2}", tentativa.OldValues);
        Assert.False(await factory.WithDbAsync(db => db.UserBusinessUnits.AnyAsync(u => u.UserId == novo && u.BusinessUnitId == _s.Bu2, Ct)));

        // Na empresa ativa, felipe.teste vê e grava só o vínculo dela — o vínculo com outra empresa não some.
        await SendAsync(factory.ClientFor(global, "global"), HttpMethod.Put, $"/api/v1/admin/users/{novo}/access", outra);
        var acesso = (await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1), HttpMethod.Get, $"/api/v1/admin/users/{novo}/access")).Body
            .GetProperty("data");
        Assert.Equal([_s.Bu1], acesso.GetProperty("businessUnits").EnumerateArray().Select(b => b.GetProperty("businessUnitId").GetInt32()));
        Assert.Equal([_s.Bu1], acesso.GetProperty("availableBusinessUnits").EnumerateArray().Select(b => b.GetProperty("id").GetInt32()));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1), HttpMethod.Put,
            $"/api/v1/admin/users/{novo}/access", $$"""{"businessUnits":[{"businessUnitId":{{_s.Bu1}},"roleId":1,"accessMode":"GLOBAL_BU"}]}""")).Status);
        Assert.True(await factory.WithDbAsync(db => db.UserBusinessUnits.AnyAsync(u => u.UserId == novo && u.BusinessUnitId == _s.Bu2, Ct)));
    }

    // ── CTX-03 ────────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CTX_03_lista_dos_projetos_disponiveis_pela_abrangencia_e_situacao()
    {
        var p1 = await ProjetoAsync(_s.Bu1, "P1");
        var p2 = await ProjetoAsync(_s.Bu1, "P2");
        await ProjetoAsync(_s.Bu1, "P3");
        await factory.RestrictProjectsAsync(_s.Ana, _s.Bu1, p1, p2);
        var ana = factory.ClientFor(_s.Ana, "ana", _s.Bu1);
        async Task<string[]> Codigos(HttpClient client) =>
            (await SendAsync(client, HttpMethod.Get, "/api/auth/context/projetos")).Body.AssertSuccess("Projetos disponíveis carregados.")
            .EnumerateArray().Select(p => p.GetProperty("codigo").GetString()!).ToArray();

        Assert.Equal(["P1", "P2"], await Codigos(ana));
        await factory.WithDbAsync(async db =>
        {
            (await db.Projetos.SingleAsync(x => x.Id == p2, Ct)).Status = ProjetoStatus.Bloqueado;
            return await db.SaveChangesAsync(Ct);
        });
        Assert.Equal(["P1"], await Codigos(ana));

        var global = await UsuarioAsync("global", globalAdmin: true);
        Assert.Equal(["P1", "P3", "PRJ-1"], await Codigos(factory.ClientFor(global, "global", _s.Bu1))); // todos os Ativos da empresa
        // Lista de outra empresa só se ela estiver disponível para o usuário.
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(ana, HttpMethod.Get, $"/api/auth/context/projetos?business_unit_id={_s.Bu2}")).Status);
    }

    [Fact]
    public async Task CTX_03_escolha_do_projeto_na_sessao_e_recusa_fora_da_abrangencia_sem_mudar_o_contexto()
    {
        var p1 = await ProjetoAsync(_s.Bu1, "P1");
        var p3 = await ProjetoAsync(_s.Bu1, "P3");
        await factory.RestrictProjectsAsync(_s.Ana, _s.Bu1, p1);
        var sessao = factory.CreateSession(_s.Ana, _s.Bu1);
        var client = factory.ClientForSession(_s.Ana, "ana", sessao);

        var escolha = await SendAsync(client, HttpMethod.Put, "/api/auth/context", $$"""{"business_unit_id":{{_s.Bu1}},"projeto_id":{{p1}}}""");
        Assert.Equal(HttpStatusCode.OK, escolha.Status);
        var data = escolha.Body.AssertSuccess("Contexto definido com sucesso.");
        Assert.Equal(["id", "codigo", "nome", "label"], data.GetProperty("activeProject").Keys());
        Assert.Equal("P1 - Projeto P1", data.GetProperty("activeProject").GetProperty("label").GetString());
        Assert.Equal(p1, (await SessionAsync(sessao)).ProjetoId);

        var fora = await SendAsync(client, HttpMethod.Put, "/api/auth/context", $$"""{"business_unit_id":{{_s.Bu1}},"projeto_id":{{p3}}}""");
        Assert.Equal(HttpStatusCode.Forbidden, fora.Status);
        var erro = fora.Body.AssertError("CONTEXT_NOT_AVAILABLE", "O Projeto selecionado não está disponível para você.");
        Assert.Equal("projeto_id", erro.GetProperty("details")[0].GetProperty("field").GetString());
        Assert.Equal(p1, (await SessionAsync(sessao)).ProjetoId); // nada muda
        Assert.Single(await AuditAsync("contexto_selecao_negada"));
    }

    [Fact]
    public async Task CTX_03_registro_de_projeto_fora_do_contexto_e_a_excecao_das_telas_que_seguem_a_abrangencia()
    {
        var p1 = await ProjetoAsync(_s.Bu1, "P1");
        var p2 = await ProjetoAsync(_s.Bu1, "P2");
        var p3 = await ProjetoAsync(_s.Bu1, "P3");
        await factory.RestrictProjectsAsync(_s.Ana, _s.Bu1, p1, p2);
        var client = factory.ClientFor(_s.Ana, "ana", _s.Bu1, p1);

        // Rota que segue o Projeto ativo: o registro de P2 está fora do contexto.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, $"/api/v1/teste-contexto/projeto-no-contexto/{p1}")).Status);
        var fora = await SendAsync(client, HttpMethod.Get, $"/api/v1/teste-contexto/projeto-no-contexto/{p2}");
        Assert.Equal(HttpStatusCode.Forbidden, fora.Status);
        fora.Body.AssertError("projeto-fora-do-contexto", "O registro é de um Projeto fora do contexto da sessão.");
        Assert.Contains("\"modo\":\"projeto_ativo\"", (await AuditAsync("acesso_negado_operacional")).Last().OldValues);

        // Rota que segue a abrangência (Projetos, PRJ-05): P2 da abrangência é aceito; P3, fora dela, recusado.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, $"/api/v1/projetos/{p2}")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, $"/api/v1/teste-contexto/projeto-no-contexto/{p2}?modo=abrangencia")).Status);
        var foraDaAbrangencia = await SendAsync(client, HttpMethod.Get, $"/api/v1/projetos/{p3}");
        Assert.Equal(HttpStatusCode.Forbidden, foraDaAbrangencia.Status);
        foraDaAbrangencia.Body.AssertError("projeto-fora-do-contexto", "O Projeto está fora da sua abrangência.");
    }

    // ── CTX-04 ────────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CTX_04_troca_de_empresa_volta_a_Todos_os_Projetos_e_o_mesmo_contexto_nao_muda_nada()
    {
        await factory.GrantGlobalAdminAsync(_s.Admin, false);
        var p1 = await ProjetoAsync(_s.Bu1, "P1");
        var sessao = factory.CreateSession(_s.Admin, _s.Bu1, p1);
        var client = factory.ClientForSession(_s.Admin, "admin", sessao);

        // Projeto de A com a empresa B: recusado (o Projeto não é de B), nada muda.
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Put, "/api/auth/context",
            $$"""{"business_unit_id":{{_s.Bu2}},"projeto_id":{{p1}}}""")).Status);
        var troca = await SendAsync(client, HttpMethod.Put, "/api/auth/context", $$"""{"business_unit_id":{{_s.Bu2}},"projeto_id":null}""");
        Assert.Equal(HttpStatusCode.OK, troca.Status);
        var data = troca.Body.GetProperty("data");
        Assert.Equal(_s.Bu2, data.GetProperty("activeBusinessUnitId").GetInt32());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("activeProject").ValueKind);

        var antes = (await AuditAsync("contexto_alterado")).Count;
        var mesmo = await SendAsync(client, HttpMethod.Put, "/api/auth/context", $$"""{"business_unit_id":{{_s.Bu2}}}""");
        mesmo.Body.AssertSuccess("Contexto mantido.");
        Assert.Equal(antes, (await AuditAsync("contexto_alterado")).Count);
    }

    // ── CTX-05 ────────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CTX_05_troca_de_A_P1_para_B_Todos_um_registro_com_os_dois_contextos_pelo_codigo_e_nome()
    {
        await factory.GrantGlobalAdminAsync(_s.Admin, false);
        var p1 = await ProjetoAsync(_s.Bu1, "P1");
        var client = factory.ClientFor(_s.Admin, "admin", _s.Bu1, p1);
        await SendAsync(client, HttpMethod.Put, "/api/auth/context", $$"""{"business_unit_id":{{_s.Bu2}},"projeto_id":null}""");

        var registro = Assert.Single(await AuditAsync("contexto_alterado"));
        Assert.Equal(("user_sessions", (int?)_s.Bu2, _s.Admin), (registro.Entity, registro.BusinessUnitId, registro.ActorUserId!.Value));
        Assert.Equal($$$"""{"empresa":{"id":{{{_s.Bu1}}},"codigo":"BU1","nome":"Unidade Alfa"},"projeto":{"id":{{{p1}}},"codigo":"P1","nome":"Projeto P1"}}""",
            registro.OldValues);
        Assert.Equal($$"""{"empresa":{"id":{{_s.Bu2}},"codigo":"BU2","nome":"Unidade Beta"},"projeto":"Todos os Projetos","origem":"manual"}""",
            registro.NewValues);
    }

    [Fact]
    public async Task CTX_05_administrador_global_escolhe_a_encerrada_somente_consulta_e_a_passagem_para_encerrada()
    {
        var global = await UsuarioAsync("global", globalAdmin: true);
        await SetStatusAsync(_s.Bu2, EmpresaStatus.Encerrada);
        var client = factory.ClientFor(global, "global");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, "/api/auth/active-business-unit", $$"""{"businessUnitId":{{_s.Bu2}}}""")).Status);
        Assert.Contains("\"administrador_global\":true,\"somente_consulta\":true", Assert.Single(await AuditAsync("contexto_alterado")).NewValues);

        var naAtiva = factory.ClientFor(global, "global", _s.Bu1);
        await SetStatusAsync(_s.Bu1, EmpresaStatus.Encerrada);
        await SendAsync(naAtiva, HttpMethod.Get, "/api/auth/me");
        var passagem = Assert.Single(await AuditAsync("contexto_somente_consulta"));
        Assert.Contains("\"situacao\":\"ENCERRADA\"", passagem.NewValues);
    }

    // ── CTX-06 ────────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CTX_06_registro_de_outra_empresa_pelo_identificador_e_404_com_a_violacao_na_trilha()
    {
        var x = await factory.WithDbAsync(async db =>
        {
            var cliente = Cliente.Create(_s.Bu2, "Cliente Beta", null, "11444777000161", "Rua B", null, null);
            db.Clientes.Add(cliente);
            await db.SaveChangesAsync(Ct);
            return cliente.Id;
        });
        var resposta = await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1), HttpMethod.Get, $"/api/v1/clientes/{x}");
        Assert.Equal(HttpStatusCode.NotFound, resposta.Status);
        var violacao = Assert.Single(await AuditAsync("violacao_isolamento"));
        Assert.Equal(("Cliente", x, (int?)_s.Bu1), (violacao.Entity, violacao.RecordId!.Value, violacao.BusinessUnitId));
        Assert.Contains("\"resultado\":404", violacao.OldValues);
        Assert.Contains($"/api/v1/clientes/{x}", violacao.OldValues);

        // Id que não existe em empresa nenhuma: 404 sem violação.
        await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1), HttpMethod.Get, "/api/v1/clientes/99999");
        Assert.Single(await AuditAsync("violacao_isolamento"));
    }

    [Fact]
    public async Task CTX_06_gravacao_recebe_a_empresa_ativa_e_alteracao_de_outra_empresa_e_404_sem_gravar()
    {
        var criado = await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1), HttpMethod.Post, "/api/v1/projetos",
            $$"""{"codigo_projeto":"PNOVO","nome_projeto":"Projeto Novo","data_inicio":"2026-06-01","business_unit_id":{{_s.Bu2}}}""");
        Assert.Equal(HttpStatusCode.Created, criado.Status);
        var id = criado.Body.GetProperty("data").GetProperty("id").GetInt32();
        Assert.Equal(_s.Bu1, await factory.WithDbAsync(db => db.Projetos.IgnoreQueryFilters().Where(p => p.Id == id).Select(p => p.BusinessUnitId).SingleAsync(Ct)));

        var y = await factory.WithDbAsync(async db =>
        {
            var contrato = new Contrato { BusinessUnitId = _s.Bu2, ProjetoId = _s.ProjetoOutraBu, NumeroContrato = "CT-B" };
            db.Contratos.Add(contrato);
            await db.SaveChangesAsync(Ct);
            return contrato.Id;
        });
        var alteracao = await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1), HttpMethod.Put, $"/api/v1/contratos/{y}",
            """{"numero_contrato":"CT-HACK"}""");
        Assert.Equal(HttpStatusCode.NotFound, alteracao.Status);
        Assert.Equal("CT-B", await factory.WithDbAsync(db => db.Contratos.IgnoreQueryFilters().Where(c => c.Id == y).Select(c => c.NumeroContrato).SingleAsync(Ct)));
        Assert.Equal("Contrato", Assert.Single(await AuditAsync("violacao_isolamento")).Entity);
    }

    [Fact]
    public async Task CTX_06_lote_iniciado_na_empresa_A_grava_em_A_mesmo_com_a_troca_para_B_durante_o_processamento()
    {
        await factory.GrantAdminAsync("ativos");
        var modelo = await factory.WithDbAsync(async db =>
        {
            var fabricante = new Fabricante().Preencher(_s.Bu1, "Dell", "DL");
            var tecnologia = new Tecnologia().Preencher(_s.Bu1, "Notebook", null);
            var tipo = new TipoAtivo().Preencher(_s.Bu1, "Computador", null);
            db.AddRange(fabricante, tecnologia, tipo);
            await db.SaveChangesAsync(Ct);
            db.ModelosAtivo.Add(ModeloAtivo.Create(_s.Bu1, fabricante.Id, tecnologia.Id, tipo.Id, "Latitude 5440", "PN-5440", "LAT", null));
            return await db.SaveChangesAsync(Ct);
        });
        Assert.True(modelo > 0);
        var sessao = factory.CreateSession(_s.Admin, _s.Bu1);

        // A leitura da planilha (o início do processamento) troca a sessão para a empresa B, como o usuário trocando em outra aba.
        await using var app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            foreach (var d in services.Where(d => d.ServiceType == typeof(ISpreadsheetReader)).ToList()) services.Remove(d);
            services.AddSingleton<ISpreadsheetReader>(new TrocaContextoAoLer(new Techub.Core.Api.Import.ClosedXmlSpreadsheetReader(), () =>
                factory.WithDbAsync(async db =>
                {
                    (await db.UserSessions.SingleAsync(s => s.Id == sessao)).BusinessUnitId = _s.Bu2;
                    return await db.SaveChangesAsync();
                }).GetAwaiter().GetResult()));
        }));
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", factory.TokenForSession(_s.Admin, "admin", sessao));

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Ativos");
        sheet.Cell(1, 1).Value = "descricao";
        sheet.Cell(1, 2).Value = "modelo";
        sheet.Cell(1, 3).Value = "serial";
        sheet.Cell(2, 1).Value = "Notebook do lote";
        sheet.Cell(2, 2).Value = "LAT";
        sheet.Cell(2, 3).Value = "SN-LOTE-1";
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        using var form = new MultipartFormDataContent();
        var arquivo = new ByteArrayContent(stream.ToArray());
        arquivo.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        form.Add(arquivo, "file", "lote.xlsx");
        form.Add(new StringContent("Carga"), "justificativa");

        var response = await client.PostAsync("/api/v1/ativos/importar", form, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(_s.Bu2, (await SessionAsync(sessao)).BusinessUnitId); // a troca aconteceu durante o processamento
        var gravado = await factory.WithDbAsync(db => db.Ativos.IgnoreQueryFilters().SingleAsync(a => a.NumeroSerie == "SN-LOTE-1", Ct));
        Assert.Equal(_s.Bu1, gravado.BusinessUnitId); // gravado na empresa do acionamento
    }

    /// <summary>Leitor de planilha que dispara uma ação ao ler (a troca de contexto durante o lote).</summary>
    private sealed class TrocaContextoAoLer(ISpreadsheetReader inner, Func<int> aoLer) : ISpreadsheetReader
    {
        public SpreadsheetTable? ReadFirstSheet(byte[] content)
        {
            aoLer();
            return inner.ReadFirstSheet(content);
        }
    }
}
