using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Configuracoes;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Catálogo de equipamentos (bloco B05): /api/v1/cadastros/{fabricantes,tecnologias,tipos-ativo,modelos-ativo} pelos critérios da CAT-01 (nome
/// único pela forma normalizada, inativação e reativação com justificativa, sem exclusão, permissão) e da CAT-02 (Part Number e Código do Produto
/// únicos, Part Number imutável, trava do Modelo em uso, a exceção do relatório da CAT-05 antes da conversão), mais o contrato que continua (envelope,
/// chaves, trilha, eventos, lista, histórico).
/// </summary>
public sealed class CadastrosApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _seed = null!;

    public async ValueTask InitializeAsync()
    {
        _seed = await factory.ResetAsync();
        await factory.GrantAdminAsync("fabricantes", "tecnologias", "tipos_ativo", "modelos_ativo");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin(int? bu = null) => factory.ClientFor(_seed.Admin, "admin", bu ?? _seed.Bu1);

    private static async Task<int> CreateAsync(HttpClient client, string recurso, object body)
    {
        var response = await client.PostJsonAsync($"/api/v1/cadastros/{recurso}", body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.JsonAsync()).GetProperty("data").GetProperty("id").GetInt32();
    }

    private static Task<HttpResponseMessage> SituacaoAsync(HttpClient client, string recurso, int id, string acao, string? justificativa) =>
        client.PostJsonAsync($"/api/v1/cadastros/{recurso}/{id}/{acao}", new { justificativa });

    /// <summary>Cadastro gravado direto no banco (dados atuais, de antes da conversão da CAT-05).</summary>
    private Task<int> SeedAsync<T>(T cadastro) where T : class =>
        factory.WithDbAsync(async db =>
        {
            db.Add(cadastro);
            await db.SaveChangesAsync(Ct);
            return (int)db.Entry(cadastro).Property("Id").CurrentValue!;
        });

    private Task<int> AtivoAsync(int modeloId, string status = AtivoStatus.Ativo) =>
        SeedAsync(new Ativo { BusinessUnitId = _seed.Bu1, Descricao = $"Ativo do modelo {modeloId}", ModeloId = modeloId, Status = status });

    // ── CAT-01: Fabricante, Tecnologia e Tipo de Ativo ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Fabricante_inclusao_detalhe_lista_edicao_trilha_e_evento()
    {
        var client = Admin();

        var created = await client.PostJsonAsync("/api/v1/cadastros/fabricantes", new { nome = "  Dell  ", codigo_terceiros = " " });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var createdData = (await created.JsonAsync()).AssertSuccess("Fabricante criado com sucesso.");
        Assert.Equal(["id"], createdData.Keys()); // sem "Replicar também para", só o id
        var id = createdData.GetProperty("id").GetInt32();

        var item = (await (await client.GetAsync($"/api/v1/cadastros/fabricantes/{id}", Ct)).JsonAsync()).AssertSuccess("Fabricante carregado.");
        Assert.Equal(["id", "business_unit_id", "nome", "codigo_terceiros", "status", "created_at", "updated_at"], item.Keys());
        Assert.Equal("Dell", item.GetProperty("nome").GetString());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("codigo_terceiros").ValueKind);
        Assert.Equal("ATIVO", item.GetProperty("status").GetString());
        item.GetProperty("created_at").AssertIsoUtc();

        var page = (await (await client.GetAsync("/api/v1/cadastros/fabricantes?pageSize=5abc", Ct)).JsonAsync())
            .AssertSuccess("Fabricantes listados com sucesso.");
        Assert.Equal(["data", "total", "page", "pageSize"], page.Keys());
        Assert.Equal(5, page.GetProperty("pageSize").GetInt32()); // parseInt("5abc") = 5
        Assert.Equal(["id", "business_unit_id", "nome", "codigo_terceiros", "status", "created_at", "updated_at"], page.GetProperty("data")[0].Keys());

        // A situação enviada na edição é ignorada (muda só pelas ações).
        var update = await client.PutAsync($"/api/v1/cadastros/fabricantes/{id}", Http.Body("""{"codigo_terceiros":"DELL-ERP","status":"INATIVO"}"""), Ct);
        var atualizado = (await update.JsonAsync()).AssertSuccess("Fabricante atualizado com sucesso.");
        Assert.Equal(("DELL-ERP", "ATIVO"), (atualizado.GetProperty("codigo_terceiros").GetString(), atualizado.GetProperty("status").GetString()));

        var audit = await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Entity == "fabricantes").OrderBy(a => a.Id).ToListAsync(Ct));
        Assert.Equal(["criacao_fabricantes", "edicao_fabricantes"], audit.Select(a => a.Action));
        Assert.Equal($$"""{"business_unit_id":{{_seed.Bu1}},"nome":"Dell","codigo_terceiros":null,"status":"ATIVO"}""", audit[0].NewValues);
        Assert.Equal("""{"codigo_terceiros":null}""", audit[1].OldValues);
        Assert.Equal("""{"codigo_terceiros":"DELL-ERP"}""", audit[1].NewValues);

        var evento = await factory.WithDbAsync(db => db.DomainEvents.SingleAsync(Ct));
        Assert.Equal(("fabricante.codigo_terceiros_alterado", "fabricante"), (evento.EventType, evento.AggregateType));
        var data = JsonNode.Parse(evento.PayloadJson)!["data"]!.AsObject();
        Assert.Equal("DELL-ERP", data["codigoTerceirosNovo"]!.GetValue<string>());
        Assert.Null(data["codigoTerceirosAnterior"]);
        Assert.Equal("""[{"field":"codigo_terceiros","oldValue":null,"newValue":"DELL-ERP"}]""", data["changes"]!.ToJsonString());

        // Nada mudou = nada gravado.
        await client.PatchAsync($"/api/v1/cadastros/fabricantes/{id}", Http.Body("""{"nome":"Dell","codigo_terceiros":"DELL-ERP"}"""), Ct);
        Assert.Equal(2, await factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Entity == "fabricantes", Ct)));
    }

    [Theory]
    [InlineData("tecnologias", "Tecnologia criada com sucesso.", "Tecnologias listadas com sucesso.")]
    [InlineData("tipos-ativo", "Tipo de ativo criado com sucesso.", "Tipos de ativo listados com sucesso.")]
    public async Task Tecnologias_e_tipos_usam_o_mesmo_codigo(string recurso, string createdMessage, string listMessage)
    {
        var client = Admin();
        var created = await client.PostJsonAsync($"/api/v1/cadastros/{recurso}", new { nome = "Notebook" });
        (await created.JsonAsync()).AssertSuccess(createdMessage);
        var list = await client.GetAsync($"/api/v1/cadastros/{recurso}?search=note", Ct);
        Assert.Equal(1, (await list.JsonAsync()).AssertSuccess(listMessage).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task CA1_unicidade_pela_forma_normalizada_inclusive_com_o_inativo_e_por_empresa()
    {
        var client = Admin();
        var marca = await CreateAsync(client, "fabricantes", new { nome = "Marca X" });
        (await (await SituacaoAsync(client, "fabricantes", marca, "inativar", "Fora de linha")).JsonAsync()).AssertSuccess("Fabricante inativado com sucesso.");

        var repetido = await client.PostJsonAsync("/api/v1/cadastros/fabricantes", new { nome = "  marca   x " });
        Assert.Equal(HttpStatusCode.BadRequest, repetido.StatusCode);
        var error = (await repetido.JsonAsync()).AssertError("VALIDATION_ERROR", "Já existe fabricante cadastrado com este nome.");
        Assert.Equal("""[{"field":"nome","message":"Já existe fabricante cadastrado com este nome."}]""", error.GetProperty("details").GetRawText());

        // Tecnologia e Tipo de Ativo com a mensagem de cada um.
        await CreateAsync(client, "tecnologias", new { nome = "Laser" });
        (await (await client.PostJsonAsync("/api/v1/cadastros/tecnologias", new { nome = "LASER" })).JsonAsync())
            .AssertError("VALIDATION_ERROR", "Já existe tecnologia cadastrada com este nome.");
        await CreateAsync(client, "tipos-ativo", new { nome = "Impressora" });
        (await (await client.PostJsonAsync("/api/v1/cadastros/tipos-ativo", new { nome = "impressora" })).JsonAsync())
            .AssertError("VALIDATION_ERROR", "Já existe tipo de ativo cadastrado com este nome.");

        // Outra empresa pode ter o mesmo nome.
        Assert.Equal(HttpStatusCode.Created, (await Admin(_seed.Bu2).PostJsonAsync("/api/v1/cadastros/tecnologias", new { nome = "Laser" })).StatusCode);

        // Obrigatório e até 120, todos os erros de uma vez.
        var invalido = await client.PostJsonAsync("/api/v1/cadastros/fabricantes", new { nome = "   ", codigo_terceiros = new string('C', 121) });
        Assert.Equal(
            """[{"field":"nome","message":"O campo Nome é obrigatório."},{"field":"codigo_terceiros","message":"O campo Código de Terceiros permite no máximo 120 caracteres."}]""",
            (await invalido.JsonAsync()).AssertError("VALIDATION_ERROR", "O campo Nome é obrigatório.").GetProperty("details").GetRawText());
        (await (await client.PostJsonAsync("/api/v1/cadastros/fabricantes", new { nome = new string('N', 121) })).JsonAsync())
            .AssertError("VALIDATION_ERROR", "O campo Nome permite no máximo 120 caracteres.");
    }

    [Fact]
    public async Task CA1_dados_atuais_repetidos_antes_da_conversao_aceitam_alterar_o_codigo_e_renomear()
    {
        var client = Admin();
        var x1 = await SeedAsync(new Fabricante { BusinessUnitId = _seed.Bu1, Nome = "Marca X" });
        var x2 = await SeedAsync(new Fabricante { BusinessUnitId = _seed.Bu1, Nome = "MARCA X" });
        var longo = await SeedAsync(new Fabricante { BusinessUnitId = _seed.Bu1, Nome = new string('L', 130) });

        var codigo = await client.PatchAsync($"/api/v1/cadastros/fabricantes/{x1}", Http.Body("""{"nome":"Marca X","codigo_terceiros":"MX"}"""), Ct);
        (await codigo.JsonAsync()).AssertSuccess("Fabricante atualizado com sucesso.");
        var renomeia = await client.PatchAsync($"/api/v1/cadastros/fabricantes/{x2}", Http.Body("""{"nome":"Marca Y"}"""), Ct);
        Assert.Equal("Marca Y", (await renomeia.JsonAsync()).AssertSuccess("Fabricante atualizado com sucesso.").GetProperty("nome").GetString());
        // O nome já gravado acima de 120 continua aceito enquanto não muda.
        var semMudarNome = await client.PatchAsync($"/api/v1/cadastros/fabricantes/{longo}", Http.Body($$"""{"nome":"{{new string('L', 130)}}","codigo_terceiros":"L1"}"""), Ct);
        (await semMudarNome.JsonAsync()).AssertSuccess("Fabricante atualizado com sucesso.");
        // Renomear para o nome (normalizado) de outro é recusado.
        var paraOutro = await client.PatchAsync($"/api/v1/cadastros/fabricantes/{x2}", Http.Body("""{"nome":" marca  x"}"""), Ct);
        (await paraOutro.JsonAsync()).AssertError("VALIDATION_ERROR", "Já existe fabricante cadastrado com este nome.");
    }

    [Fact]
    public async Task CA2_inativacao_com_justificativa_nao_muda_o_modelo_e_sai_das_opcoes()
    {
        await factory.GrantAsync("Administrador", false, true, false, false, "ativos"); // os lookups dos cadastros pedem ativos
        var client = Admin();
        var (fabricante, tecnologia, tipo) = await RelacoesAsync(client);
        var modelo = await CreateAsync(client, "modelos-ativo", Modelo(fabricante, tecnologia, tipo, "M1", "PN-1", "PRD-1"));

        var inativado = await SituacaoAsync(client, "tipos-ativo", tipo, "inativar", "  Tipo descontinuado  ");
        var dto = (await inativado.JsonAsync()).AssertSuccess("Tipo de ativo inativado com sucesso.");
        Assert.Equal("INATIVO", dto.GetProperty("status").GetString());
        var detalhe = (await (await client.GetAsync($"/api/v1/cadastros/modelos-ativo/{modelo}", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal((tipo, "INATIVO", "ATIVO"),
            (detalhe.GetProperty("tipo_ativo_id").GetInt32(), detalhe.GetProperty("tipo_ativo_status").GetString(), detalhe.GetProperty("status").GetString()));

        // O Inativo continua na lista (não é excluído) e sai das opções.
        Assert.Equal(1, (await (await client.GetAsync("/api/v1/cadastros/tipos-ativo?status=INATIVO", Ct)).JsonAsync()).GetProperty("data").GetProperty("total").GetInt32());
        Assert.Empty((await (await client.GetAsync("/api/v1/lookups/tipos-ativo", Ct)).JsonAsync()).GetProperty("data").EnumerateArray());

        // Fabricante Inativo: fora das opções do Modelo, e o Modelo que o usa mostra a situação para a tela marcar "(inativo)".
        await SituacaoAsync(client, "fabricantes", fabricante, "inativar", "Fora de linha");
        Assert.Empty((await (await client.GetAsync("/api/v1/lookups/fabricantes", Ct)).JsonAsync()).GetProperty("data").EnumerateArray());
        Assert.Equal(0, (await (await client.GetAsync("/api/v1/cadastros/fabricantes?status=ATIVO", Ct)).JsonAsync()).GetProperty("data").GetProperty("total").GetInt32());
        var modeloDepois = (await (await client.GetAsync($"/api/v1/cadastros/modelos-ativo/{modelo}", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(("Dell", "INATIVO"), (modeloDepois.GetProperty("fabricante_nome").GetString(), modeloDepois.GetProperty("fabricante_status").GetString()));

        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "inativacao_tipos_ativo", Ct));
        Assert.Equal("""{"status":"ATIVO"}""", audit.OldValues);
        Assert.Equal("""{"status":"INATIVO","justificativa":"Tipo descontinuado"}""", audit.NewValues);
    }

    [Fact]
    public async Task CA2_reativacao_pede_justificativa_e_a_transicao_que_nao_cabe_e_recusada()
    {
        var client = Admin();
        var fabricante = await CreateAsync(client, "fabricantes", new { nome = "Marca X" });
        await SituacaoAsync(client, "fabricantes", fabricante, "inativar", "Fora de linha");

        var semJustificativa = await SituacaoAsync(client, "fabricantes", fabricante, "reativar", "   ");
        Assert.Equal(HttpStatusCode.BadRequest, semJustificativa.StatusCode);
        var erro = (await semJustificativa.JsonAsync()).AssertError("VALIDATION_ERROR", "Informe a justificativa.");
        Assert.Equal("justificativa", erro.GetProperty("details")[0].GetProperty("field").GetString());
        (await (await SituacaoAsync(client, "fabricantes", fabricante, "reativar", new string('J', 1001))).JsonAsync())
            .AssertError("VALIDATION_ERROR", "O campo Justificativa permite no máximo 1000 caracteres.");
        Assert.Equal("INATIVO", await factory.WithDbAsync(db => db.Fabricantes.Where(f => f.Id == fabricante).Select(f => f.Status).SingleAsync(Ct)));
        (await (await SituacaoAsync(client, "fabricantes", fabricante, "reativar", "Voltou")).JsonAsync()).AssertSuccess("Fabricante reativado com sucesso.");

        var tecnologia = await CreateAsync(client, "tecnologias", new { nome = "Laser" });
        var reativarAtiva = await SituacaoAsync(client, "tecnologias", tecnologia, "reativar", "Sem motivo");
        Assert.Equal(HttpStatusCode.BadRequest, reativarAtiva.StatusCode);
        (await reativarAtiva.JsonAsync()).AssertError("VALIDATION_ERROR", "Transição de situação não permitida para a tecnologia.");
        var tipo = await CreateAsync(client, "tipos-ativo", new { nome = "Impressora" });
        await SituacaoAsync(client, "tipos-ativo", tipo, "inativar", "x");
        (await (await SituacaoAsync(client, "tipos-ativo", tipo, "inativar", "x")).JsonAsync())
            .AssertError("VALIDATION_ERROR", "Transição de situação não permitida para o tipo de ativo.");
        (await (await SituacaoAsync(client, "fabricantes", fabricante, "reativar", "x")).JsonAsync())
            .AssertError("VALIDATION_ERROR", "Transição de situação não permitida para o fabricante.");
    }

    [Theory]
    [InlineData("fabricantes")]
    [InlineData("tecnologias")]
    [InlineData("tipos-ativo")]
    [InlineData("modelos-ativo")]
    public async Task CA3_a_rota_de_exclusao_nao_existe_mais(string recurso)
    {
        var client = Admin();
        var id = recurso == "modelos-ativo"
            ? await CreateAsync(client, recurso, await ModeloCompletoAsync(client))
            : await CreateAsync(client, recurso, new { nome = "Registro" });

        var response = await client.DeleteAsync($"/api/v1/cadastros/{recurso}/{id}", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        (await response.JsonAsync()).AssertError("ROUTE_NOT_FOUND", "Rota não encontrada.");
    }

    [Fact]
    public async Task CA4_sem_a_acao_excluir_em_tecnologias_a_inativacao_e_negada_e_registrada()
    {
        await factory.GrantAsync("Operador", true, true, true, false, "tecnologias");
        var id = await CreateAsync(Admin(), "tecnologias", new { nome = "Laser" });

        var response = await SituacaoAsync(factory.ClientFor(_seed.Ana, "ana", _seed.Bu1), "tecnologias", id, "inativar", "Fora de linha");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True(await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == "acesso_negado_operacional" && a.ActorUserId == _seed.Ana, Ct)));
        Assert.Equal("ATIVO", await factory.WithDbAsync(db => db.Tecnologias.Where(t => t.Id == id).Select(t => t.Status).SingleAsync(Ct)));
    }

    [Fact]
    public async Task Historico_do_fabricante_com_inclusao_alteracao_inativacao_e_reativacao()
    {
        var client = Admin();
        var id = await CreateAsync(client, "fabricantes", new { nome = "Dell" });
        await client.PatchAsync($"/api/v1/cadastros/fabricantes/{id}", Http.Body("""{"nome":"Dell Inc"}"""), Ct);
        await SituacaoAsync(client, "fabricantes", id, "inativar", "Fora de linha");
        await SituacaoAsync(client, "fabricantes", id, "reativar", "Voltou ao catálogo");

        var history = (await (await client.GetAsync($"/api/v1/cadastros/fabricantes/{id}/alteracoes", Ct)).JsonAsync()).AssertSuccess("Success");

        Assert.Equal(["reativacao_fabricantes", "inativacao_fabricantes", "edicao_fabricantes", "criacao_fabricantes"],
            history.EnumerateArray().Select(e => e.GetProperty("action").GetString()));
        Assert.Equal(["update", "update", "update", "create"], history.EnumerateArray().Select(e => e.GetProperty("type").GetString()));
        Assert.Equal("Usuário admin", history[0].GetProperty("actor").GetProperty("name").GetString());
        var reativacao = history[0].GetProperty("changes").EnumerateArray().ToDictionary(c => c.GetProperty("field").GetString()!);
        Assert.Equal(("INATIVO", "ATIVO"), (reativacao["status"].GetProperty("oldValue").GetString(), reativacao["status"].GetProperty("newValue").GetString()));
        Assert.Equal("Voltou ao catálogo", reativacao["justificativa"].GetProperty("newValue").GetString());
        var edicao = history[2].GetProperty("changes")[0];
        Assert.Equal(("nome", "Dell", "Dell Inc"), (edicao.GetProperty("field").GetString(), edicao.GetProperty("oldValue").GetString(), edicao.GetProperty("newValue").GetString()));
    }

    [Fact]
    public async Task Id_invalido_e_registro_de_outra_empresa()
    {
        var client = Admin();
        var id = await CreateAsync(client, "tecnologias", new { nome = "Rede" });
        var outraEmpresa = await CreateAsync(Admin(_seed.Bu2), "tecnologias", new { nome = "Rede" });

        foreach (var invalid in new[] { "abc", "0", "-3" })
        {
            var response = await client.GetAsync($"/api/v1/cadastros/tecnologias/{invalid}", Ct);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Empty((await response.JsonAsync()).AssertError("VALIDATION_ERROR", "ID inválido.").GetProperty("details").EnumerateArray());
        }
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/cadastros/tecnologias/{id}xyz", Ct)).StatusCode); // parseInt

        var other = await SituacaoAsync(client, "tecnologias", outraEmpresa, "inativar", "x");
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
    }

    [Fact]
    public async Task Exige_a_permissao_do_proprio_modulo()
    {
        var response = await factory.ClientFor(_seed.Ana, "ana", _seed.Bu1).GetAsync("/api/v1/cadastros/fabricantes", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // ── CAT-02: Modelo ───────────────────────────────────────────────────────────────────────────────────────────────

    private async Task<(int Fabricante, int Tecnologia, int Tipo)> RelacoesAsync(HttpClient client) =>
        (await CreateAsync(client, "fabricantes", new { nome = "Dell", codigo_terceiros = "DL" }),
         await CreateAsync(client, "tecnologias", new { nome = "Notebook" }),
         await CreateAsync(client, "tipos-ativo", new { nome = "Computador", codigo_terceiros = "COMP" }));

    private static object Modelo(int fabricante, int tecnologia, int tipo, string nome, string partNumber, string codigoProduto, string? descricao = null) =>
        new { fabricante_id = fabricante, tecnologia_id = tecnologia, tipo_ativo_id = tipo, nome, part_number = partNumber, codigo_produto = codigoProduto, descricao };

    private async Task<object> ModeloCompletoAsync(HttpClient client)
    {
        var (f, t, ta) = await RelacoesAsync(client);
        return Modelo(f, t, ta, "Latitude", "PN-1", "PRD-1");
    }

    /// <summary>Modelo dos dados atuais (de antes da CAT-05), gravado direto no banco.</summary>
    private async Task<int> ModeloLegadoAsync(int fabricante, int? tecnologia, int tipo, string nome, string? partNumber, string? codigo) =>
        await SeedAsync(new ModeloAtivo
        {
            BusinessUnitId = _seed.Bu1, FabricanteId = fabricante, TecnologiaId = tecnologia, TipoAtivoId = tipo, Nome = nome, PartNumber = partNumber,
            CodigoTerceiros = codigo,
        });

    [Fact]
    public async Task Modelo_inclusao_com_relacoes_detalhe_trilha_e_evento()
    {
        var client = Admin();
        var (fabricante, tecnologia, tipo) = await RelacoesAsync(client);

        var created = await client.PostAsync("/api/v1/cadastros/modelos-ativo", Http.Body(
            $$"""{"fabricante_id":"{{fabricante}}","tecnologia_id":{{tecnologia}},"tipo_ativo_id":{{tipo}},"nome":" Latitude 5520 ","part_number":" PN-1 ","codigo_produto":" PRD-1 ","descricao":" Notebook corporativo "}"""), Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.JsonAsync()).AssertSuccess("Modelo de ativo criado com sucesso.").GetProperty("id").GetInt32();

        var modelo = (await (await client.GetAsync($"/api/v1/cadastros/modelos-ativo/{id}", Ct)).JsonAsync()).AssertSuccess("Modelo de ativo carregado.");
        Assert.Equal(["id", "business_unit_id", "fabricante_id", "fabricante_nome", "fabricante_codigo_terceiros", "fabricante_status", "tecnologia_id",
            "tecnologia_nome", "tecnologia_codigo_terceiros", "tecnologia_status", "tipo_ativo_id", "tipo_ativo_nome", "tipo_ativo_codigo_terceiros",
            "tipo_ativo_status", "nome", "part_number", "codigo_produto", "descricao", "status", "created_at", "updated_at", "em_uso", "travas"], modelo.Keys());
        Assert.Equal(("Dell", "DL", "ATIVO"), (modelo.GetProperty("fabricante_nome").GetString(), modelo.GetProperty("fabricante_codigo_terceiros").GetString(),
            modelo.GetProperty("fabricante_status").GetString()));
        Assert.Equal(("Latitude 5520", "PN-1", "PRD-1", "Notebook corporativo"), (modelo.GetProperty("nome").GetString(),
            modelo.GetProperty("part_number").GetString(), modelo.GetProperty("codigo_produto").GetString(), modelo.GetProperty("descricao").GetString()));
        Assert.False(modelo.GetProperty("em_uso").GetBoolean());
        Assert.Equal("""{"part_number":"O Part Number não pode ser alterado.","codigo_produto":null,"relacoes":null}""",
            modelo.GetProperty("travas").GetRawText());

        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "criacao_modelos_ativo", Ct));
        Assert.Equal($$"""{"business_unit_id":{{_seed.Bu1}},"fabricante_id":{{fabricante}},"tecnologia_id":{{tecnologia}},"tipo_ativo_id":{{tipo}},"nome":"Latitude 5520","part_number":"PN-1","codigo_produto":"PRD-1","descricao":"Notebook corporativo","status":"ATIVO"}""",
            audit.NewValues);

        var evento = await factory.WithDbAsync(db => db.DomainEvents.SingleAsync(Ct));
        Assert.Equal("modelo_ativo.criado", evento.EventType);
        var data = JsonNode.Parse(evento.PayloadJson)!["data"]!.AsObject();
        Assert.Equal(("Computador", "PRD-1"), (data["tipoAtivoNome"]!.GetValue<string>(), data["modeloAtivoCodigoTerceiros"]!.GetValue<string>()));
    }

    [Fact]
    public async Task CA2_obrigatorios_todos_de_uma_vez_com_as_mensagens_da_historia()
    {
        var vazio = await Admin().PostAsync("/api/v1/cadastros/modelos-ativo", Http.Body("""{"nome":"","codigo_produto":"  "}"""), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, vazio.StatusCode);
        var details = (await vazio.JsonAsync()).AssertError("VALIDATION_ERROR", "O campo Fabricante é obrigatório.").GetProperty("details");
        Assert.Equal(
            [("fabricante_id", "O campo Fabricante é obrigatório."), ("tecnologia_id", "O campo Tecnologia de Equipamento é obrigatório."),
             ("tipo_ativo_id", "O campo Tipo de Ativo é obrigatório."), ("nome", "O campo Nome é obrigatório."),
             ("part_number", "O campo Part Number é obrigatório."), ("codigo_produto", "O campo Código do Produto é obrigatório.")],
            details.EnumerateArray().Select(d => (d.GetProperty("field").GetString()!, d.GetProperty("message").GetString()!)));

        var client = Admin();
        var (f, t, ta) = await RelacoesAsync(client);
        var tamanhos = await client.PostJsonAsync("/api/v1/cadastros/modelos-ativo", new
        {
            fabricante_id = f, tecnologia_id = t, tipo_ativo_id = ta, nome = new string('N', 121), part_number = new string('P', 61),
            codigo_produto = new string('C', 41), descricao = new string('D', 501),
        });
        Assert.Equal(["nome", "part_number", "codigo_produto", "descricao"],
            (await tamanhos.JsonAsync()).GetProperty("error").GetProperty("details").EnumerateArray().Select(d => d.GetProperty("field").GetString()));
    }

    [Fact]
    public async Task Modelo_relacoes_inativas_ou_de_outra_empresa_recusadas_no_campo()
    {
        var client = Admin();
        var (fabricante, tecnologia, tipo) = await RelacoesAsync(client);
        var inativo = await CreateAsync(client, "fabricantes", new { nome = "Antigo" });
        await SituacaoAsync(client, "fabricantes", inativo, "inativar", "x");
        var outraEmpresa = await CreateAsync(Admin(_seed.Bu2), "tipos-ativo", new { nome = "Outro" });

        var response = await client.PostJsonAsync("/api/v1/cadastros/modelos-ativo", Modelo(inativo, 9999, outraEmpresa, "M", "PN-1", "PRD-1"));

        Assert.Equal(
            [("fabricante_id", "Fabricante não encontrado, inativo ou de outra empresa."), ("tecnologia_id", "Tecnologia não encontrada, inativa ou de outra empresa."),
             ("tipo_ativo_id", "Tipo de ativo não encontrado, inativo ou de outra empresa.")],
            (await response.JsonAsync()).GetProperty("error").GetProperty("details").EnumerateArray()
                .Select(d => (d.GetProperty("field").GetString()!, d.GetProperty("message").GetString()!)));
        Assert.Equal(HttpStatusCode.Created, (await client.PostJsonAsync("/api/v1/cadastros/modelos-ativo",
            Modelo(fabricante, tecnologia, tipo, "M", "PN-1", "PRD-1"))).StatusCode);
    }

    [Fact]
    public async Task CA1_part_number_e_codigo_do_produto_unicos_na_empresa_e_o_nome_pode_repetir()
    {
        var client = Admin();
        var (f, t, ta) = await RelacoesAsync(client);
        var inativo = await CreateAsync(client, "modelos-ativo", Modelo(f, t, ta, "Roteador", "PN-001", "PRD-01"));
        await SituacaoAsync(client, "modelos-ativo", inativo, "inativar", "Fora de linha");

        var pn = await client.PostJsonAsync("/api/v1/cadastros/modelos-ativo", Modelo(f, t, ta, "Outro", " pn-001", "PRD-02"));
        Assert.Equal(HttpStatusCode.BadRequest, pn.StatusCode);
        var erroPn = (await pn.JsonAsync()).AssertError("VALIDATION_ERROR", "Já existe modelo com este Part Number na empresa.");
        Assert.Equal("part_number", erroPn.GetProperty("details")[0].GetProperty("field").GetString());

        await CreateAsync(client, "modelos-ativo", Modelo(f, t, ta, "Switch", "PN-100", "PRD-10"));
        var codigo = await client.PostJsonAsync("/api/v1/cadastros/modelos-ativo", Modelo(f, t, ta, "Switch 2", "PN-101", "prd-10 "));
        var erroCodigo = (await codigo.JsonAsync()).AssertError("VALIDATION_ERROR", "Já existe modelo com este Código do Produto na empresa.");
        Assert.Equal("codigo_produto", erroCodigo.GetProperty("details")[0].GetProperty("field").GetString());

        // O mesmo nome com outro Part Number é aceito; o mesmo Part Number em outra empresa (outro produto) também.
        Assert.Equal(HttpStatusCode.Created, (await client.PostJsonAsync("/api/v1/cadastros/modelos-ativo", Modelo(f, t, ta, "Switch", "PN-102", "PRD-11"))).StatusCode);
        var outra = Admin(_seed.Bu2);
        var (f2, t2, ta2) = await RelacoesAsync(outra);
        Assert.Equal(HttpStatusCode.Created, (await outra.PostJsonAsync("/api/v1/cadastros/modelos-ativo", Modelo(f2, t2, ta2, "Impressora", "PN-001", "PRD-01"))).StatusCode);
    }

    [Fact]
    public async Task CA3_part_number_imutavel_e_recebido_uma_unica_vez_quando_falta()
    {
        var client = Admin();
        var (f, t, ta) = await RelacoesAsync(client);
        var gravado = await CreateAsync(client, "modelos-ativo", Modelo(f, t, ta, "M1", "PN-001", "PRD-01"));

        var troca = await client.PatchAsync($"/api/v1/cadastros/modelos-ativo/{gravado}", Http.Body("""{"part_number":"PN-999"}"""), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, troca.StatusCode);
        var erro = (await troca.JsonAsync()).AssertError("VALIDATION_ERROR", "O Part Number não pode ser alterado.");
        Assert.Equal("part_number", erro.GetProperty("details")[0].GetProperty("field").GetString());

        var semPn = await ModeloLegadoAsync(f, t, ta, "Legado", null, "PRD-02");
        (await (await client.PatchAsync($"/api/v1/cadastros/modelos-ativo/{semPn}", Http.Body("""{"part_number":"PN-002"}"""), Ct)).JsonAsync())
            .AssertSuccess("Modelo de ativo atualizado com sucesso.");
        var depois = await client.PatchAsync($"/api/v1/cadastros/modelos-ativo/{semPn}", Http.Body("""{"part_number":"PN-003"}"""), Ct);
        (await depois.JsonAsync()).AssertError("VALIDATION_ERROR", "O Part Number não pode ser alterado.");
        Assert.Equal("PN-002", await factory.WithDbAsync(db => db.ModelosAtivo.Where(m => m.Id == semPn).Select(m => m.PartNumber).SingleAsync(Ct)));
    }

    [Fact]
    public async Task CA3_part_number_repetido_listado_no_relatorio_e_corrigido_antes_da_conversao_com_o_historico()
    {
        var client = Admin();
        var (f, t, ta) = await RelacoesAsync(client);
        var primeiro = await ModeloLegadoAsync(f, t, ta, "A", "PN-REP", "PRD-A");
        var segundo = await ModeloLegadoAsync(f, t, ta, "B", "pn-rep", "PRD-B");

        // Dois modelos atuais com o mesmo Part Number: alterar a Descrição de um deles é gravado.
        (await (await client.PatchAsync($"/api/v1/cadastros/modelos-ativo/{primeiro}", Http.Body("""{"descricao":"Nova descrição","part_number":"PN-REP"}"""), Ct))
            .JsonAsync()).AssertSuccess("Modelo de ativo atualizado com sucesso.");

        var detalhe = (await (await client.GetAsync($"/api/v1/cadastros/modelos-ativo/{segundo}", Ct)).JsonAsync()).GetProperty("data");
        Assert.Equal(JsonValueKind.Null, detalhe.GetProperty("travas").GetProperty("part_number").ValueKind); // listado: pode corrigir
        (await (await client.PatchAsync($"/api/v1/cadastros/modelos-ativo/{segundo}", Http.Body("""{"part_number":"PN-B"}"""), Ct)).JsonAsync())
            .AssertSuccess("Modelo de ativo atualizado com sucesso.");

        var history = (await (await client.GetAsync($"/api/v1/cadastros/modelos-ativo/{segundo}/alteracoes", Ct)).JsonAsync()).GetProperty("data");
        var change = history[0].GetProperty("changes")[0];
        Assert.Equal(("part_number", "pn-rep", "PN-B"),
            (change.GetProperty("field").GetString(), change.GetProperty("oldValue").GetString(), change.GetProperty("newValue").GetString()));
        // Fora do relatório agora: não muda mais.
        (await (await client.PatchAsync($"/api/v1/cadastros/modelos-ativo/{segundo}", Http.Body("""{"part_number":"PN-C"}"""), Ct)).JsonAsync())
            .AssertError("VALIDATION_ERROR", "O Part Number não pode ser alterado.");
    }

    [Fact]
    public async Task CA3_modelo_em_uso_trava_fabricante_tecnologia_tipo_e_codigo_do_produto()
    {
        var client = Admin();
        var (f, t, ta) = await RelacoesAsync(client);
        var outroTipo = await CreateAsync(client, "tipos-ativo", new { nome = "Servidor" });
        var emUso = await CreateAsync(client, "modelos-ativo", Modelo(f, t, ta, "Em uso", "PN-1", "PRD-1"));
        await AtivoAsync(emUso, AtivoStatus.Baixado);

        var tipo = await client.PatchAsync($"/api/v1/cadastros/modelos-ativo/{emUso}", Http.Body($$"""{"tipo_ativo_id":{{outroTipo}}}"""), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, tipo.StatusCode);
        var erroTipo = (await tipo.JsonAsync()).AssertError("VALIDATION_ERROR", "O modelo está em uso e não pode trocar Fabricante, Tecnologia nem Tipo de Ativo.");
        Assert.Equal("tipo_ativo_id", erroTipo.GetProperty("details")[0].GetProperty("field").GetString());
        var codigo = await client.PatchAsync($"/api/v1/cadastros/modelos-ativo/{emUso}", Http.Body("""{"codigo_produto":"PRD-9"}"""), Ct);
        (await codigo.JsonAsync()).AssertError("VALIDATION_ERROR", "O modelo está em uso e não pode trocar o Código do Produto.");
        var detalhe = (await (await client.GetAsync($"/api/v1/cadastros/modelos-ativo/{emUso}", Ct)).JsonAsync()).GetProperty("data");
        Assert.True(detalhe.GetProperty("em_uso").GetBoolean());
        Assert.Equal("O modelo está em uso e não pode trocar o Código do Produto.", detalhe.GetProperty("travas").GetProperty("codigo_produto").GetString());

        // Em uso, com o Tipo de Ativo Inativo: a Descrição muda (o tipo gravado e não alterado é aceito).
        await SituacaoAsync(client, "tipos-ativo", ta, "inativar", "x");
        (await (await client.PutAsync($"/api/v1/cadastros/modelos-ativo/{emUso}", Http.Body(
                $$"""{"fabricante_id":{{f}},"tecnologia_id":{{t}},"tipo_ativo_id":{{ta}},"nome":"Em uso","part_number":"PN-1","codigo_produto":"PRD-1","descricao":"Atualizada"}"""), Ct))
            .JsonAsync()).AssertSuccess("Modelo de ativo atualizado com sucesso.");

        // Sem Ativo: troca o Fabricante e o Código do Produto (no histórico); Fabricante Inativo é recusado.
        var livre = await CreateAsync(client, "modelos-ativo", Modelo(f, t, outroTipo, "Livre", "PN-2", "PRD-2"));
        var outroFabricante = await CreateAsync(client, "fabricantes", new { nome = "HP" });
        (await (await client.PatchAsync($"/api/v1/cadastros/modelos-ativo/{livre}", Http.Body($$"""{"fabricante_id":{{outroFabricante}},"codigo_produto":"PRD-3"}"""), Ct))
            .JsonAsync()).AssertSuccess("Modelo de ativo atualizado com sucesso.");
        var audit = await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == "edicao_modelos_ativo" && a.RecordId == livre).SingleAsync(Ct));
        Assert.Equal($$"""{"fabricante_id":{{f}},"codigo_produto":"PRD-2"}""", audit.OldValues);
        Assert.Equal($$"""{"fabricante_id":{{outroFabricante}},"codigo_produto":"PRD-3"}""", audit.NewValues);
        var fabricanteInativo = await CreateAsync(client, "fabricantes", new { nome = "Antigo" });
        await SituacaoAsync(client, "fabricantes", fabricanteInativo, "inativar", "x");
        (await (await client.PatchAsync($"/api/v1/cadastros/modelos-ativo/{livre}", Http.Body($$"""{"fabricante_id":{{fabricanteInativo}}}"""), Ct)).JsonAsync())
            .AssertError("VALIDATION_ERROR", "Fabricante não encontrado, inativo ou de outra empresa.");
    }

    [Fact]
    public async Task CA3_codigo_do_produto_listado_no_relatorio_corrigido_no_modelo_em_uso_ate_a_conversao()
    {
        var client = Admin();
        var (f, t, ta) = await RelacoesAsync(client);
        var semCodigo = await ModeloLegadoAsync(f, t, ta, "Sem código", "PN-11", null);
        await AtivoAsync(semCodigo);
        var repetidoA = await ModeloLegadoAsync(f, t, ta, "Repetido A", "PN-12", "PRD-10");
        var repetidoB = await ModeloLegadoAsync(f, t, ta, "Repetido B", "PN-13", "PRD-10");
        await AtivoAsync(repetidoB);

        (await (await client.PatchAsync($"/api/v1/cadastros/modelos-ativo/{semCodigo}", Http.Body("""{"codigo_produto":"PRD-11"}"""), Ct)).JsonAsync())
            .AssertSuccess("Modelo de ativo atualizado com sucesso.");
        (await (await client.PatchAsync($"/api/v1/cadastros/modelos-ativo/{repetidoB}", Http.Body("""{"codigo_produto":"PRD-12"}"""), Ct)).JsonAsync())
            .AssertSuccess("Modelo de ativo atualizado com sucesso.");
        var audit = await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == "edicao_modelos_ativo").OrderBy(a => a.Id).ToListAsync(Ct));
        Assert.Equal(("""{"codigo_produto":null}""", """{"codigo_produto":"PRD-11"}"""), (audit[0].OldValues, audit[0].NewValues));
        Assert.Equal(("""{"codigo_produto":"PRD-10"}""", """{"codigo_produto":"PRD-12"}"""), (audit[1].OldValues, audit[1].NewValues));
        Assert.Equal(repetidoA, (await factory.WithDbAsync(db => db.ModelosAtivo.SingleAsync(m => m.CodigoTerceiros == "PRD-10", Ct))).Id);

        // Depois da conversão (marca gravada — dado preparado no teste), vale a trava do Modelo em uso.
        await factory.WithDbAsync(async db =>
        {
            db.SystemConfigs.Add(new SystemConfig { ConfigKey = "CATALOGO_CONVERSAO_CAT05", ConfigValue = "2026-12-01T10:00:00" });
            return await db.SaveChangesAsync(Ct);
        });
        var depois = await client.PatchAsync($"/api/v1/cadastros/modelos-ativo/{repetidoB}", Http.Body("""{"codigo_produto":"PRD-13"}"""), Ct);
        (await depois.JsonAsync()).AssertError("VALIDATION_ERROR", "O modelo está em uso e não pode trocar o Código do Produto.");
    }

    [Fact]
    public async Task CA4_situacao_do_modelo_e_o_inativo_sai_das_opcoes_do_ativo()
    {
        await factory.GrantAsync("Administrador", false, true, false, false, "ativos");
        var client = Admin();
        var (f, t, ta) = await RelacoesAsync(client);
        var modelo = await CreateAsync(client, "modelos-ativo", Modelo(f, t, ta, "Roteador", "PN-1", "PRD-1"));

        var inativado = (await (await SituacaoAsync(client, "modelos-ativo", modelo, "inativar", "Fora de linha")).JsonAsync())
            .AssertSuccess("Modelo de ativo inativado com sucesso.");
        Assert.Equal("INATIVO", inativado.GetProperty("status").GetString());
        Assert.Empty((await (await client.GetAsync("/api/v1/lookups/modelos-ativo", Ct)).JsonAsync()).GetProperty("data").EnumerateArray());

        var deNovo = await SituacaoAsync(client, "modelos-ativo", modelo, "inativar", "x");
        Assert.Equal(HttpStatusCode.BadRequest, deNovo.StatusCode);
        (await deNovo.JsonAsync()).AssertError("VALIDATION_ERROR", "Transição de situação não permitida para o modelo.");
        (await (await SituacaoAsync(client, "modelos-ativo", modelo, "reativar", null)).JsonAsync())
            .AssertError("VALIDATION_ERROR", "Informe a justificativa.");
        (await (await SituacaoAsync(client, "modelos-ativo", modelo, "reativar", "Voltou")).JsonAsync()).AssertSuccess("Modelo de ativo reativado com sucesso.");
        Assert.Single((await (await client.GetAsync("/api/v1/lookups/modelos-ativo", Ct)).JsonAsync()).GetProperty("data").EnumerateArray());
    }

    [Fact]
    public async Task Modelo_alteracao_gera_os_tres_eventos_e_a_trilha_anterior_e_novo()
    {
        var client = Admin();
        var (fabricante, tecnologia, tipo) = await RelacoesAsync(client);
        var id = await ModeloLegadoAsync(fabricante, null, tipo, "M1", null, null);

        var response = await client.PutAsync($"/api/v1/cadastros/modelos-ativo/{id}", Http.Body(
            $$"""{"tecnologia_id":{{tecnologia}},"nome":"M1","part_number":"PN-2","codigo_produto":"EXT","descricao":"  Nova  "}"""), Ct);
        (await response.JsonAsync()).AssertSuccess("Modelo de ativo atualizado com sucesso.");

        var events = await factory.WithDbAsync(db => db.DomainEvents.OrderBy(e => e.Id).ToListAsync(Ct));
        Assert.Equal(["modelo_ativo.part_number_alterado", "modelo_ativo.codigo_terceiros_alterado", "modelo_ativo.alterado"],
            events.Select(e => e.EventType));
        var partNumber = JsonNode.Parse(events[0].PayloadJson)!["data"]!;
        Assert.Null(partNumber["partNumberAnterior"]);
        Assert.Equal("PN-2", partNumber["partNumberNovo"]!.GetValue<string>());
        var generic = JsonNode.Parse(events[2].PayloadJson)!["data"]!;
        Assert.Equal($$"""{"tecnologia_id":{{tecnologia}},"descricao":"Nova"}""", generic["alteracoes"]!.ToJsonString());
        Assert.Equal(["tecnologia_id", "descricao"], generic["changes"]!.AsArray().Select(c => c!["field"]!.GetValue<string>())); // nome igual: fora

        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "edicao_modelos_ativo", Ct));
        Assert.Equal("""{"tecnologia_id":null,"part_number":null,"codigo_produto":null,"descricao":null}""", audit.OldValues);
        Assert.Equal($$"""{"tecnologia_id":{{tecnologia}},"part_number":"PN-2","codigo_produto":"EXT","descricao":"Nova"}""", audit.NewValues);
    }

    [Fact]
    public async Task Modelo_listagem_com_filtros_busca_e_ordem_pelo_codigo_do_produto()
    {
        var client = Admin();
        var (fabricante, tecnologia, tipo) = await RelacoesAsync(client);
        var outro = await CreateAsync(client, "fabricantes", new { nome = "Acer" });
        await CreateAsync(client, "modelos-ativo", Modelo(fabricante, tecnologia, tipo, "Zeta", "PN-Z", "PRD-2"));
        await CreateAsync(client, "modelos-ativo", Modelo(outro, tecnologia, tipo, "Alfa", "X-9", "PRD-1"));

        var page = (await (await client.GetAsync($"/api/v1/cadastros/modelos-ativo?fabricante_id={fabricante}", Ct)).JsonAsync())
            .AssertSuccess("Modelos de ativo listados com sucesso.");
        Assert.Equal(["Zeta"], page.GetProperty("data").EnumerateArray().Select(m => m.GetProperty("nome").GetString()));
        Assert.Contains("codigo_produto", page.GetProperty("data")[0].Keys());

        var search = await client.GetAsync("/api/v1/cadastros/modelos-ativo?search=acer", Ct); // busca também no nome do fabricante
        Assert.Equal(["Alfa"], (await search.JsonAsync()).GetProperty("data").GetProperty("data").EnumerateArray().Select(m => m.GetProperty("nome").GetString()));
        var porCodigo = await client.GetAsync("/api/v1/cadastros/modelos-ativo?sort=codigo_produto", Ct);
        Assert.Equal(["Alfa", "Zeta"], (await porCodigo.JsonAsync()).GetProperty("data").GetProperty("data").EnumerateArray().Select(m => m.GetProperty("nome").GetString()));
    }

    [Fact]
    public async Task Modelo_busca_unica_tambem_na_descricao_e_nos_nomes_da_tecnologia_e_do_tipo()
    {
        var client = Admin();
        var (fabricante, tecnologia, tipo) = await RelacoesAsync(client); // Dell, Notebook, Computador
        var wifi = await CreateAsync(client, "tecnologias", new { nome = "Wi-Fi" });
        var impressora = await CreateAsync(client, "tipos-ativo", new { nome = "Impressora", codigo_terceiros = "IMP" });
        await CreateAsync(client, "modelos-ativo", Modelo(fabricante, tecnologia, tipo, "Zeta", "PN-Z", "PRD-2", "Linha corporativa"));
        await CreateAsync(client, "modelos-ativo", Modelo(fabricante, wifi, impressora, "Alfa", "X-9", "PRD-1"));

        async Task<List<string?>> Buscar(string termo) =>
            (await (await client.GetAsync($"/api/v1/cadastros/modelos-ativo?search={Uri.EscapeDataString(termo)}", Ct)).JsonAsync())
            .GetProperty("data").GetProperty("data").EnumerateArray().Select(m => m.GetProperty("nome").GetString()).ToList();

        Assert.Equal(["Zeta"], await Buscar("CORPORATIVA")); // descrição
        Assert.Equal(["Zeta"], await Buscar("notebook"));    // nome da tecnologia
        Assert.Equal(["Alfa"], await Buscar("wi-fi"));
        Assert.Equal(["Zeta"], await Buscar("computador"));  // nome do tipo de ativo
        Assert.Equal(["Alfa"], await Buscar("impress"));
        Assert.Equal(["Alfa", "Zeta"], await Buscar("dell")); // fabricante, como antes
        Assert.Empty(await Buscar("nada-casa"));
    }

    [Fact]
    public async Task Modelo_historico_de_alteracoes_com_o_nome_do_fabricante()
    {
        var client = Admin();
        var (fabricante, tecnologia, tipo) = await RelacoesAsync(client);
        var acer = await CreateAsync(client, "fabricantes", new { nome = "Acer" });
        var id = await CreateAsync(client, "modelos-ativo", Modelo(fabricante, tecnologia, tipo, "M", "PN-1", "PRD-1"));
        await client.PatchAsync($"/api/v1/cadastros/modelos-ativo/{id}", Http.Body($$"""{"fabricante_id":{{acer}}}"""), Ct);

        var history = (await (await client.GetAsync($"/api/v1/cadastros/modelos-ativo/{id}/alteracoes", Ct)).JsonAsync()).AssertSuccess("Success");

        Assert.Equal(["update", "create"], history.EnumerateArray().Select(e => e.GetProperty("type").GetString()));
        var change = history[0].GetProperty("changes")[0];
        Assert.Equal(("fabricante_id", "Dell", "Acer"),
            (change.GetProperty("field").GetString(), change.GetProperty("oldValue").GetString(), change.GetProperty("newValue").GetString()));
    }
}
