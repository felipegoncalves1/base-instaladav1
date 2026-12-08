using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// /api/v1/clientes de ponta a ponta (bloco B06): cadastro do Cliente (loja) (CLI-01), edição e trava do Código de Terceiros (CLI-02), consulta,
/// rede e detalhe (CLI-03), origem (CLI-08) — contrato JSON, erros por campo, permissões com a negação na trilha, isolamento por empresa, conflito de
/// edição; bloco B07: a trava, os filtros e o detalhe pelo Vínculo de Cliente (CLI-04) e a inativação/reativação (CLI-06) — e as rotas antigas dos
/// vínculos, que continuam até a CLI-07/AJ-BI-01.
/// </summary>
public sealed class ClientesApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _seed = null!;

    public async ValueTask InitializeAsync() => _seed = await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin(int? bu = null) => factory.ClientFor(_seed.Admin, "admin", bu ?? _seed.Bu1);

    private static Dictionary<string, object?> NovaLoja(string cnpj = "12.abc.345/01de-35", string endereco = "Rua das Flores", string numero = "100",
        string codigo = "244/4", string razao = "Techub Comércio Ltda", string fantasia = "Filial Centro", string cidade = "Campinas") => new()
    {
        ["razao_social"] = razao,
        ["nome_fantasia"] = fantasia,
        ["cnpj"] = cnpj,
        ["endereco"] = endereco,
        ["numero"] = numero,
        ["complemento"] = null,
        ["bairro"] = "Centro",
        ["cidade"] = cidade,
        ["uf"] = "SP",
        ["cep"] = "13010-000",
        ["codigo_terceiros"] = codigo,
        ["tipo"] = null,
        ["responsavel_nome"] = null,
        ["responsavel_email"] = null,
        ["responsavel_telefone"] = null,
    };

    private static Dictionary<string, object?> Com(Dictionary<string, object?> body, params (string Key, object? Value)[] valores)
    {
        foreach (var (key, value) in valores) body[key] = value;
        return body;
    }

    private async Task<int> CreateAsync(HttpClient client, object body)
    {
        var response = await client.PostJsonAsync("/api/v1/clientes", body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var data = (await response.JsonAsync()).AssertSuccess("Cliente criado com sucesso.");
        Assert.Equal(["id"], data.Keys());
        return data.GetProperty("id").GetInt32();
    }

    private async Task<JsonElement> DetalheAsync(int id, HttpClient? client = null) =>
        (await (await (client ?? Admin()).GetAsync($"/api/v1/clientes/{id}", Ct)).JsonAsync()).AssertSuccess("Cliente encontrado.");

    private async Task<JsonElement> ListaAsync(string query, HttpClient? client = null) =>
        (await (await (client ?? Admin()).GetAsync($"/api/v1/clientes{query}", Ct)).JsonAsync()).AssertSuccess("Clientes listados com sucesso.");

    private static IEnumerable<string?> RazoesSociais(JsonElement page) => page.GetProperty("data").EnumerateArray().Select(c => c.GetProperty("razao_social").GetString());

    private static string FieldMessage(JsonElement error, string field) =>
        error.GetProperty("details").EnumerateArray().Single(d => d.GetProperty("field").GetString() == field).GetProperty("message").GetString()!;

    /// <summary>Cliente gravado direto no banco (dado preparado), com o endereço em campos.</summary>
    private Task<int> ClienteNoBancoAsync(string razao, string cnpj, string? codigo, string? fantasia = null, string cidade = "Campinas", string uf = "SP",
        string status = ClienteStatus.Ativo, string origem = ClienteOrigem.Interno, int? bu = null, string numero = "1") =>
        factory.WithDbAsync(async db =>
        {
            var c = Cliente.Create(bu ?? _seed.Bu1, razao, fantasia, cnpj, $"Rua {razao}", codigo, status);
            c.Numero = numero;
            c.Bairro = "Centro";
            c.Cidade = cidade;
            c.Uf = uf;
            c.Cep = "13010-000";
            c.Origem = origem;
            c.CodigoTerceirosConferido = codigo is not null;
            db.Clientes.Add(c);
            await db.SaveChangesAsync(Ct);
            return c.Id;
        });

    private Task<int> CicloAsync(int clienteId, int? projetoId, string status, string codigo) =>
        factory.WithDbAsync(async db =>
        {
            var ativo = new Ativo { BusinessUnitId = _seed.Bu1, Descricao = "Impressora", NumeroSerie = $"SN-{codigo}" };
            db.Ativos.Add(ativo);
            await db.SaveChangesAsync(Ct);
            var ciclo = new BaseInstaladaCiclo
            {
                BusinessUnitId = _seed.Bu1, CicloCodigo = codigo, AtivoId = ativo.Id, ClienteId = clienteId, ProjetoId = projetoId, Status = status,
                Situacao = status == "ATIVO" ? "ATIVO" : "INATIVO", DataInicio = new DateTime(2026, 6, 1),
            };
            db.BaseInstaladaCiclos.Add(ciclo);
            await db.SaveChangesAsync(Ct);
            return ciclo.Id;
        });

    private Task<int> AuditCountAsync(string action) => factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == action, Ct));

    /// <summary>Vínculo de Cliente gravado direto no banco (bloco B07, CLI-04), com a situação informada.</summary>
    private Task<int> VinculoAsync(int clienteId, int projetoId, DateTime inicio, DateTime? fim = null, int? contratoId = null,
        string status = VinculoClienteStatus.Ativo) =>
        factory.WithDbAsync(async db =>
        {
            var v = VinculoCliente.Create(_seed.Bu1, clienteId, projetoId, contratoId, inicio, fim);
            v.Status = status;
            db.VinculosClientes.Add(v);
            await db.SaveChangesAsync(Ct);
            return v.Id;
        });

    private Task<HttpResponseMessage> InativarAsync(int id, string? justificativa = "Loja fechada", HttpClient? client = null) =>
        (client ?? Admin()).PostAsJsonAsync($"/api/v1/clientes/{id}/inativar", new { justificativa }, Ct);

    private Task<HttpResponseMessage> ReativarAsync(int id, string? justificativa = "Voltou", HttpClient? client = null) =>
        (client ?? Admin()).PostAsJsonAsync($"/api/v1/clientes/{id}/reativar", new { justificativa }, Ct);

    // ── Contexto e permissões ────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Sem_empresa_ativa_403_generico_e_empresa_sem_vinculo_sai_do_contexto_com_409()
    {
        // Mais de uma empresa disponível: a sessão sem empresa fica sem empresa (com uma só, ela seria assumida — CTX-01).
        await factory.LinkExtraCompanyAsync(_seed.Ana);
        var semBu = factory.ClientFor(_seed.Ana, "ana");
        var missing = await semBu.GetAsync("/api/v1/clientes", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, missing.StatusCode);
        var error = (await missing.JsonAsync()).AssertError("FORBIDDEN", "Você não possui permissão para executar esta ação neste módulo.");
        Assert.Equal("ACTIVE_BUSINESS_UNIT_REQUIRED", error.GetProperty("details")[0].GetProperty("code").GetString());

        // Sessão numa empresa sem vínculo (ex.: o vínculo foi retirado): a empresa sai do contexto na requisição e a resposta é 409 (CTX-02).
        var outraBu = await factory.ClientFor(_seed.Ana, "ana", _seed.Bu2).GetAsync("/api/v1/clientes", Ct);
        Assert.Equal(HttpStatusCode.Conflict, outraBu.StatusCode);
        error = (await outraBu.JsonAsync()).AssertError("context_invalidated",
            "A empresa selecionada deixou de estar disponível para você. Selecione a empresa para continuar.");
        Assert.Equal("empresa", error.GetProperty("details")[0].GetProperty("target").GetString());
        Assert.Contains(outraBu.Headers, h => h.Key == "x-context-notice-code");
    }

    [Fact]
    public async Task CLI01_02_03_sem_a_acao_o_servidor_nega_e_registra_a_negacao()
    {
        var id = await ClienteNoBancoAsync("Alfa", "11222333000181", "000001/01");
        var ana = factory.ClientFor(_seed.Ana, "ana", _seed.Bu1); // Operador: só consultar em clientes

        var inclusao = await ana.PostJsonAsync("/api/v1/clientes", NovaLoja());
        Assert.Equal(HttpStatusCode.Forbidden, inclusao.StatusCode);
        var detail = (await inclusao.JsonAsync()).AssertError("BAD_REQUEST", "Você não possui permissão para executar esta ação neste módulo.")
            .GetProperty("details")[0];
        Assert.Equal(["code", "moduleName", "action"], detail.Keys());
        Assert.Equal(("OPERATIONAL_PERMISSION_DENIED", "clientes", "create"),
            (detail.GetProperty("code").GetString(), detail.GetProperty("moduleName").GetString(), detail.GetProperty("action").GetString()));
        Assert.Equal(1, await AuditCountAsync("acesso_negado_operacional"));

        var alteracao = await ana.PutAsJsonAsync($"/api/v1/clientes/{id}", new { nome_fantasia = "X" }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, alteracao.StatusCode);
        Assert.Equal("update", (await alteracao.JsonAsync()).GetProperty("error").GetProperty("details")[0].GetProperty("action").GetString());
        Assert.Equal(2, await AuditCountAsync("acesso_negado_operacional"));

        await factory.GrantAsync("Operador", false, false, false, false, "clientes");
        foreach (var url in new[] { "/api/v1/clientes", $"/api/v1/clientes/{id}" })
        {
            var consulta = await ana.GetAsync(url, Ct);
            Assert.Equal(HttpStatusCode.Forbidden, consulta.StatusCode);
            Assert.Equal("read", (await consulta.JsonAsync()).GetProperty("error").GetProperty("details")[0].GetProperty("action").GetString());
        }
        Assert.Equal(4, await AuditCountAsync("acesso_negado_operacional"));
        Assert.Null(await factory.WithDbAsync(db => db.Clientes.Where(c => c.Id == id).Select(c => c.NomeFantasia).SingleAsync(Ct)));
    }

    // ── CLI-01 — cadastro ────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CLI01_inclusao_Ativa_na_empresa_do_contexto_detalhe_e_lista_sem_Projetos_Contratos_Empresa_nem_situacao_enviados()
    {
        var client = Admin();
        var body = Com(NovaLoja(), ("business_unit_id", _seed.Bu2), ("status", "INATIVO"), ("origem", "INTEGRACAO"),
            ("projetoIds", new[] { _seed.ProjetoAtivo }), ("contratoIds", new[] { _seed.Contrato }), ("tipo", "LOJA"),
            ("responsavel_email", "joao@techub.com.br"));
        var id = await CreateAsync(client, body);

        var detail = await DetalheAsync(id);
        Assert.Equal(
        [
            "id", "business_unit_id", "razao_social", "nome_fantasia", "cnpj", "endereco", "numero", "complemento", "bairro", "cidade", "uf", "cep",
            "codigo_terceiros", "tipo", "responsavel_nome", "responsavel_email", "responsavel_telefone", "status", "origem", "created_at", "updated_at",
            "codigo_terceiros_bloqueado", "motivo_codigo_terceiros_bloqueado", "vinculos_visiveis", "vinculos", "ciclos", "ciclos_total", "version",
            // Bloco B08 (CLI-07): "Código da loja na planilha", a Localidade de origem, a observação da conversão e os avisos do cadastro.
            "codigo_loja_planilha", "localidade_origem_id", "observacao", "avisos",
        ], detail.Keys());
        Assert.Empty(detail.GetProperty("avisos").EnumerateArray()); // a loja completa da CLI-01 não tem aviso
        Assert.Equal((_seed.Bu1, "ATIVO", "INTERNO"),
            (detail.GetProperty("business_unit_id").GetInt32(), detail.GetProperty("status").GetString(), detail.GetProperty("origem").GetString()));
        Assert.Equal(("12ABC34501DE35", "000244/04", "LOJA"),
            (detail.GetProperty("cnpj").GetString(), detail.GetProperty("codigo_terceiros").GetString(), detail.GetProperty("tipo").GetString()));
        Assert.Empty(detail.GetProperty("vinculos").EnumerateArray()); // os Projetos e Contratos enviados foram ignorados
        Assert.False(detail.GetProperty("codigo_terceiros_bloqueado").GetBoolean());
        Assert.Equal(0, detail.GetProperty("version").GetInt32());
        detail.GetProperty("created_at").AssertIsoUtc();
        Assert.Equal(0, await factory.WithDbAsync(db => db.ClienteProjetos.CountAsync(Ct)));

        var page = await ListaAsync("?search=techub&page=1&pageSize=5&sort=cnpj");
        Assert.Equal(["data", "total", "page", "pageSize"], page.Keys());
        Assert.Equal((1, 5), (page.GetProperty("total").GetInt32(), page.GetProperty("pageSize").GetInt32()));
        Assert.Equal(
        [
            "id", "business_unit_id", "razao_social", "nome_fantasia", "cnpj", "endereco", "numero", "complemento", "bairro", "cidade", "uf", "cep",
            "codigo_terceiros", "status", "origem", "created_at", "updated_at", "avisos",
        ], page.GetProperty("data")[0].Keys());

        var audit = await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Entity == "clientes").Select(a => new { a.Action, a.BusinessUnitId, a.NewValues })
            .ToListAsync(Ct));
        var criacao = Assert.Single(audit);
        Assert.Equal(("criacao_cliente", (int?)_seed.Bu1), (criacao.Action, criacao.BusinessUnitId));
        // Trilha mascarada como no Node: CNPJ com os 4 últimos dígitos visíveis (letras não são dígitos).
        Assert.Contains("\"cnpj\":\"**ABC***01DE35\"", criacao.NewValues);
    }

    [Fact]
    public async Task CLI01_erros_no_campo_com_as_mensagens_da_historia()
    {
        var client = Admin();

        var vazio = await client.PostJsonAsync("/api/v1/clientes", new { });
        Assert.Equal(HttpStatusCode.BadRequest, vazio.StatusCode);
        var error = (await vazio.JsonAsync()).AssertError("VALIDATION_ERROR", "O campo Razão Social é obrigatório.");
        Assert.Equal(["razao_social", "cnpj", "endereco", "numero", "bairro", "cidade", "uf", "cep", "codigo_terceiros"],
            error.GetProperty("details").EnumerateArray().Select(d => d.GetProperty("field").GetString()));
        Assert.All(error.GetProperty("details").EnumerateArray(), d => Assert.Equal(["field", "message"], d.Keys()));
        Assert.Equal("O campo Código de Terceiros é obrigatório.", FieldMessage(error, "codigo_terceiros"));

        async Task<JsonElement> Recusa(Dictionary<string, object?> body)
        {
            var response = await client.PostJsonAsync("/api/v1/clientes", body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            return (await response.JsonAsync()).GetProperty("error");
        }

        Assert.Equal("O CNPJ informado é inválido.", FieldMessage(await Recusa(NovaLoja(cnpj: "11222333000182")), "cnpj"));
        Assert.Equal("Informe um e-mail válido no campo Responsável – E-mail.",
            FieldMessage(await Recusa(Com(NovaLoja(), ("responsavel_email", "joao@"))), "responsavel_email"));
        foreach (var codigo in new[] { "24A/04", "1234567/01", "000244/123", "000244-04" })
            Assert.Equal("Informe o Código de Terceiros no formato 000000/00 (cliente/loja).",
                FieldMessage(await Recusa(NovaLoja(codigo: codigo)), "codigo_terceiros"));
        Assert.Equal("O campo Razão Social permite no máximo 255 caracteres.",
            FieldMessage(await Recusa(NovaLoja(razao: new string('R', 256))), "razao_social"));
        Assert.Equal(0, await factory.WithDbAsync(db => db.Clientes.IgnoreQueryFilters().CountAsync(Ct)));
    }

    [Fact]
    public async Task CLI01_CNPJ_e_endereco_unicos_inclusive_contra_inativo_e_por_empresa()
    {
        var client = Admin();
        var inativo = await CreateAsync(client, NovaLoja(endereco: "Rua das Flores", numero: "100", codigo: "1/1"));
        await factory.WithDbAsync(async db =>
        {
            var c = await db.Clientes.SingleAsync(x => x.Id == inativo, Ct);
            c.Status = ClienteStatus.Inativo;
            return await db.SaveChangesAsync(Ct);
        });

        var repetido = await client.PostJsonAsync("/api/v1/clientes", NovaLoja(endereco: "RUA DAS FLORES ", numero: "100"));
        Assert.Equal(HttpStatusCode.BadRequest, repetido.StatusCode);
        Assert.Equal("cnpj", (await repetido.JsonAsync()).AssertError("VALIDATION_ERROR", "Já existe cliente cadastrado com o CNPJ e endereço informados.")
            .GetProperty("details")[0].GetProperty("field").GetString());

        Assert.True(await CreateAsync(client, NovaLoja(numero: "200")) > 0); // outra loja
        Assert.True(await CreateAsync(Admin(_seed.Bu2), NovaLoja(numero: "100")) > 0); // outra empresa
    }

    [Fact]
    public async Task CLI01_codigo_completado_com_zeros_e_unico_na_empresa()
    {
        var client = Admin();
        var id = await CreateAsync(client, NovaLoja(codigo: "244/4"));
        Assert.Equal("000244/04", (await DetalheAsync(id)).GetProperty("codigo_terceiros").GetString());

        var repetido = await client.PostJsonAsync("/api/v1/clientes", NovaLoja(numero: "200", codigo: "000244/04"));
        Assert.Equal(HttpStatusCode.BadRequest, repetido.StatusCode);
        (await repetido.JsonAsync()).AssertError("VALIDATION_ERROR", "O Código de Terceiros 000244/04 já pertence ao cliente Techub Comércio Ltda – Filial Centro.");

        Assert.True(await CreateAsync(Admin(_seed.Bu2), NovaLoja(codigo: "244/4")) > 0); // outra empresa
    }

    [Fact]
    public async Task Cliente_de_outra_empresa_nao_aparece_nem_e_alteravel()
    {
        var idBu2 = await CreateAsync(Admin(_seed.Bu2), NovaLoja());
        var bu1 = Admin(_seed.Bu1);

        var get = await bu1.GetAsync($"/api/v1/clientes/{idBu2}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        (await get.JsonAsync()).AssertError("NOT_FOUND", "Cliente não encontrado.");
        Assert.Equal(0, (await ListaAsync(string.Empty, bu1)).GetProperty("total").GetInt32());

        var update = await bu1.PatchAsJsonAsync($"/api/v1/clientes/{idBu2}", new { razao_social = "Invasão" }, Ct);
        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await InativarAsync(idBu2, client: bu1)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ReativarAsync(idBu2, client: bu1)).StatusCode);
    }

    // ── CLI-02 — edição ──────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CLI02_edicao_com_historico_anterior_e_novo_versao_e_conflito_e_a_empresa_e_a_situacao_enviadas_nao_mudam()
    {
        var client = Admin();
        var id = await CreateAsync(client, NovaLoja());

        var ok = await client.PutAsJsonAsync($"/api/v1/clientes/{id}",
            new { nome_fantasia = "Filial Norte", business_unit_id = _seed.Bu2, status = "INATIVO", origem = "INTEGRACAO", version = 0 }, Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await ok.JsonAsync()).AssertSuccess("Cliente atualizado com sucesso.").ValueKind);

        var detail = await DetalheAsync(id);
        Assert.Equal(("Filial Norte", _seed.Bu1, "ATIVO", "INTERNO", 1),
            (detail.GetProperty("nome_fantasia").GetString(), detail.GetProperty("business_unit_id").GetInt32(), detail.GetProperty("status").GetString(),
                detail.GetProperty("origem").GetString(), detail.GetProperty("version").GetInt32()));

        var historico = (await (await client.GetAsync($"/api/v1/clientes/{id}/alteracoes", Ct)).JsonAsync()).AssertSuccess("Success");
        var change = Assert.Single(historico[0].GetProperty("changes").EnumerateArray());
        Assert.Equal(("nome_fantasia", "Filial Centro", "Filial Norte"),
            (change.GetProperty("field").GetString(), change.GetProperty("oldValue").GetString(), change.GetProperty("newValue").GetString()));

        var stale = await client.PatchAsJsonAsync($"/api/v1/clientes/{id}", new { razao_social = "Atrasado", version = 0 }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        (await stale.JsonAsync()).AssertError("CONCURRENCY_CONFLICT",
            "Outra pessoa alterou este registro enquanto você editava. Recarregue para ver a versão atual e refaça suas alterações.");

        var evento = Assert.Single(await factory.WithDbAsync(db => db.DomainEvents.ToListAsync(Ct)));
        Assert.Equal("cliente.alterado", evento.EventType);
        var data = JsonNode.Parse(evento.PayloadJson)!["data"]!;
        Assert.Equal(("Rua das Flores", "100", "Centro", "Campinas", "SP", "13010-000"),
            (data["clienteLogradouro"]!.GetValue<string>(), data["clienteNumero"]!.GetValue<string>(), data["clienteBairro"]!.GetValue<string>(),
                data["clienteCidade"]!.GetValue<string>(), data["clienteUf"]!.GetValue<string>(), data["clienteCep"]!.GetValue<string>()));
        Assert.Null(data["clienteEndereco"]); // o endereço não vai mais numa linha só
    }

    [Fact]
    public async Task CLI02_apagar_a_Cidade_e_a_duplicidade_de_CNPJ_e_endereco_sao_recusadas()
    {
        var client = Admin();
        await CreateAsync(client, NovaLoja(endereco: "Rua B", numero: "10", codigo: "1/1"));
        var a = await CreateAsync(client, NovaLoja(endereco: "Rua A", numero: "10", codigo: "1/2"));

        var cidade = await client.PutAsJsonAsync($"/api/v1/clientes/{a}", new { cidade = "" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, cidade.StatusCode);
        (await cidade.JsonAsync()).AssertError("VALIDATION_ERROR", "O campo Cidade é obrigatório.");

        var duplicado = await client.PutAsJsonAsync($"/api/v1/clientes/{a}", new { endereco = "rua b" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, duplicado.StatusCode);
        (await duplicado.JsonAsync()).AssertError("VALIDATION_ERROR", "Já existe cliente cadastrado com o CNPJ e endereço informados.");
        Assert.Equal("Rua A", (await DetalheAsync(a)).GetProperty("endereco").GetString());
    }

    [Fact]
    public async Task CLI02_trava_do_codigo_com_ciclo_Encerrado_e_com_vinculo_Encerrado_sem_ciclo()
    {
        var client = Admin();
        var comCiclo = await CreateAsync(client, NovaLoja(codigo: "244/4"));
        await CicloAsync(comCiclo, _seed.ProjetoAtivo, "ENCERRADO", "BI-2026-000001");

        var detail = await DetalheAsync(comCiclo);
        Assert.True(detail.GetProperty("codigo_terceiros_bloqueado").GetBoolean());
        Assert.Equal("Não pode ser alterado: o cliente tem vínculos ou ciclos, e o OE identifica a loja por este código.",
            detail.GetProperty("motivo_codigo_terceiros_bloqueado").GetString());
        var troca = await client.PutAsJsonAsync($"/api/v1/clientes/{comCiclo}", new { codigo_terceiros = "245/1" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, troca.StatusCode);
        Assert.Equal("codigo_terceiros", (await troca.JsonAsync())
            .AssertError("VALIDATION_ERROR", "Não pode ser alterado: o cliente tem vínculos ou ciclos, e o OE identifica a loja por este código.")
            .GetProperty("details")[0].GetProperty("field").GetString());
        Assert.Equal("000244/04", (await DetalheAsync(comCiclo)).GetProperty("codigo_terceiros").GetString());
        // Com ciclo, só a Razão Social (com o código devolvido igual, como a tela manda): aceita.
        Assert.Equal(HttpStatusCode.OK,
            (await client.PutAsJsonAsync($"/api/v1/clientes/{comCiclo}", new { razao_social = "Nova Razão", codigo_terceiros = "000244/04" }, Ct)).StatusCode);

        // Vínculo de Cliente Encerrado e sem ciclo (CLI-04, bloco B07 — antes, dado preparado com a ligação antigo).
        var comVinculo = await CreateAsync(client, NovaLoja(numero: "200", codigo: "300/1"));
        await VinculoAsync(comVinculo, _seed.ProjetoAtivo, new DateTime(2026, 1, 1), new DateTime(2026, 6, 30), status: VinculoClienteStatus.Encerrado);
        var recusa = await client.PutAsJsonAsync($"/api/v1/clientes/{comVinculo}", new { codigo_terceiros = "301/1" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, recusa.StatusCode);
        (await recusa.JsonAsync()).AssertError("VALIDATION_ERROR",
            "Não pode ser alterado: o cliente tem vínculos ou ciclos, e o OE identifica a loja por este código.");
    }

    [Fact]
    public async Task CLI02_codigo_corrigido_sem_vinculo_nem_ciclo_e_primeiro_preenchimento_com_ciclo_Ativo_vao_para_o_historico()
    {
        var client = Admin();
        var livre = await CreateAsync(client, NovaLoja(codigo: "244/4"));
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/clientes/{livre}", new { codigo_terceiros = "245/1" }, Ct)).StatusCode);
        Assert.Equal("000245/01", (await DetalheAsync(livre)).GetProperty("codigo_terceiros").GetString());
        var correcao = (await (await client.GetAsync($"/api/v1/clientes/{livre}/alteracoes", Ct)).JsonAsync()).GetProperty("data")[0]
            .GetProperty("changes")[0];
        Assert.Equal(("codigo_terceiros", "000244/04", "000245/01"),
            (correcao.GetProperty("field").GetString(), correcao.GetProperty("oldValue").GetString(), correcao.GetProperty("newValue").GetString()));

        // Convertido com o código pendente (CLI-07 — dado preparado no teste) e com um ciclo Ativo.
        var pendente = await ClienteNoBancoAsync("Pendente", "11222333000181", codigo: null);
        await CicloAsync(pendente, _seed.ProjetoAtivo, "ATIVO", "BI-2026-000002");
        Assert.False((await DetalheAsync(pendente)).GetProperty("codigo_terceiros_bloqueado").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/v1/clientes/{pendente}", new { codigo_terceiros = "246/1" }, Ct)).StatusCode);
        Assert.Equal("000246/01", (await DetalheAsync(pendente)).GetProperty("codigo_terceiros").GetString());
        var primeiro = (await (await client.GetAsync($"/api/v1/clientes/{pendente}/alteracoes", Ct)).JsonAsync()).GetProperty("data")[0]
            .GetProperty("changes")[0];
        Assert.Equal(("codigo_terceiros", JsonValueKind.Null, "000246/01"),
            (primeiro.GetProperty("field").GetString(), primeiro.GetProperty("oldValue").ValueKind, primeiro.GetProperty("newValue").GetString()));

        // Pendente com vínculo e o código de outro cliente da empresa: recusado com a mensagem do código repetido.
        var outroPendente = await ClienteNoBancoAsync("Outro Pendente", "11444777000161", codigo: null);
        await VinculoAsync(outroPendente, _seed.ProjetoAtivo, new DateTime(2026, 1, 1));
        var repetido = await client.PutAsJsonAsync($"/api/v1/clientes/{outroPendente}", new { codigo_terceiros = "246/1" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, repetido.StatusCode);
        (await repetido.JsonAsync()).AssertError("VALIDATION_ERROR", "O Código de Terceiros 000246/01 já pertence ao cliente Pendente.");
    }

    // ── CLI-03 — consulta, rede e detalhe ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CLI03_busca_unica_sem_acento_e_sem_caixa_com_todas_as_palavras_CNPJ_com_ou_sem_mascara_e_codigo()
    {
        await ClienteNoBancoAsync("Mercado Alfa", "12345678000190", "000244/04", fantasia: "Filial Centro", cidade: "Campinas");
        await ClienteNoBancoAsync("Mercado Beta", "11222333000181", "000245/01", fantasia: "Filial Centro", cidade: "Jundiaí");
        await ClienteNoBancoAsync("Centro Comércio", "11444777000161", "000246/01", fantasia: "Loja", cidade: "São Paulo");

        Assert.Equal(["Mercado Alfa"], RazoesSociais(await ListaAsync("?search=centro%20campinas")));
        Assert.Equal(["Mercado Beta"], RazoesSociais(await ListaAsync("?search=JUNDIAI")));
        Assert.Equal(["Mercado Alfa"], RazoesSociais(await ListaAsync("?search=12345678000190")));
        Assert.Equal(["Mercado Alfa"], RazoesSociais(await ListaAsync("?search=12.345.678%2F0001-90")));
        Assert.Equal(["Mercado Alfa"], RazoesSociais(await ListaAsync("?search=000244%2F04")));
        Assert.Equal(["Centro Comércio", "Mercado Alfa", "Mercado Beta"], RazoesSociais(await ListaAsync("?search=centro"))); // ordem: Razão Social
    }

    [Fact]
    public async Task CLI03_rede_pelo_codigo_do_cliente_ou_pela_raiz_do_CNPJ_UF_e_situacao()
    {
        await ClienteNoBancoAsync("Loja 1", "12345678000190", "000244/01");
        await ClienteNoBancoAsync("Loja 2", "12345678000271", "000244/02", uf: "RJ");
        await ClienteNoBancoAsync("Loja 3", "11222333000181", "000245/01");
        await ClienteNoBancoAsync("Loja Inativa", "11444777000161", "000246/01", status: ClienteStatus.Inativo);

        Assert.Equal(["Loja 1", "Loja 2"], RazoesSociais(await ListaAsync("?rede=244")));
        Assert.Equal(["Loja 1", "Loja 2"], RazoesSociais(await ListaAsync("?rede=12.345.678")));
        Assert.Empty(RazoesSociais(await ListaAsync("?rede=1234567"))); // fora dos dois formatos
        Assert.Equal(["Loja 2"], RazoesSociais(await ListaAsync("?uf=RJ")));
        Assert.Equal(["Loja 1", "Loja 2", "Loja 3"], RazoesSociais(await ListaAsync("?uf=SP,RJ&status=ATIVO")));

        var semFiltro = await ListaAsync(string.Empty);
        var inativo = semFiltro.GetProperty("data").EnumerateArray().Single(c => c.GetProperty("razao_social").GetString() == "Loja Inativa");
        Assert.Equal("INATIVO", inativo.GetProperty("status").GetString()); // a lista mostra ativos e inativos
        Assert.DoesNotContain("Loja Inativa", RazoesSociais(await ListaAsync("?status=ATIVO")));
        Assert.Equal(["Loja 3", "Loja 2", "Loja 1"], RazoesSociais(await ListaAsync("?search=loja&status=ATIVO&sort=razao_social&order=desc")));
    }

    [Fact]
    public async Task CLI03_filtro_por_Projeto_e_Contrato_e_usuario_restrito_ao_P1_filtrando_P2_recebe_a_lista_vazia()
    {
        var p2 = await factory.WithDbAsync(async db =>
        {
            var projeto = new Domain.Projetos.Projeto { BusinessUnitId = _seed.Bu1, CodigoProjeto = "PRJ-P2", NomeProjeto = "Projeto 2" };
            db.Projetos.Add(projeto);
            await db.SaveChangesAsync(Ct);
            return projeto.Id;
        });
        var loja = await ClienteNoBancoAsync("Loja P1", "12345678000190", "000244/01");
        var outra = await ClienteNoBancoAsync("Loja P2", "11222333000181", "000245/01");
        var doProjeto = await ClienteNoBancoAsync("Loja P1 sem Contrato", "11444777000161", "000246/01");
        var encerrada = await ClienteNoBancoAsync("Loja Encerrada", "11222333000181", "000247/01", numero: "2");
        // CLI-04 (bloco B07): os Vínculos de Cliente Ativos no Projeto e no Contrato — o vínculo sem Contrato vale para qualquer Contrato do Projeto; o
        // Encerrado não conta.
        await VinculoAsync(loja, _seed.ProjetoAtivo, new DateTime(2026, 1, 1), contratoId: _seed.Contrato);
        await VinculoAsync(outra, p2, new DateTime(2026, 1, 1));
        await VinculoAsync(doProjeto, _seed.ProjetoAtivo, new DateTime(2026, 1, 1));
        await VinculoAsync(encerrada, _seed.ProjetoAtivo, new DateTime(2026, 1, 1), new DateTime(2026, 6, 30), status: VinculoClienteStatus.Encerrado);

        Assert.Equal(["Loja P1", "Loja P1 sem Contrato"], RazoesSociais(await ListaAsync($"?projeto_id={_seed.ProjetoAtivo}")));
        Assert.Equal(["Loja P1", "Loja P1 sem Contrato"], RazoesSociais(await ListaAsync($"?contrato_id={_seed.Contrato}")));
        Assert.Equal(["Loja P2"], RazoesSociais(await ListaAsync($"?projeto_id={p2}")));

        await factory.RestrictProjectsAsync(_seed.Ana, _seed.Bu1, _seed.ProjetoAtivo);
        var ana = factory.ClientFor(_seed.Ana, "ana", _seed.Bu1);
        Assert.Equal(0, (await ListaAsync($"?projeto_id={p2}", ana)).GetProperty("total").GetInt32());
        Assert.Equal(["Loja P1", "Loja P1 sem Contrato"], RazoesSociais(await ListaAsync($"?projeto_id={_seed.ProjetoAtivo}", ana)));
        Assert.Equal(4, (await ListaAsync(string.Empty, ana)).GetProperty("total").GetInt32()); // sem filtro: toda a empresa
    }

    [Fact]
    public async Task CLI03_detalhe_com_dois_vinculos_em_ordem_cronologica_o_ciclo_e_o_historico_e_o_restrito_so_ve_os_do_seu_Projeto()
    {
        var p2 = await factory.WithDbAsync(async db =>
        {
            var projeto = new Domain.Projetos.Projeto { BusinessUnitId = _seed.Bu1, CodigoProjeto = "PRJ-P2", NomeProjeto = "Projeto 2" };
            db.Projetos.Add(projeto);
            await db.SaveChangesAsync(Ct);
            return projeto.Id;
        });
        var loja = await CreateAsync(Admin(), NovaLoja());
        // CLI-04 (bloco B07): dois Vínculos de Cliente — P1 em 2027 (gravado primeiro) e P2 em 2026, encerrado; a ordem é a da vigência.
        await factory.GrantAdminAsync("vinculos_clientes");
        await VinculoAsync(loja, _seed.ProjetoAtivo, new DateTime(2027, 2, 1));
        await VinculoAsync(loja, p2, new DateTime(2026, 3, 1), new DateTime(2026, 12, 31), status: VinculoClienteStatus.Encerrado);
        await CicloAsync(loja, _seed.ProjetoAtivo, "ATIVO", "BI-2026-000010");
        await CicloAsync(loja, p2, "PENDENTE", "BI-2026-000011");

        var detail = await DetalheAsync(loja);
        Assert.True(detail.GetProperty("vinculos_visiveis").GetBoolean());
        var vinculos = detail.GetProperty("vinculos").EnumerateArray().ToList();
        Assert.Equal(["PRJ-P2", "PRJ-1"], vinculos.Select(v => v.GetProperty("codigo_projeto").GetString())); // cronológica
        Assert.Equal(["id", "projeto_id", "codigo_projeto", "nome_projeto", "contrato_id", "numero_contrato", "vigencia_inicial", "vigencia_final",
            "status", "encerrado_antes_do_inicio"], vinculos[0].Keys());
        Assert.Equal(("2026-03-01", "2026-12-31", "ENCERRADO"), (vinculos[0].GetProperty("vigencia_inicial").GetString(),
            vinculos[0].GetProperty("vigencia_final").GetString(), vinculos[0].GetProperty("status").GetString()));
        Assert.Equal(("2027-02-01", JsonValueKind.Null, "ATIVO"), (vinculos[1].GetProperty("vigencia_inicial").GetString(),
            vinculos[1].GetProperty("vigencia_final").ValueKind, vinculos[1].GetProperty("status").GetString()));
        var ciclos = detail.GetProperty("ciclos").EnumerateArray().ToList();
        Assert.Equal(["BI-2026-000011", "BI-2026-000010"], ciclos.Select(c => c.GetProperty("ciclo_codigo").GetString()));
        Assert.Equal(["id", "ciclo_codigo", "ativo_id", "numero_serie", "ativo_descricao", "status", "projeto_id", "codigo_projeto"], ciclos[0].Keys());
        Assert.Equal(2, detail.GetProperty("ciclos_total").GetInt32());
        Assert.NotEmpty((await (await Admin().GetAsync($"/api/v1/clientes/{loja}/alteracoes", Ct)).JsonAsync()).GetProperty("data").EnumerateArray());

        // Sem consultar em vinculos_clientes, os vínculos não aparecem (CLI-03 com a CLI-04); os ciclos e os dados cadastrais, sim.
        var semVinculos = await DetalheAsync(loja, factory.ClientFor(_seed.Ana, "ana", _seed.Bu1));
        Assert.False(semVinculos.GetProperty("vinculos_visiveis").GetBoolean());
        Assert.Empty(semVinculos.GetProperty("vinculos").EnumerateArray());
        Assert.Equal(2, semVinculos.GetProperty("ciclos_total").GetInt32());

        await factory.GrantAsync("Operador", false, true, false, false, "vinculos_clientes");
        await factory.RestrictProjectsAsync(_seed.Ana, _seed.Bu1, _seed.ProjetoAtivo);
        var restrito = await DetalheAsync(loja, factory.ClientFor(_seed.Ana, "ana", _seed.Bu1));
        Assert.Equal(["PRJ-1"], restrito.GetProperty("vinculos").EnumerateArray().Select(v => v.GetProperty("codigo_projeto").GetString()));
        Assert.Equal(["BI-2026-000010"], restrito.GetProperty("ciclos").EnumerateArray().Select(c => c.GetProperty("ciclo_codigo").GetString()));
        Assert.Equal("Techub Comércio Ltda", restrito.GetProperty("razao_social").GetString()); // dados cadastrais para toda a empresa
    }

    // ── CLI-08 — origem ──────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CLI08_origem_Interno_para_a_tela_e_os_atuais_e_trava_do_codigo_na_origem_Integracao()
    {
        var pelaTela = await CreateAsync(Admin(), NovaLoja());
        Assert.Equal("INTERNO", (await DetalheAsync(pelaTela)).GetProperty("origem").GetString());
        var atual = await factory.WithDbAsync(async db =>
        {
            var c = Cliente.Create(_seed.Bu1, "Cliente Atual", null, "11222333000181", "Rua Antiga, 1", null, null);
            db.Clientes.Add(c);
            await db.SaveChangesAsync(Ct);
            return c.Id;
        });
        Assert.Equal("INTERNO", (await DetalheAsync(atual)).GetProperty("origem").GetString());

        // Origem Integração sem vínculo nem ciclo (dado preparado no teste: ainda não há canal que crie Cliente de integração).
        var integracao = await ClienteNoBancoAsync("Loja OE", "11444777000161", "000500/01", fantasia: "OE", origem: ClienteOrigem.Integracao);
        var detail = await DetalheAsync(integracao);
        Assert.Equal(("INTEGRACAO", true, "O Código de Terceiros de Cliente de origem Integração não pode ser alterado."),
            (detail.GetProperty("origem").GetString(), detail.GetProperty("codigo_terceiros_bloqueado").GetBoolean(),
                detail.GetProperty("motivo_codigo_terceiros_bloqueado").GetString()));
        var troca = await Admin().PutAsJsonAsync($"/api/v1/clientes/{integracao}", new { codigo_terceiros = "501/1" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, troca.StatusCode);
        (await troca.JsonAsync()).AssertError("VALIDATION_ERROR", "O Código de Terceiros de Cliente de origem Integração não pode ser alterado.");
        Assert.Equal(HttpStatusCode.OK, (await Admin().PutAsJsonAsync($"/api/v1/clientes/{integracao}", new { nome_fantasia = "Outra" }, Ct)).StatusCode);
        var depois = await DetalheAsync(integracao);
        Assert.Equal(("Outra", "000500/01"), (depois.GetProperty("nome_fantasia").GetString(), depois.GetProperty("codigo_terceiros").GetString()));
    }

    // ── CLI-07 / AJ-BI-01 (bloco B08): as rotas antigas dos vínculos saíram; avisos e o filtro "Sem Código de Terceiros" ────────────────────

    [Fact]
    public async Task CLI07_AJBI01_rotas_antigas_dos_vinculos_com_projetos_e_contratos_nao_existem_mais()
    {
        var client = Admin();
        var id = await CreateAsync(client, NovaLoja());

        foreach (var (metodo, rota) in new[]
                 {
                     (HttpMethod.Post, $"/api/v1/clientes/{id}/projetos/{_seed.ProjetoAtivo}"), (HttpMethod.Post, $"/api/v1/clientes/{id}/contratos/{_seed.Contrato}"),
                     (HttpMethod.Delete, $"/api/v1/clientes/{id}/projetos/{_seed.ProjetoAtivo}"), (HttpMethod.Delete, $"/api/v1/clientes/{id}/contratos/{_seed.Contrato}"),
                     (HttpMethod.Get, $"/api/v1/clientes/{id}/projetos"), (HttpMethod.Get, $"/api/v1/clientes/{id}/contratos"),
                 })
        {
            var response = await client.SendAsync(new HttpRequestMessage(metodo, rota), Ct);
            Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed, $"{metodo} {rota}: {response.StatusCode}");
        }
        Assert.Equal(0, await factory.WithDbAsync(db => db.ClienteProjetos.IgnoreQueryFilters().CountAsync(Ct)));
    }

    [Fact]
    public async Task CLI07_lista_com_avisos_e_filtro_sem_codigo_de_terceiros()
    {
        var client = Admin();
        var completo = await CreateAsync(client, NovaLoja());
        var legado = await factory.WithDbAsync(async db =>
        {
            var c = Cliente.Create(_seed.Bu1, "Legado SA", null, "11444777000161", "Rua Velha, 10", null, null);
            c.CodigoLojaPlanilha = "0012";
            db.Clientes.Add(c);
            await db.SaveChangesAsync(Ct);
            return c.Id;
        });

        var lista = (await (await client.GetAsync("/api/v1/clientes?sem_codigo_terceiros=true", Ct)).JsonAsync()).AssertSuccess("Clientes listados com sucesso.");
        var item = Assert.Single(lista.GetProperty("data").EnumerateArray());
        Assert.Equal(legado, item.GetProperty("id").GetInt32());
        Assert.Equal(["Endereço a completar", "Código de Terceiros obrigatório"], item.GetProperty("avisos").EnumerateArray().Select(a => a.GetString()));
        var todos = (await (await client.GetAsync("/api/v1/clientes", Ct)).JsonAsync()).AssertSuccess("Clientes listados com sucesso.");
        Assert.Contains(todos.GetProperty("data").EnumerateArray(), c => c.GetProperty("id").GetInt32() == completo);

        var detalhe = await DetalheAsync(legado);
        Assert.Equal(("0012", JsonValueKind.Null), (detalhe.GetProperty("codigo_loja_planilha").GetString(), detalhe.GetProperty("observacao").ValueKind));
    }

    // ── CLI-06 — inativação e reativação (bloco B07) ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CLI06_inativacao_por_situacao_sem_excluir_encerra_os_vinculos_Ativos_e_o_cliente_continua_na_lista()
    {
        factory.Time.Set(new DateTimeOffset(2027, 7, 10, 15, 0, 0, TimeSpan.Zero)); // 10/07/2027 em São Paulo
        await factory.GrantAdminAsync("vinculos_clientes");
        var p2 = await factory.WithDbAsync(async db =>
        {
            var projeto = new Domain.Projetos.Projeto { BusinessUnitId = _seed.Bu1, CodigoProjeto = "PRJ-P2", NomeProjeto = "Projeto 2" };
            db.Projetos.Add(projeto);
            await db.SaveChangesAsync(Ct);
            return projeto.Id;
        });
        var id = await CreateAsync(Admin(), NovaLoja());
        var vigente1 = await VinculoAsync(id, _seed.ProjetoAtivo, new DateTime(2027, 1, 1));
        var vigente2 = await VinculoAsync(id, p2, new DateTime(2027, 2, 1), new DateTime(2027, 12, 31));
        var futuro = await VinculoAsync(id, _seed.ProjetoAtivo, new DateTime(2027, 9, 1), contratoId: _seed.Contrato);
        var encerrado = await VinculoAsync(id, _seed.ProjetoAtivo, new DateTime(2026, 1, 1), new DateTime(2027, 3, 31), status: VinculoClienteStatus.Encerrado);
        await CicloAsync(id, _seed.ProjetoAtivo, "ENCERRADO", "BI-2026-000001"); // o único ciclo está Encerrado: não impede

        var response = await InativarAsync(id, "Loja fechada", Admin());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("INATIVO", (await response.JsonAsync()).AssertSuccess("Cliente inativado com sucesso.").GetProperty("status").GetString());
        var row = await factory.WithDbAsync(db => db.Clientes.IgnoreQueryFilters().SingleAsync(c => c.Id == id, Ct));
        Assert.Equal(("INATIVO", (DateTime?)null), (row.Status, row.DeletedAt)); // sem exclusão lógica
        var lista = await ListaAsync(string.Empty);
        Assert.Equal("INATIVO", lista.GetProperty("data").EnumerateArray().Single(c => c.GetProperty("id").GetInt32() == id).GetProperty("status").GetString());
        Assert.DoesNotContain(id, (await ListaAsync("?status=ATIVO")).GetProperty("data").EnumerateArray().Select(c => c.GetProperty("id").GetInt32()));

        var vinculos = await factory.WithDbAsync(db => db.VinculosClientes.AsNoTracking().ToDictionaryAsync(v => v.Id, Ct));
        Assert.Equal((VinculoClienteStatus.Encerrado, (DateTime?)new DateTime(2027, 7, 10), "Inativação do cliente"),
            (vinculos[vigente1].Status, vinculos[vigente1].VigenciaFinal, vinculos[vigente1].Justificativa));
        Assert.Equal((VinculoClienteStatus.Encerrado, (DateTime?)new DateTime(2027, 7, 10)), (vinculos[vigente2].Status, vinculos[vigente2].VigenciaFinal));
        Assert.Equal((VinculoClienteStatus.Encerrado, (DateTime?)new DateTime(2027, 9, 1), true),
            (vinculos[futuro].Status, vinculos[futuro].VigenciaFinal, vinculos[futuro].EncerradoAntesDoInicio));
        Assert.False(vinculos[futuro].VigenteEm(new DateTime(2027, 9, 1))); // não conta como vigente em 01/09/2027
        Assert.Equal(((DateTime?)new DateTime(2027, 3, 31), (string?)null), (vinculos[encerrado].VigenciaFinal, vinculos[encerrado].Justificativa));

        var historico = (await (await Admin().GetAsync($"/api/v1/clientes/{id}/alteracoes", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal("inativacao_cliente", historico[0].GetProperty("action").GetString());
        Assert.Equal(3, await AuditCountAsync("encerramento_vinculo_cliente"));
        Assert.Equal(1, await factory.WithDbAsync(db => db.DomainEvents.CountAsync(e => e.EventType == "cliente.alterado", Ct)));
    }

    [Fact]
    public async Task CLI06_inativacao_recusada_com_ciclo_Pendente_lista_o_ciclo_e_sem_justificativa()
    {
        var id = await CreateAsync(Admin(), NovaLoja());
        await CicloAsync(id, _seed.ProjetoAtivo, "PENDENTE", "BI-2026-000005");

        var semJustificativa = await InativarAsync(id, "  ");
        Assert.Equal(HttpStatusCode.BadRequest, semJustificativa.StatusCode);
        Assert.Equal("justificativa", (await semJustificativa.JsonAsync()).AssertError("VALIDATION_ERROR", "Informe a justificativa.")
            .GetProperty("details")[0].GetProperty("field").GetString());

        var comCiclo = await InativarAsync(id);
        Assert.Equal(HttpStatusCode.Conflict, comCiclo.StatusCode);
        var error = (await comCiclo.JsonAsync()).AssertError("CLIENTE_COM_CICLOS_NAO_ENCERRADOS",
            "O cliente não pode ser inativado: tem os ciclos BI-2026-000005 não encerrados.");
        Assert.Equal("CICLO_NAO_ENCERRADO", error.GetProperty("details")[0].GetProperty("code").GetString());
        Assert.Equal("ATIVO", (await DetalheAsync(id)).GetProperty("status").GetString());
        Assert.Equal(0, await AuditCountAsync("inativacao_cliente"));
    }

    [Fact]
    public async Task CLI06_reativacao_com_justificativa_os_vinculos_continuam_encerrados_e_transicao_que_nao_cabe_e_recusada()
    {
        var id = await CreateAsync(Admin(), NovaLoja());
        var vinculo = await VinculoAsync(id, _seed.ProjetoAtivo, new DateTime(2026, 1, 1));

        var reativarAtivo = await ReativarAsync(id);
        Assert.Equal(HttpStatusCode.BadRequest, reativarAtivo.StatusCode);
        (await reativarAtivo.JsonAsync()).AssertError("VALIDATION_ERROR", "Transição de situação não permitida para o cliente.");

        Assert.Equal(HttpStatusCode.OK, (await InativarAsync(id)).StatusCode);
        var inativarDeNovo = await InativarAsync(id);
        (await inativarDeNovo.JsonAsync()).AssertError("VALIDATION_ERROR", "Transição de situação não permitida para o cliente.");
        var semJustificativa = await ReativarAsync(id, null);
        (await semJustificativa.JsonAsync()).AssertError("VALIDATION_ERROR", "Informe a justificativa.");

        var reativacao = await ReativarAsync(id, "Voltou a ser atendido");
        Assert.Equal(HttpStatusCode.OK, reativacao.StatusCode);
        Assert.Equal("ATIVO", (await reativacao.JsonAsync()).AssertSuccess("Cliente reativado com sucesso.").GetProperty("status").GetString());
        Assert.Equal(VinculoClienteStatus.Encerrado,
            await factory.WithDbAsync(db => db.VinculosClientes.Where(v => v.Id == vinculo).Select(v => v.Status).SingleAsync(Ct)));
        var historico = (await (await Admin().GetAsync($"/api/v1/clientes/{id}/alteracoes", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(["reativacao_cliente", "inativacao_cliente", "criacao_cliente"], historico.EnumerateArray().Select(e => e.GetProperty("action").GetString()));
    }

    [Fact]
    public async Task CLI06_inativar_pede_excluir_reativar_pede_alterar_e_a_antiga_rota_DELETE_saiu()
    {
        var id = await CreateAsync(Admin(), NovaLoja());
        var ana = factory.ClientFor(_seed.Ana, "ana", _seed.Bu1); // Operador: só consultar em clientes

        var inativar = await InativarAsync(id, client: ana);
        Assert.Equal(HttpStatusCode.Forbidden, inativar.StatusCode);
        Assert.Equal("delete", (await inativar.JsonAsync()).GetProperty("error").GetProperty("details")[0].GetProperty("action").GetString());
        var reativar = await ReativarAsync(id, client: ana);
        Assert.Equal("update", (await reativar.JsonAsync()).GetProperty("error").GetProperty("details")[0].GetProperty("action").GetString());
        Assert.Equal(2, await AuditCountAsync("acesso_negado_operacional"));

        var delete = await Admin().DeleteAsync($"/api/v1/clientes/{id}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        (await delete.JsonAsync()).AssertError("ROUTE_NOT_FOUND", "Rota não encontrada.");
        Assert.Equal("ATIVO", (await DetalheAsync(id)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Id_invalido_na_rota_e_nao_encontrado_como_no_Node()
    {
        var response = await Admin().GetAsync("/api/v1/clientes/abc", Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        (await response.JsonAsync()).AssertError("NOT_FOUND", "Cliente não encontrado.");
    }
}
