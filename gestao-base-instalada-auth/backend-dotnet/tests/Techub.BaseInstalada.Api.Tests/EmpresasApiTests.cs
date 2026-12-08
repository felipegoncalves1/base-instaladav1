using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Configuracoes;
using CnpjVo = Techub.Core.Domain.ValueObjects.Cnpj;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B01 — Empresas (EMP-01 a EMP-05): cadastro, edição, situação, consulta e conversão das BUs, pelas rotas <c>/api/v1/empresas</c> (só do
/// administrador global). Cada teste segue um critério de aceite das histórias.
/// </summary>
public sealed class EmpresasApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await factory.ResetAsync();
        await factory.GrantGlobalAdminAsync(_s.Admin);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Administrador global, sem empresa ativa no cabeçalho.</summary>
    private HttpClient Global() => factory.ClientFor(_s.Admin, "admin");

    private static string NovoCnpj(string base12) => base12 + CnpjVo.ComputeCheckDigits(base12);

    private static readonly string CnpjA = NovoCnpj("112223330001");
    private static readonly string CnpjB = NovoCnpj("445556660001");
    private static readonly string CnpjAlfa = NovoCnpj("12ABC34501DE");

    private static string Corpo(string code, string cnpj, string name = "Empresa Um", string razao = "Empresa Um Ltda", string inicio = "2026-06-01",
        string? fim = null, string extra = "") =>
        $$"""{"code":"{{code}}","name":"{{name}}","razao_social":"{{razao}}","cnpj":"{{cnpj}}","data_inicio_vigencia":"{{inicio}}","data_fim_vigencia":{{(fim is null ? "null" : $"\"{fim}\"")}}{{extra}}}""";

    private static async Task<JsonElement> SendAsync(HttpClient client, HttpMethod method, string url, string? json, HttpStatusCode status)
    {
        using var request = new HttpRequestMessage(method, url);
        if (json is not null) request.Content = Http.Body(json);
        var response = await client.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(status == response.StatusCode, $"{method} {url}: {(int)response.StatusCode} {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private async Task<JsonElement> CriarAsync(string code, string cnpj, string name = "Empresa Um") =>
        (await SendAsync(Global(), HttpMethod.Post, "/api/v1/empresas", Corpo(code, cnpj, name), HttpStatusCode.Created)).AssertSuccess("Empresa cadastrada com sucesso.");

    private static void AssertField(JsonElement error, string field, string message) =>
        Assert.Contains(error.GetProperty("details").EnumerateArray(),
            d => d.GetProperty("field").GetString() == field && d.GetProperty("message").GetString() == message);

    private Task<int> BuDiretoAsync(string code, string name, DateTime createdAt, Action<BusinessUnit>? configure = null) =>
        factory.WithDbAsync(async db =>
        {
            var bu = new BusinessUnit { Code = code, Name = name, CreatedAt = createdAt };
            configure?.Invoke(bu);
            db.BusinessUnits.Add(bu); // o interceptor de datas só preenche created_at vazio: fica a data de cadastro da BU antiga
            await db.SaveChangesAsync(Ct);
            return bu.Id;
        });

    private Task ClienteAsync(int businessUnitId) => factory.WithDbAsync(async db =>
    {
        db.Clientes.Add(Cliente.Create(businessUnitId, "Cliente da empresa", null, "11222333000181", "Rua A", null, null));
        return await db.SaveChangesAsync(Ct);
    });

    private Task MarcaConversaoAsync() => factory.WithDbAsync(async db =>
    {
        db.SystemConfigs.Add(new SystemConfig { ConfigKey = "EMPRESAS_CONVERSAO_BU", ConfigValue = "2026-11-30T10:00:00" });
        return await db.SaveChangesAsync(Ct);
    });

    // ── EMP-01 — Cadastro ─────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task EMP01_cadastro_fica_Ativa_com_o_codigo_em_maiusculas_e_a_trilha()
    {
        var data = await CriarAsync("emp01", CnpjVo.Format(CnpjA)!);
        Assert.Equal(("EMP01", EmpresaStatus.Ativa, CnpjA), (data.GetProperty("code").GetString(), data.GetProperty("status").GetString(),
            data.GetProperty("cnpj").GetString()));
        Assert.Equal("2026-06-01T03:00:00.000Z", data.GetProperty("data_inicio_vigencia").GetString());
        Assert.True(data.GetProperty("codigo_editavel").GetBoolean());
        Assert.False(data.GetProperty("cnpj_editavel").GetBoolean());
        Assert.Equal(["BLOQUEAR", "INATIVAR", "ENCERRAR"], data.GetProperty("acoes_situacao").EnumerateArray().Select(a => a.GetString()));

        var id = data.GetProperty("id").GetInt32();
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "criacao_empresa", Ct));
        Assert.Equal(("business_units", id, _s.Admin), (trilha.Entity, trilha.RecordId!.Value, trilha.ActorUserId!.Value));
        Assert.Contains("\"code\":\"EMP01\"", trilha.NewValues);
    }

    [Fact]
    public async Task EMP01_nome_repetido_com_outro_codigo_e_outro_CNPJ_e_aceito()
    {
        await CriarAsync("EMP01", CnpjA, name: "Mesmo Nome");
        var segunda = await CriarAsync("EMP02", CnpjB, name: "Mesmo Nome");
        Assert.Equal("EMP02", segunda.GetProperty("code").GetString());
    }

    [Fact]
    public async Task EMP01_codigo_de_empresa_Encerrada_continua_unico()
    {
        var id = (await CriarAsync("EMP01", CnpjA)).GetProperty("id").GetInt32();
        await factory.WithDbAsync(async db =>
        {
            (await db.BusinessUnits.SingleAsync(b => b.Id == id, Ct)).Status = EmpresaStatus.Encerrada;
            return await db.SaveChangesAsync(Ct);
        });
        var error = (await SendAsync(Global(), HttpMethod.Post, "/api/v1/empresas", Corpo("emp01", CnpjB), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Já existe empresa cadastrada com o código informado.");
        AssertField(error, "code", "Já existe empresa cadastrada com o código informado.");
    }

    [Fact]
    public async Task EMP01_CNPJ_de_outra_empresa_inclusive_sem_mascara_e_em_minusculas_e_recusado()
    {
        await CriarAsync("EMP01", CnpjA);
        var error = (await SendAsync(Global(), HttpMethod.Post, "/api/v1/empresas", Corpo("EMP02", CnpjVo.Format(CnpjA)!), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Já existe empresa cadastrada com o CNPJ informado.");
        AssertField(error, "cnpj", "Já existe empresa cadastrada com o CNPJ informado.");

        await CriarAsync("EMP03", CnpjVo.Format(CnpjAlfa)!);
        (await SendAsync(Global(), HttpMethod.Post, "/api/v1/empresas", Corpo("EMP04", CnpjAlfa.ToLowerInvariant()), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Já existe empresa cadastrada com o CNPJ informado.");
    }

    [Fact]
    public async Task EMP01_CNPJ_numerico_com_digito_errado_e_recusado_e_o_alfanumerico_valido_e_aceito_em_maiusculas_sem_mascara()
    {
        var errado = CnpjA[..12] + (CnpjA[12] == '9' ? "0" : ((char)(CnpjA[12] + 1)).ToString()) + CnpjA[13];
        var error = (await SendAsync(Global(), HttpMethod.Post, "/api/v1/empresas", Corpo("EMP01", errado), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O CNPJ informado é inválido.");
        AssertField(error, "cnpj", "O CNPJ informado é inválido.");

        // Alfanumérico válido digitado em minúsculas e com máscara: gravado em maiúsculas e sem máscara.
        var data = await CriarAsync("EMP01", CnpjVo.Format(CnpjAlfa)!.ToLowerInvariant());
        Assert.Equal(CnpjAlfa, data.GetProperty("cnpj").GetString());
        Assert.Equal(CnpjAlfa, await factory.WithDbAsync(db => db.BusinessUnits.Where(b => b.Code == "EMP01").Select(b => b.Cnpj).SingleAsync(Ct)));
    }

    [Fact]
    public async Task EMP01_vigencia_com_fim_antes_do_inicio_e_obrigatorios_e_tamanhos()
    {
        var error = (await SendAsync(Global(), HttpMethod.Post, "/api/v1/empresas", Corpo("EMP01", CnpjA, inicio: "2026-06-01", fim: "2026-05-31"),
            HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "A data de fim de vigência deve ser maior ou igual à data de início.");
        AssertField(error, "data_fim_vigencia", "A data de fim de vigência deve ser maior ou igual à data de início.");

        var vazio = (await SendAsync(Global(), HttpMethod.Post, "/api/v1/empresas", "{}", HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O campo Código da Empresa é obrigatório.");
        AssertField(vazio, "name", "O campo Nome da Empresa é obrigatório.");
        AssertField(vazio, "razao_social", "O campo Razão Social é obrigatório.");
        AssertField(vazio, "cnpj", "O campo CNPJ é obrigatório.");
        AssertField(vazio, "data_inicio_vigencia", "O campo Data de Início de Vigência é obrigatório.");

        var longo = (await SendAsync(Global(), HttpMethod.Post, "/api/v1/empresas",
            Corpo("EMPRESA12345", CnpjA, name: new string('n', 256)), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O campo Código da Empresa permite no máximo 10 caracteres.");
        AssertField(longo, "name", "O campo Nome da Empresa permite no máximo 255 caracteres.");
        (await SendAsync(Global(), HttpMethod.Post, "/api/v1/empresas", Corpo("EMP-01", CnpjA), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O campo Código da Empresa aceita apenas letras e números.");
        Assert.Equal(3, await factory.WithDbAsync(db => db.BusinessUnits.IgnoreQueryFilters().CountAsync(Ct))); // nada gravado
    }

    [Fact]
    public async Task EMP01_sem_o_privilegio_a_rota_nega_e_registra_e_o_contexto_nao_marca_administrador_global()
    {
        var felipe = factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1);
        (await SendAsync(felipe, HttpMethod.Post, "/api/v1/empresas", Corpo("EMP01", CnpjA), HttpStatusCode.Forbidden))
            .AssertError("GLOBAL_ADMIN_REQUIRED", "Acesso restrito ao administrador global.");
        var negado = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "acesso_negado" && a.Entity == "admin_global", Ct));
        Assert.Equal(_s.Felipe, negado.ActorUserId);
        Assert.Contains("/api/v1/empresas", negado.OldValues);

        // O menu "Administração Global" depende do isGlobalAdmin do /auth/me.
        var me = (await SendAsync(felipe, HttpMethod.Get, "/api/auth/me", null, HttpStatusCode.OK)).GetProperty("data");
        Assert.False(me.GetProperty("isGlobalAdmin").GetBoolean());
    }

    // ── EMP-02 — Edição ───────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task EMP02_edicao_da_razao_social_grava_e_o_historico_mostra_anterior_e_novo()
    {
        var criada = await CriarAsync("EMP01", CnpjA);
        var id = criada.GetProperty("id").GetInt32();
        var version = criada.GetProperty("version").GetInt32();
        var data = (await SendAsync(Global(), HttpMethod.Put, $"/api/v1/empresas/{id}",
                Corpo("EMP01", CnpjA, razao: "Nova Razão S.A.", extra: $",\"version\":{version}"), HttpStatusCode.OK))
            .AssertSuccess("Empresa atualizada com sucesso.");
        Assert.Equal("Nova Razão S.A.", data.GetProperty("razao_social").GetString());

        var historico = (await SendAsync(Global(), HttpMethod.Get, $"/api/v1/empresas/{id}/alteracoes", null, HttpStatusCode.OK)).AssertSuccess("Success");
        var edicao = historico.EnumerateArray().First(e => e.GetProperty("action").GetString() == "edicao_empresa");
        var change = Assert.Single(edicao.GetProperty("changes").EnumerateArray());
        Assert.Equal(("razao_social", "Empresa Um Ltda", "Nova Razão S.A."),
            (change.GetProperty("field").GetString(), change.GetProperty("oldValue").GetString(), change.GetProperty("newValue").GetString()));
        Assert.Equal(_s.Admin, edicao.GetProperty("actor").GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task EMP02_codigo_sem_registro_troca_em_maiusculas_e_com_cliente_e_recusado()
    {
        var id = (await CriarAsync("EMP01", CnpjA)).GetProperty("id").GetInt32();
        var trocado = (await SendAsync(Global(), HttpMethod.Put, $"/api/v1/empresas/{id}", Corpo("emp09", CnpjA), HttpStatusCode.OK))
            .AssertSuccess("Empresa atualizada com sucesso.");
        Assert.Equal("EMP09", trocado.GetProperty("code").GetString());

        await ClienteAsync(id);
        var error = (await SendAsync(Global(), HttpMethod.Put, $"/api/v1/empresas/{id}", Corpo("EMP10", CnpjA), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O código da empresa não pode ser alterado: já existem registros vinculados.");
        AssertField(error, "code", "O código da empresa não pode ser alterado: já existem registros vinculados.");
        var detalhe = (await SendAsync(Global(), HttpMethod.Get, $"/api/v1/empresas/{id}", null, HttpStatusCode.OK)).AssertSuccess("Empresa carregada.");
        Assert.False(detalhe.GetProperty("codigo_editavel").GetBoolean());
    }

    [Fact]
    public async Task EMP02_EMP05_codigo_listado_no_relatorio_troca_antes_da_conversao_e_trava_depois()
    {
        // BU "EMP-03", com Clientes, listada no relatório de tamanhos e formatos: antes da conversão, a troca para "EMP03" é aceita.
        var id = await BuDiretoAsync("EMP-03", "Empresa Três", new DateTime(2026, 6, 1));
        await ClienteAsync(id);
        var data = (await SendAsync(Global(), HttpMethod.Put, $"/api/v1/empresas/{id}", Corpo("EMP03", CnpjA, name: "Empresa Três"), HttpStatusCode.OK))
            .AssertSuccess("Empresa atualizada com sucesso.");
        Assert.Equal("EMP03", data.GetProperty("code").GetString());

        // Depois da conversão, a trava volta.
        (await SendAsync(Global(), HttpMethod.Post, "/api/v1/empresas/conversao", null, HttpStatusCode.OK))
            .AssertSuccess("Conversão das Business Units executada com sucesso.");
        (await SendAsync(Global(), HttpMethod.Put, $"/api/v1/empresas/{id}", Corpo("EMP33", CnpjA, name: "Empresa Três"), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O código da empresa não pode ser alterado: já existem registros vinculados.");
    }

    [Fact]
    public async Task EMP02_CNPJ_vazio_e_gravado_CNPJ_gravado_nao_muda_e_a_situacao_enviada_e_ignorada()
    {
        var id = await BuDiretoAsync("EMP01", "Convertida", new DateTime(2026, 6, 1), b => b.DataInicioVigencia = new DateTime(2026, 6, 1));
        (await SendAsync(Global(), HttpMethod.Put, $"/api/v1/empresas/{id}", Corpo("EMP01", CnpjA, name: "Convertida"), HttpStatusCode.OK))
            .AssertSuccess("Empresa atualizada com sucesso.");
        var depois = (await SendAsync(Global(), HttpMethod.Put, $"/api/v1/empresas/{id}",
                Corpo("EMP01", CnpjB, name: "Convertida", extra: ",\"status\":\"ENCERRADA\""), HttpStatusCode.OK))
            .AssertSuccess("Empresa atualizada com sucesso.");
        Assert.Equal((CnpjA, EmpresaStatus.Ativa), (depois.GetProperty("cnpj").GetString(), depois.GetProperty("status").GetString()));
        Assert.False(depois.GetProperty("cnpj_editavel").GetBoolean());
    }

    [Fact]
    public async Task EMP02_empresa_Encerrada_e_somente_leitura_e_versao_desatualizada_e_recusada()
    {
        var criada = await CriarAsync("EMP01", CnpjA);
        var id = criada.GetProperty("id").GetInt32();
        var version = criada.GetProperty("version").GetInt32();
        (await SendAsync(Global(), HttpMethod.Put, $"/api/v1/empresas/{id}", Corpo("EMP01", CnpjA, name: "Outro nome", extra: $",\"version\":{version}"),
            HttpStatusCode.OK)).AssertSuccess("Empresa atualizada com sucesso.");
        (await SendAsync(Global(), HttpMethod.Put, $"/api/v1/empresas/{id}", Corpo("EMP01", CnpjA, name: "Terceiro", extra: $",\"version\":{version}"),
            HttpStatusCode.Conflict)).AssertError("CONCURRENCY_CONFLICT", "Este registro foi alterado por outro usuário. Recarregue para continuar.");

        (await SendAsync(Global(), HttpMethod.Post, $"/api/v1/empresas/{id}/situacao", """{"acao":"ENCERRAR","justificativa":"Fim do contrato"}""",
            HttpStatusCode.OK)).AssertSuccess("Situação da empresa alterada com sucesso.");
        (await SendAsync(Global(), HttpMethod.Put, $"/api/v1/empresas/{id}", Corpo("EMP01", CnpjA, name: "Mudou"), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Empresa encerrada é somente leitura.");
    }

    // ── EMP-03 — Situação ─────────────────────────────────────────────────────────────────────────────────────────────

    private Task<JsonElement> SituacaoAsync(int id, string acao, string justificativa = "Motivo informado", HttpStatusCode status = HttpStatusCode.OK) =>
        SendAsync(Global(), HttpMethod.Post, $"/api/v1/empresas/{id}/situacao", $$"""{"acao":"{{acao}}","justificativa":"{{justificativa}}"}""", status);

    [Fact]
    public async Task EMP03_bloqueio_com_clientes_ativos_sem_trava_e_a_empresa_some_do_login_de_quem_tem_vinculo()
    {
        await ClienteAsync(_s.Bu1);
        var bloqueada = (await SituacaoAsync(_s.Bu1, "BLOQUEAR")).AssertSuccess("Situação da empresa alterada com sucesso.");
        Assert.Equal(EmpresaStatus.Bloqueada, bloqueada.GetProperty("status").GetString());

        // ana tem vínculo só com a BU 1 (Bloqueada): sem nenhuma empresa disponível, a sessão é encerrada na requisição seguinte (CTX-01),
        // com ou sem a empresa no contexto; e o login seguinte é recusado (AJ-USR-02).
        (await SendAsync(factory.ClientFor(_s.Ana, "ana"), HttpMethod.Get, "/api/auth/me", null, HttpStatusCode.Unauthorized))
            .AssertError("NO_COMPANY_AVAILABLE", "Não há empresa disponível para você. Entre em contato com o administrador.");
        await factory.GrantAsync("Operador", false, true, false, false, "clientes");
        (await SendAsync(factory.ClientFor(_s.Ana, "ana", _s.Bu1), HttpMethod.Get, "/api/v1/clientes", null, HttpStatusCode.Unauthorized))
            .AssertError("NO_COMPANY_AVAILABLE", "Não há empresa disponível para você. Entre em contato com o administrador.");
        var login = await factory.CreateClient().PostJsonAsync("/api/auth/login", new { login = "ana", password = NodeFixtures.Password });
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
    }

    [Fact]
    public async Task EMP03_inativacao_com_ciclo_pendente_recusa_com_a_trava_e_encerramento_sem_cadastro_ativo_fica_sem_acoes()
    {
        var id = (await CriarAsync("EMP01", CnpjA)).GetProperty("id").GetInt32();
        var ativo = await factory.WithDbAsync(async db =>
        {
            var a = new Ativo { BusinessUnitId = id, Descricao = "Em manutenção", NumeroSerie = "SN-T", Status = "EM_MANUTENCAO" };
            db.Ativos.Add(a);
            await db.SaveChangesAsync(Ct);
            return a.Id;
        });
        var ciclo = await CicloTestData.AddCicloAsync(factory, id, "BI-2026-000901", ativo, c => c.Status = CicloStatus.Pendente);
        (await SituacaoAsync(id, "INATIVAR", status: HttpStatusCode.Conflict)).AssertError("CONFLICT",
            "A empresa tem cadastros ativos ou ciclos não encerrados e não pode ser inativada: 0 Clientes, 0 Projetos, 0 Contratos, 0 Ativos e 1 ciclos.");

        await factory.WithDbAsync(async db =>
        {
            (await db.BaseInstaladaCiclos.IgnoreQueryFilters().SingleAsync(c => c.Id == ciclo, Ct)).Status = CicloStatus.Encerrado;
            return await db.SaveChangesAsync(Ct);
        });
        var encerrada = (await SituacaoAsync(id, "ENCERRAR")).AssertSuccess("Situação da empresa alterada com sucesso.");
        Assert.Equal(EmpresaStatus.Encerrada, encerrada.GetProperty("status").GetString());
        Assert.Equal(0, encerrada.GetProperty("acoes_situacao").GetArrayLength());
        Assert.False(encerrada.GetProperty("codigo_editavel").GetBoolean());
    }

    [Fact]
    public async Task EMP03_reativacao_volta_a_Ativa_e_disponivel_para_quem_tem_vinculo()
    {
        var id = (await CriarAsync("EMP01", CnpjA)).GetProperty("id").GetInt32();
        var operador = await factory.WithDbAsync(db => db.Roles.Where(r => r.Name == "Operador").Select(r => r.Id).SingleAsync(Ct));
        await factory.WithDbAsync(async db =>
        {
            db.UserBusinessUnits.Add(new UserBusinessUnit { UserId = _s.Ana, BusinessUnitId = id, RoleId = operador });
            return await db.SaveChangesAsync(Ct);
        });
        async Task<string[]> EmpresasDaAna() =>
            (await SendAsync(factory.ClientFor(_s.Ana, "ana"), HttpMethod.Get, "/api/auth/me", null, HttpStatusCode.OK)).GetProperty("data")
            .GetProperty("businessUnits").EnumerateArray().Select(b => b.GetProperty("business_unit_code").GetString()!).ToArray();

        await SituacaoAsync(id, "INATIVAR");
        Assert.Equal(["BU1"], await EmpresasDaAna());
        var reativada = (await SituacaoAsync(id, "REATIVAR", "Retomada da operação")).AssertSuccess("Situação da empresa alterada com sucesso.");
        Assert.Equal(EmpresaStatus.Ativa, reativada.GetProperty("status").GetString());
        Assert.Equal(["EMP01", "BU1"], await EmpresasDaAna()); // pelo nome da empresa ("Empresa Um", "Unidade Alfa")
    }

    [Fact]
    public async Task EMP03_justificativa_vazia_transicao_que_nao_cabe_e_acoes_da_situacao_atual()
    {
        var id = (await CriarAsync("EMP01", CnpjA)).GetProperty("id").GetInt32();
        var detalhe = (await SendAsync(Global(), HttpMethod.Get, $"/api/v1/empresas/{id}", null, HttpStatusCode.OK)).AssertSuccess("Empresa carregada.");
        Assert.DoesNotContain("REATIVAR", detalhe.GetProperty("acoes_situacao").EnumerateArray().Select(a => a.GetString()));

        var vazia = (await SituacaoAsync(id, "BLOQUEAR", "  ", HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "Informe a justificativa.");
        AssertField(vazia, "justificativa", "Informe a justificativa.");
        await SituacaoAsync(id, "BLOQUEAR");
        (await SituacaoAsync(id, "BLOQUEAR", status: HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Transição de situação não permitida para a empresa.");
        (await SituacaoAsync(id, "EXCLUIR", status: HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Transição de situação não permitida para a empresa.");
    }

    [Fact]
    public async Task EMP03_auditoria_da_mudanca_de_situacao_com_anterior_nova_e_justificativa()
    {
        var id = (await CriarAsync("EMP01", CnpjA)).GetProperty("id").GetInt32();
        await SituacaoAsync(id, "BLOQUEAR", "Inadimplência");
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "alteracao_situacao_empresa", Ct));
        Assert.Equal(("{\"status\":\"ATIVA\"}", id), (trilha.OldValues, trilha.RecordId!.Value));
        Assert.Equal("{\"status\":\"BLOQUEADA\",\"acao\":\"BLOQUEAR\",\"justificativa\":\"Inadimplência\"}", trilha.NewValues);
        Assert.Equal(_s.Admin, trilha.ActorUserId);
    }

    // ── EMP-04 — Consulta ─────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task EMP04_lista_filtra_por_situacao_busca_codigo_ou_nome_e_CNPJ()
    {
        var a = (await CriarAsync("EMPA", CnpjA, name: "Alfa Serviços")).GetProperty("id").GetInt32();
        var b = (await CriarAsync("XYZ1", CnpjB, name: "Empresa Beta")).GetProperty("id").GetInt32();
        var c = (await CriarAsync("XYZ2", CnpjAlfa, name: "Gama")).GetProperty("id").GetInt32();
        await SituacaoAsync(b, "INATIVAR");
        await SituacaoAsync(c, "BLOQUEAR");
        var d = (await CriarAsync("XYZ3", NovoCnpj("778889990001"), name: "Delta")).GetProperty("id").GetInt32();
        await SituacaoAsync(d, "ENCERRAR");

        var inativas = (await SendAsync(Global(), HttpMethod.Get, "/api/v1/empresas?status=INATIVA", null, HttpStatusCode.OK)).AssertSuccess("Empresas carregadas.");
        Assert.Equal([b], inativas.GetProperty("data").EnumerateArray().Select(e => e.GetProperty("id").GetInt32()));
        Assert.Equal(["id", "code", "name", "razao_social", "cnpj", "data_inicio_vigencia", "data_fim_vigencia", "status"],
            inativas.GetProperty("data")[0].Keys());

        var varias = (await SendAsync(Global(), HttpMethod.Get, "/api/v1/empresas?status=INATIVA&status=bloqueada", null, HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal(2, varias.GetProperty("total").GetInt32());

        // "emp": EMPA (código) e "Empresa Beta" (nome), sem diferenciar maiúsculas; as BUs do seed não têm "emp".
        var busca = (await SendAsync(Global(), HttpMethod.Get, "/api/v1/empresas?search=emp&sort=code", null, HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal([a, b], busca.GetProperty("data").EnumerateArray().Select(e => e.GetProperty("id").GetInt32()));

        var porCnpj = (await SendAsync(Global(), HttpMethod.Get, $"/api/v1/empresas?cnpj={Uri.EscapeDataString(CnpjVo.Format(CnpjB)!)}", null,
            HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal([b], porCnpj.GetProperty("data").EnumerateArray().Select(e => e.GetProperty("id").GetInt32()));

        (await SendAsync(Global(), HttpMethod.Get, "/api/v1/empresas?status=APAGADA", null, HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "Situação inválida.");
        var export = await Global().GetAsync("/api/v1/empresas/export?status=INATIVA", Ct);
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
    }

    [Fact]
    public async Task EMP04_detalhe_com_o_historico_do_bloqueio_e_da_reativacao_com_as_justificativas()
    {
        var id = (await CriarAsync("EMP01", CnpjA)).GetProperty("id").GetInt32();
        await SituacaoAsync(id, "BLOQUEAR", "Auditoria interna");
        await SituacaoAsync(id, "REATIVAR", "Auditoria concluída");
        // A escolha da empresa por um usuário também vai para a trilha de business_units, mas não é alteração do cadastro.
        await factory.WithDbAsync(async db =>
        {
            db.AuditLogs.Add(new Domain.Auditoria.AuditLog
            {
                Action = "business_unit_ativa_selecionada", Entity = "business_units", RecordId = id, Result = "SUCCESS", NewValues = "{\"role_id\":1}",
            });
            return await db.SaveChangesAsync(Ct);
        });

        var historico = (await SendAsync(Global(), HttpMethod.Get, $"/api/v1/empresas/{id}/alteracoes", null, HttpStatusCode.OK)).AssertSuccess("Success");
        var situacoes = historico.EnumerateArray().Where(e => e.GetProperty("action").GetString() == "alteracao_situacao_empresa").ToList();
        Assert.Equal(2, situacoes.Count);
        string? Valor(JsonElement entry, string field) =>
            entry.GetProperty("changes").EnumerateArray().Single(c => c.GetProperty("field").GetString() == field).GetProperty("newValue").GetString();
        Assert.Equal(("ATIVA", "Auditoria concluída"), (Valor(situacoes[0], "status"), Valor(situacoes[0], "justificativa")));
        Assert.Equal(("BLOQUEADA", "Auditoria interna"), (Valor(situacoes[1], "status"), Valor(situacoes[1], "justificativa")));
        Assert.DoesNotContain(historico.EnumerateArray(), e => e.GetProperty("action").GetString() == "business_unit_ativa_selecionada");
    }

    [Fact]
    public async Task EMP04_Administrador_sem_o_privilegio_nao_ve_e_a_lista_nega_e_o_catalogo_nao_tem_business_units()
    {
        var felipe = factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1);
        (await SendAsync(felipe, HttpMethod.Get, "/api/v1/empresas", null, HttpStatusCode.Forbidden))
            .AssertError("GLOBAL_ADMIN_REQUIRED", "Acesso restrito ao administrador global.");
        Assert.False((await SendAsync(felipe, HttpMethod.Get, "/api/auth/me", null, HttpStatusCode.OK)).GetProperty("data").GetProperty("isGlobalAdmin").GetBoolean());

        // Catálogo depois da migration B01: o módulo business_units está excluído (e a matriz não o mostra).
        await factory.WithDbAsync(async db =>
        {
            db.Permissions.Add(new Permission { ModuleName = "business_units", Description = "BUs", DeletedAt = new DateTime(2026, 11, 30) });
            return await db.SaveChangesAsync(Ct);
        });
        await factory.GrantAdminAsync("papeis_permissoes");
        var catalogo = (await SendAsync(Global(), HttpMethod.Get, "/api/permissions", null, HttpStatusCode.OK)).GetProperty("data");
        Assert.DoesNotContain(catalogo.EnumerateArray(), p => p.GetProperty("module_name").GetString() == "business_units");
    }

    // ── EMP-05 — Conversão das Business Units ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task EMP05_conversao_codigo_em_maiusculas_inicio_pela_data_de_cadastro_sem_inventar_e_sem_mexer_nos_registros()
    {
        var emp01 = await BuDiretoAsync("EMP01", "Empresa Um", new DateTime(2026, 6, 1, 9, 30, 0));
        var emp02 = await BuDiretoAsync("emp02", "Empresa Dois", new DateTime(2026, 7, 15, 8, 0, 0));
        await ClienteAsync(emp02);
        var clienteAntes = await factory.WithDbAsync(db => db.Clientes.IgnoreQueryFilters().SingleAsync(c => c.BusinessUnitId == emp02, Ct));

        var resultado = (await SendAsync(Global(), HttpMethod.Post, "/api/v1/empresas/conversao", null, HttpStatusCode.OK))
            .AssertSuccess("Conversão das Business Units executada com sucesso.");
        Assert.True(resultado.GetProperty("empresas_convertidas").GetInt32() >= 2);

        var um = (await SendAsync(Global(), HttpMethod.Get, $"/api/v1/empresas/{emp01}", null, HttpStatusCode.OK)).AssertSuccess("Empresa carregada.");
        Assert.Equal(("EMP01", EmpresaStatus.Ativa, "2026-06-01T03:00:00.000Z", JsonValueKind.Null, JsonValueKind.Null),
            (um.GetProperty("code").GetString(), um.GetProperty("status").GetString(), um.GetProperty("data_inicio_vigencia").GetString(),
                um.GetProperty("razao_social").ValueKind, um.GetProperty("cnpj").ValueKind));
        var dois = (await SendAsync(Global(), HttpMethod.Get, $"/api/v1/empresas/{emp02}", null, HttpStatusCode.OK)).AssertSuccess("Empresa carregada.");
        Assert.Equal(("EMP02", "2026-07-15T03:00:00.000Z"), (dois.GetProperty("code").GetString(), dois.GetProperty("data_inicio_vigencia").GetString()));

        var clienteDepois = await factory.WithDbAsync(db => db.Clientes.IgnoreQueryFilters().SingleAsync(c => c.BusinessUnitId == emp02, Ct));
        Assert.Equal((clienteAntes.Id, clienteAntes.RazaoSocial, clienteAntes.Version, clienteAntes.UpdatedAt),
            (clienteDepois.Id, clienteDepois.RazaoSocial, clienteDepois.Version, clienteDepois.UpdatedAt));
        Assert.Contains(await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == "conversao_business_unit").Select(a => a.RecordId).ToListAsync(Ct)),
            r => r == emp02);

        (await SendAsync(Global(), HttpMethod.Post, "/api/v1/empresas/conversao", null, HttpStatusCode.Conflict))
            .AssertError("CONVERSION_ALREADY_EXECUTED", "A conversão das Business Units já foi executada.");
    }

    [Fact]
    public async Task EMP05_relatorio_de_tamanhos_e_formatos_e_a_conversao_que_nao_roda_com_registro()
    {
        var norte = await BuDiretoAsync("EMPRESA-NORTE-01", "Norte", new DateTime(2026, 6, 1));
        var tres = await BuDiretoAsync("EMP-03", "Três", new DateTime(2026, 6, 1));
        var quatro = await BuDiretoAsync("EMP04", "Quatro", new DateTime(2026, 6, 1));
        var quatroMinusculo = await BuDiretoAsync("emp04", "Quatro minúsculo", new DateTime(2026, 6, 1));

        var relatorio = (await SendAsync(Global(), HttpMethod.Get, "/api/v1/empresas/relatorios/codigo", null, HttpStatusCode.OK))
            .AssertSuccess("Relatório de tamanhos e formatos do código carregado.");
        Assert.False(relatorio.GetProperty("conversao_executada").GetBoolean());
        var itens = relatorio.GetProperty("itens").EnumerateArray()
            .ToDictionary(i => i.GetProperty("id").GetInt32(), i => i.GetProperty("motivos").EnumerateArray().Select(m => m.GetString()).ToArray());
        Assert.Equal(4, itens.Count);
        Assert.Equal(["TAMANHO", "FORMATO"], itens[norte]); // 16 caracteres e hífen
        Assert.Equal(["FORMATO"], itens[tres]);
        Assert.Equal(["REPETIDO"], itens[quatro]);
        Assert.Equal(["REPETIDO"], itens[quatroMinusculo]);

        var error = (await SendAsync(Global(), HttpMethod.Post, "/api/v1/empresas/conversao", null, HttpStatusCode.Conflict))
            .AssertError("CONVERSION_BLOCKED_BY_CODE_REPORT",
                "A conversão das Business Units não foi executada: corrija os códigos listados no relatório de tamanhos e formatos do código.");
        Assert.Equal(4, error.GetProperty("details").GetArrayLength());
        Assert.Equal("emp04", await factory.WithDbAsync(db => db.BusinessUnits.Where(b => b.Id == quatroMinusculo).Select(b => b.Code).SingleAsync(Ct)));
        Assert.Equal(0, await factory.WithDbAsync(db => db.SystemConfigs.CountAsync(c => c.ConfigKey == "EMPRESAS_CONVERSAO_BU", Ct)));
    }

    [Fact]
    public async Task EMP05_pendencias_do_cadastro_e_a_empresa_convertida_completada_na_edicao()
    {
        var id = await BuDiretoAsync("EMP01", "Convertida", new DateTime(2026, 6, 1));
        await MarcaConversaoAsync();
        await factory.WithDbAsync(async db =>
        {
            (await db.BusinessUnits.SingleAsync(b => b.Id == id, Ct)).DataInicioVigencia = new DateTime(2026, 6, 1);
            return await db.SaveChangesAsync(Ct);
        });

        var pendencias = (await SendAsync(Global(), HttpMethod.Get, "/api/v1/empresas/relatorios/pendencias", null, HttpStatusCode.OK))
            .AssertSuccess("Relatório de pendências do cadastro carregado.");
        var item = pendencias.EnumerateArray().Single(p => p.GetProperty("id").GetInt32() == id);
        Assert.Contains("CNPJ não informado", item.GetProperty("pendencias").EnumerateArray().Select(p => p.GetString()));

        // Sem CNPJ: o campo é obrigatório. Com CNPJ: gravado e bloqueado nas edições seguintes.
        var semCnpj = (await SendAsync(Global(), HttpMethod.Put, $"/api/v1/empresas/{id}", Corpo("EMP01", "", name: "Convertida"), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O campo CNPJ é obrigatório.");
        AssertField(semCnpj, "cnpj", "O campo CNPJ é obrigatório.");
        (await SendAsync(Global(), HttpMethod.Put, $"/api/v1/empresas/{id}", Corpo("EMP01", CnpjA, name: "Convertida"), HttpStatusCode.OK))
            .AssertSuccess("Empresa atualizada com sucesso.");
        var detalhe = (await SendAsync(Global(), HttpMethod.Get, $"/api/v1/empresas/{id}", null, HttpStatusCode.OK)).AssertSuccess("Empresa carregada.");
        Assert.Equal((CnpjA, false), (detalhe.GetProperty("cnpj").GetString(), detalhe.GetProperty("cnpj_editavel").GetBoolean()));
        Assert.DoesNotContain((await SendAsync(Global(), HttpMethod.Get, "/api/v1/empresas/relatorios/pendencias", null, HttpStatusCode.OK))
            .GetProperty("data").EnumerateArray(), p => p.GetProperty("id").GetInt32() == id);
    }
}
