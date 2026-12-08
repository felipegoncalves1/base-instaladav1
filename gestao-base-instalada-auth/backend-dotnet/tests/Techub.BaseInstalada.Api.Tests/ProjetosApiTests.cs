using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Configuracoes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B03 (Épico 2) — /api/v1/projetos pelos critérios de aceite da PRJ-01 (cadastro), PRJ-02 (edição e trava do código), PRJ-03 (situação),
/// PRJ-04 (exclusão lógica) e PRJ-05 (consulta, detalhe e abrangência), mais a exportação, o histórico e o lookup.
/// </summary>
public sealed class ProjetosApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _seed = null!;
    private int _cliente1, _cliente2, _cliente3, _clienteInativo;

    public async ValueTask InitializeAsync()
    {
        _seed = await factory.ResetAsync();
        await factory.GrantAdminAsync("projetos", "contratos", "clientes", "vinculos_clientes");
        (_cliente1, _cliente2, _cliente3, _clienteInativo) = await factory.WithDbAsync(async db =>
        {
            var c1 = Cliente.Create(_seed.Bu1, "Alfa Ltda", null, "11222333000181", "Rua A", "000123/01", null);
            var c2 = Cliente.Create(_seed.Bu1, "Beta SA", "Beta", "11222333000181", "Rua B", null, null);
            var c3 = Cliente.Create(_seed.Bu1, "Gama ME", null, "11222333000181", "Rua G", null, null);
            var inativo = Cliente.Create(_seed.Bu1, "Inativo", null, "11222333000181", "Rua I", null, "INATIVO");
            db.Clientes.AddRange(c1, c2, c3, inativo);
            await db.SaveChangesAsync();
            return (c1.Id, c2.Id, c3.Id, inativo.Id);
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin(int? bu = null) => factory.ClientFor(_seed.Admin, "admin", bu ?? _seed.Bu1);

    private const string Inicio = ""","data_inicio":"2026-06-01" """;

    private async Task<int> CreateAsync(HttpClient client, string codigo, string nome, string extra = Inicio)
    {
        var response = await client.PostAsync("/api/v1/projetos", Http.Body($$"""{"codigo_projeto":"{{codigo}}","nome_projeto":"{{nome}}"{{extra}}}"""), Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.JsonAsync()).GetProperty("data").GetProperty("id").GetInt32();
    }

    /// <summary>Projeto gravado direto no banco (dado preparado no teste).</summary>
    private Task<int> ProjetoAsync(string codigo, string nome, string status = ProjetoStatus.Ativo, DateTime? inicio = null, DateTime? fim = null,
        DateTime? excluidoEm = null, int? bu = null, string origem = ProjetoOrigem.Interno, string? segmento = null, bool semInicio = false) =>
        factory.WithDbAsync(async db =>
        {
            var projeto = new Projeto
            {
                BusinessUnitId = bu ?? _seed.Bu1, CodigoProjeto = codigo, NomeProjeto = nome, Status = status, Origem = origem, Segmento = segmento,
                DataInicio = semInicio ? null : inicio ?? new DateTime(2026, 6, 1), DataFim = fim, DeletedAt = excluidoEm,
            };
            db.Projetos.Add(projeto);
            await db.SaveChangesAsync(Ct);
            return projeto.Id;
        });

    private Task<int> ContratoAsync(int projetoId, string numero, string status = ContratoStatus.Ativo, DateTime? excluidoEm = null) =>
        factory.WithDbAsync(async db =>
        {
            var contrato = new Contrato { BusinessUnitId = _seed.Bu1, ProjetoId = projetoId, NumeroContrato = numero, Status = status, DeletedAt = excluidoEm };
            db.Contratos.Add(contrato);
            await db.SaveChangesAsync(Ct);
            return contrato.Id;
        });

    private Task<int> CicloAsync(int projetoId, string codigo, string status, string situacao = CicloSituacao.Ativo) =>
        factory.WithDbAsync(async db =>
        {
            var ciclo = new BaseInstaladaCiclo
            {
                BusinessUnitId = _seed.Bu1, CicloCodigo = codigo, AtivoId = 1, ProjetoId = projetoId, Status = status, Situacao = situacao,
                DataInicio = new DateTime(2026, 6, 1),
            };
            db.BaseInstaladaCiclos.Add(ciclo);
            await db.SaveChangesAsync(Ct);
            return ciclo.Id;
        });

    /// <summary>Vínculo de Cliente (CLI-04) da loja com o Projeto — desde a CLI-07 (bloco B08), no lugar da ligação antigo cliente × projeto.</summary>
    private Task<int> VinculoAsync(int projetoId, int clienteId, bool ativo = true, DateTime? inicio = null) =>
        factory.WithDbAsync(async db =>
        {
            var vinculo = VinculoCliente.Create(_seed.Bu1, clienteId, projetoId, null, inicio ?? new DateTime(2026, 1, 1), ativo ? null : new DateTime(2026, 5, 1));
            if (!ativo) vinculo.Status = VinculoClienteStatus.Encerrado;
            db.VinculosClientes.Add(vinculo);
            await db.SaveChangesAsync(Ct);
            return vinculo.Id;
        });

    private Task<Projeto> LerAsync(int id) => factory.WithDbAsync(db => db.Projetos.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == id, Ct));

    private async Task<JsonElement> DetalheAsync(int id, HttpClient? client = null) =>
        (await (await (client ?? Admin()).GetAsync($"/api/v1/projetos/{id}", Ct)).JsonAsync()).AssertSuccess("Projeto carregado.");

    private Task<HttpResponseMessage> SituacaoAsync(int id, string acao, string? justificativa, HttpClient? client = null) =>
        (client ?? Admin()).PostJsonAsync($"/api/v1/projetos/{id}/{acao}", new { justificativa });

    private Task<HttpResponseMessage> EditarAsync(int id, object body, HttpClient? client = null) =>
        (client ?? Admin()).PutAsync($"/api/v1/projetos/{id}", Http.Body(JsonSerializer.Serialize(body)), Ct);

    private Task<List<string>> EventTypesAsync() => factory.WithDbAsync(db => db.DomainEvents.OrderBy(e => e.Id).Select(e => e.EventType).ToListAsync(Ct));

    private static string[] Campos(JsonElement error) =>
        error.GetProperty("details").EnumerateArray().Select(d => d.GetProperty("field").GetString()!).ToArray();

    // ══ PRJ-01 — Cadastro ════════════════════════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task PRJ01_cadastro_grava_o_codigo_em_maiusculas_Ativo_e_origem_Interno()
    {
        var id = await CreateAsync(Admin(), "prj01", "Projeto Um", ""","descricao":" Implantação ","data_inicio":"2026-06-01","data_fim":"2026-12-31" """);

        var projeto = await DetalheAsync(id);
        Assert.Equal(("PRJ01", "ATIVO", "INTERNO"), (projeto.GetProperty("codigo_projeto").GetString(), projeto.GetProperty("status").GetString(),
            projeto.GetProperty("origem").GetString()));
        Assert.Equal(["id", "business_unit_id", "codigo_projeto", "nome_projeto", "descricao", "segmento", "data_inicio", "data_fim", "status", "origem",
            "created_at", "updated_at", "version", "acoes_situacao", "somente_leitura", "codigo_editavel", "motivo_codigo_bloqueado",
            "pode_excluir", "motivo_exclusao_bloqueada", "relacionamentos", "contratos", "lojas", "lojas_visiveis"], projeto.Keys()); // AJ-PRJ-01: sem clienteIds
        Assert.Equal("Implantação", projeto.GetProperty("descricao").GetString());
        Assert.Equal(_seed.Bu1, projeto.GetProperty("business_unit_id").GetInt32()); // a empresa do contexto
        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "criacao_projeto", Ct));
        Assert.Equal((id, "projetos"), (audit.RecordId!.Value, audit.Entity));
        Assert.Contains("\"codigo_projeto\":\"PRJ01\"", audit.NewValues);
        Assert.Contains("\"origem\":\"INTERNO\"", audit.NewValues);
    }

    [Fact]
    public async Task PRJ01_segmento_vazio_e_aceito_e_o_da_lista_vai_na_forma_da_lista()
    {
        var semSegmento = await CreateAsync(Admin(), "PRJ-S0", "Sem segmento", ""","segmento":"","data_inicio":"2026-06-01" """);
        Assert.Equal(JsonValueKind.Null, (await DetalheAsync(semSegmento)).GetProperty("segmento").ValueKind);

        var corporativo = await CreateAsync(Admin(), "PRJ-S1", "Corporativo", ""","segmento":"corporativo","data_inicio":"2026-06-01" """);
        Assert.Equal("Corporativo", (await LerAsync(corporativo)).Segmento);

        var fora = await Admin().PostAsync("/api/v1/projetos", Http.Body("""{"codigo_projeto":"PRJ-S2","nome_projeto":"Varejo","segmento":"Varejo","data_inicio":"2026-06-01"}"""), Ct);
        Assert.Equal(["segmento"], Campos((await fora.JsonAsync()).AssertError("VALIDATION_ERROR", "O campo Segmento deve ser Corporativo ou Governo.")));
    }

    [Fact]
    public async Task PRJ01_nome_unico_na_empresa_sem_diferenciar_maiusculas()
    {
        await CreateAsync(Admin(), "PRJ-N1", "Projeto Norte");

        var response = await Admin().PostAsync("/api/v1/projetos", Http.Body("""{"codigo_projeto":"PRJ-N2","nome_projeto":"PROJETO NORTE","data_inicio":"2026-06-01"}"""), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["nome_projeto"], Campos((await response.JsonAsync()).AssertError("VALIDATION_ERROR", "Já existe projeto cadastrado com o nome informado.")));
    }

    [Fact]
    public async Task PRJ01_codigo_unico_so_entre_os_nao_excluidos_e_por_empresa()
    {
        await ProjetoAsync("PRJ01", "Excluído", excluidoEm: new DateTime(2026, 5, 1));
        await ProjetoAsync("PRJ01", "Da outra empresa", bu: _seed.Bu2);

        var aceito = await CreateAsync(Admin(), "PRJ01", "Novo PRJ01");
        Assert.True(aceito > 0);

        var repetido = await Admin().PostAsync("/api/v1/projetos", Http.Body("""{"codigo_projeto":"prj01","nome_projeto":"Outro","data_inicio":"2026-06-01"}"""), Ct);
        Assert.Equal(["codigo_projeto"], Campos((await repetido.JsonAsync()).AssertError("VALIDATION_ERROR", "Já existe projeto cadastrado com o código informado.")));
    }

    [Fact]
    public async Task PRJ01_datas_e_tamanhos_todos_os_erros_de_uma_vez()
    {
        var response = await Admin().PostAsync("/api/v1/projetos", Http.Body(
            $$"""{"codigo_projeto":"PRJNORTE001","nome_projeto":"{{new string('n', 256)}}","descricao":"{{new string('d', 1001)}}"}"""), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = (await response.JsonAsync()).AssertError("VALIDATION_ERROR", "O campo Código do Projeto permite no máximo 10 caracteres.");
        Assert.Equal(["codigo_projeto", "nome_projeto", "descricao", "data_inicio"], Campos(error));
        Assert.Equal(["O campo Código do Projeto permite no máximo 10 caracteres.", "O campo Nome do Projeto permite no máximo 255 caracteres.",
                "O campo Descrição permite no máximo 1000 caracteres.", "O campo Data de Início é obrigatório."],
            error.GetProperty("details").EnumerateArray().Select(d => d.GetProperty("message").GetString()));

        var periodo = await Admin().PostAsync("/api/v1/projetos", Http.Body(
            """{"codigo_projeto":"PRJ-D","nome_projeto":"Datas","data_inicio":"2026-03-01","data_fim":"2026-02-28"}"""), Ct);
        Assert.Equal(["data_fim"], Campos((await periodo.JsonAsync()).AssertError("VALIDATION_ERROR", "A data de fim deve ser maior ou igual à data de início.")));

        var obrigatorios = await Admin().PostAsync("/api/v1/projetos", Http.Body("{}"), Ct);
        Assert.Equal(["codigo_projeto", "nome_projeto", "data_inicio"], Campos((await obrigatorios.JsonAsync())
            .AssertError("VALIDATION_ERROR", "O campo Código do Projeto é obrigatório.")));
    }

    [Fact]
    public async Task PRJ01_situacao_e_origem_enviadas_sao_ignoradas()
    {
        var id = await CreateAsync(Admin(), "PRJ-IG", "Ignora", ""","status":"CANCELADO","origem":"INTEGRACAO","data_inicio":"2026-06-01" """);

        var projeto = await LerAsync(id);
        Assert.Equal((ProjetoStatus.Ativo, ProjetoOrigem.Interno), (projeto.Status, projeto.Origem));
    }

    [Fact]
    public async Task PRJ01_sem_a_acao_incluir_o_servidor_nega_e_registra()
    {
        await factory.GrantAsync("Operador", create: false, read: true, update: true, delete: true, "projetos");

        var response = await factory.ClientFor(_seed.Ana, "ana", _seed.Bu1).PostAsync("/api/v1/projetos",
            Http.Body("""{"codigo_projeto":"PRJ-X","nome_projeto":"X","data_inicio":"2026-06-01"}"""), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        (await response.JsonAsync()).AssertError("BAD_REQUEST", "Você não possui permissão para executar esta ação neste módulo.");
        Assert.True(await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == "acesso_negado_operacional" && a.Entity == "projetos"
                                                                          && a.ActorUserId == _seed.Ana, Ct)));
        Assert.False(await factory.WithDbAsync(db => db.Projetos.AnyAsync(p => p.CodigoProjeto == "PRJ-X", Ct)));
    }

    // ══ PRJ-02 — Edição e trava do código ════════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task PRJ02_projeto_Bloqueado_continua_editavel_e_o_historico_guarda_anterior_e_novo()
    {
        var id = await ProjetoAsync("PRJ-B", "Bloqueado", ProjetoStatus.Bloqueado);

        var response = await EditarAsync(id, new { descricao = "Nova descrição", version = 0 });

        Assert.Equal("Nova descrição", (await response.JsonAsync()).AssertSuccess("Projeto atualizado com sucesso.").GetProperty("descricao").GetString());
        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "edicao_projeto", Ct));
        Assert.Equal("""{"descricao":null}""", audit.OldValues);
        Assert.Equal("""{"descricao":"Nova descrição"}""", audit.NewValues);
        Assert.Equal(_seed.Admin, audit.ActorUserId);
        Assert.Equal(["projeto.alterado"], await EventTypesAsync());

        var historico = (await (await Admin().GetAsync($"/api/v1/projetos/{id}/alteracoes", Ct)).JsonAsync()).AssertSuccess("Success");
        var change = historico[0].GetProperty("changes")[0];
        Assert.Equal(("descricao", "Nova descrição"), (change.GetProperty("field").GetString(), change.GetProperty("newValue").GetString()));
    }

    [Fact]
    public async Task PRJ02_nome_repetido_ja_gravado_e_nao_alterado_e_aceito_antes_da_conversao()
    {
        var norte = await ProjetoAsync("PRJ-N1", "Projeto Norte");
        await ProjetoAsync("PRJ-N2", "PROJETO NORTE");

        var response = await EditarAsync(norte, new { codigo_projeto = "PRJ-N1", nome_projeto = "Projeto Norte", descricao = "Ajuste", data_inicio = "2026-06-01" });
        (await response.JsonAsync()).AssertSuccess("Projeto atualizado com sucesso.");

        var trocaParaRepetido = await EditarAsync(norte, new { nome_projeto = "projeto NORTE" });
        Assert.Equal(["nome_projeto"], Campos((await trocaParaRepetido.JsonAsync()).AssertError("VALIDATION_ERROR",
            "Já existe projeto cadastrado com o nome informado.")));
    }

    [Fact]
    public async Task PRJ02_codigo_troca_sem_relacionamento_e_aceita()
    {
        var id = await CreateAsync(Admin(), "PRJ-A", "Antigo");

        (await (await EditarAsync(id, new { codigo_projeto = "prj-b" })).JsonAsync()).AssertSuccess("Projeto atualizado com sucesso.");

        Assert.Equal("PRJ-B", (await LerAsync(id)).CodigoProjeto);
    }

    [Fact]
    public async Task PRJ02_codigo_travado_com_Contrato_Cancelado_ou_cliente_ligado()
    {
        var comContrato = await ProjetoAsync("PRJ-C", "Com contrato");
        await ContratoAsync(comContrato, "CT-9", ContratoStatus.Cancelado, excluidoEm: new DateTime(2026, 5, 1)); // cancelado = excluído logicamente
        var comCliente = await ProjetoAsync("PRJ-L", "Com cliente");
        await VinculoAsync(comCliente, _cliente1);

        foreach (var id in new[] { comContrato, comCliente })
        {
            var response = await EditarAsync(id, new { codigo_projeto = "NOVO" });
            Assert.Equal(["codigo_projeto"], Campos((await response.JsonAsync()).AssertError("VALIDATION_ERROR",
                "O projeto possui registros vinculados e o código não pode ser alterado.")));
            var detalhe = await DetalheAsync(id);
            Assert.False(detalhe.GetProperty("codigo_editavel").GetBoolean());
            Assert.Equal("O projeto possui registros vinculados e o código não pode ser alterado.", detalhe.GetProperty("motivo_codigo_bloqueado").GetString());
        }
    }

    [Fact]
    public async Task PRJ02_codigo_da_origem_Integracao_nunca_muda()
    {
        var id = await ProjetoAsync("PRJ-I", "Integrado", origem: ProjetoOrigem.Integracao); // dado preparado no teste

        var response = await EditarAsync(id, new { codigo_projeto = "PRJ-I2" });

        Assert.Equal(["codigo_projeto"], Campos((await response.JsonAsync()).AssertError("VALIDATION_ERROR",
            "O código do projeto de origem Integração não pode ser alterado.")));
    }

    [Fact]
    public async Task PRJ02_codigo_fora_da_regra_listado_no_relatorio_pode_ser_corrigido_ate_a_conversao()
    {
        var id = await ProjetoAsync("PRJ-ABCDEFG", "Código de 12", inicio: new DateTime(2026, 1, 1)); // 11 caracteres
        await factory.WithDbAsync(async db =>
        {
            (await db.Projetos.SingleAsync(p => p.Id == id, Ct)).CodigoProjeto = "PRJ-ABCDEFGH"; // 12
            return await db.SaveChangesAsync(Ct);
        });
        await ContratoAsync(id, "CT-1");
        Assert.True((await DetalheAsync(id)).GetProperty("codigo_editavel").GetBoolean());

        (await (await EditarAsync(id, new { codigo_projeto = "PRJ12" })).JsonAsync()).AssertSuccess("Projeto atualizado com sucesso.");

        // Depois da conversão da PRJ-03 (marca gravada — dado preparado no teste), a trava volta.
        await factory.WithDbAsync(async db =>
        {
            db.SystemConfigs.Add(new SystemConfig { ConfigKey = "PROJETOS_CONVERSAO_PRJ03", ConfigValue = "2026-11-30T10:00:00" });
            return await db.SaveChangesAsync(Ct);
        });
        var depois = await EditarAsync(id, new { codigo_projeto = "PRJ13" });
        Assert.Equal(["codigo_projeto"], Campos((await depois.JsonAsync()).AssertError("VALIDATION_ERROR",
            "O projeto possui registros vinculados e o código não pode ser alterado.")));
        Assert.Equal("PRJ12", (await LerAsync(id)).CodigoProjeto);
    }

    [Fact]
    public async Task PRJ02_Encerrado_e_Cancelado_sao_somente_leitura()
    {
        var encerrado = await ProjetoAsync("PRJ-E", "Encerrado", ProjetoStatus.Encerrado);
        var cancelado = await ProjetoAsync("PRJ-K", "Cancelado", ProjetoStatus.Cancelado);

        (await (await EditarAsync(encerrado, new { nome_projeto = "Outro nome" })).JsonAsync())
            .AssertError("VALIDATION_ERROR", "Projeto Encerrado é somente leitura.");
        (await (await EditarAsync(cancelado, new { descricao = "x" })).JsonAsync()).AssertError("VALIDATION_ERROR", "Projeto Cancelado é somente leitura.");
        Assert.Equal("Encerrado", (await LerAsync(encerrado)).NomeProjeto);
    }

    [Fact]
    public async Task PRJ02_situacao_enviada_na_edicao_nao_muda()
    {
        var id = await CreateAsync(Admin(), "PRJ-ST", "Situação");

        var response = await EditarAsync(id, new { status = "INATIVO", origem = "INTEGRACAO", business_unit_id = _seed.Bu2, descricao = "x" });

        (await response.JsonAsync()).AssertSuccess("Projeto atualizado com sucesso.");
        var projeto = await LerAsync(id);
        Assert.Equal((ProjetoStatus.Ativo, ProjetoOrigem.Interno, _seed.Bu1, "x"), (projeto.Status, projeto.Origem, projeto.BusinessUnitId, projeto.Descricao));
    }

    [Fact]
    public async Task PRJ02_conflito_de_versao_com_a_mensagem_da_historia()
    {
        var id = await CreateAsync(Admin(), "PRJ-V", "Versão");
        (await (await EditarAsync(id, new { nome_projeto = "Primeira", version = 0 })).JsonAsync()).AssertSuccess("Projeto atualizado com sucesso.");

        var stale = await EditarAsync(id, new { nome_projeto = "Segunda", version = 0 });

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        (await stale.JsonAsync()).AssertError("CONCURRENCY_CONFLICT", "Este registro foi alterado por outro usuário. Recarregue para continuar.");
        Assert.Equal(("Primeira", 1), ((await LerAsync(id)).NomeProjeto, (await LerAsync(id)).Version));
    }

    // ══ PRJ-03 — Situação ════════════════════════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task PRJ03_inativar_com_ciclo_Ativo_nao_muda_o_ciclo_e_vai_para_a_trilha()
    {
        var id = await ProjetoAsync("P1", "Projeto P1");
        var ciclo = await CicloAsync(id, "BI-2026-000001", CicloStatus.Ativo);

        var response = await SituacaoAsync(id, "inativar", "  Pausa do cliente  ");

        var data = (await response.JsonAsync()).AssertSuccess("Projeto inativado com sucesso.");
        Assert.Equal("INATIVO", data.GetProperty("status").GetString());
        Assert.Equal(["REATIVAR", "ENCERRAR", "CANCELAR"], data.GetProperty("acoes_situacao").EnumerateArray().Select(a => a.GetString()));
        Assert.Equal(CicloStatus.Ativo, await factory.WithDbAsync(db => db.BaseInstaladaCiclos.Where(c => c.Id == ciclo).Select(c => c.Status).SingleAsync(Ct)));
        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "inativacao_projeto", Ct));
        Assert.Equal("""{"status":"ATIVO"}""", audit.OldValues);
        Assert.Equal("""{"status":"INATIVO","justificativa":"Pausa do cliente"}""", audit.NewValues);
        Assert.Equal(["projeto.alterado"], await EventTypesAsync());
    }

    [Fact]
    public async Task PRJ03_Bloqueado_nao_aceita_Contrato_novo_e_Inativo_nao_aceita_Vinculo_de_Cliente()
    {
        var bloqueado = await ProjetoAsync("P1", "Projeto P1", ProjetoStatus.Bloqueado);
        var contrato = await Admin().PostAsync("/api/v1/contratos", Http.Body($$"""{"projeto_id":{{bloqueado}},"numero_contrato":"CT-1","tipo":"CONTRATO"}"""), Ct);
        Assert.Equal(["projeto_id"], Campos((await contrato.JsonAsync()).AssertError("VALIDATION_ERROR",
            "O Projeto P1 está Bloqueado e não aceita Contrato novo.")));

        var inativo = await ProjetoAsync("P2", "Projeto P2", ProjetoStatus.Inativo);
        // O Vínculo de Cliente novo (CLI-04) pela tela "Vínculos de Clientes" — as rotas antigas saíram com a CLI-07.
        var vinculo = await Admin().PostJsonAsync("/api/v1/vinculos-clientes", new { cliente_id = _cliente1, projeto_id = inativo, vigencia_inicial = "2026-06-01" });
        Assert.Equal(["projeto_id"], Campos((await vinculo.JsonAsync()).AssertError("VALIDATION_ERROR",
            "O Projeto P2 está Inativo e não aceita Vínculo de Cliente novo.")));

        // AJ-PRJ-01: o formulário do Projeto não escolhe clientes — os clienteIds enviados são ignorados (nada é criado).
        var pelaEdicao = await EditarAsync(inativo, new { clienteIds = new[] { _cliente2 } });
        Assert.Equal(HttpStatusCode.OK, pelaEdicao.StatusCode);
        Assert.Equal(0, await factory.WithDbAsync(db => db.VinculosClientes.CountAsync(v => v.ProjetoId == inativo, Ct)));
    }

    [Fact]
    public async Task PRJ03_contrato_existente_do_Projeto_Bloqueado_continua_editavel_sem_trocar_de_projeto()
    {
        var bloqueado = await ProjetoAsync("P1", "Projeto P1", ProjetoStatus.Bloqueado);
        var contrato = await ContratoAsync(bloqueado, "CT-1");

        var mesmoProjeto = await Admin().PutAsync($"/api/v1/contratos/{contrato}", Http.Body($$"""{"projeto_id":{{bloqueado}},"descricao":"Ajuste"}"""), Ct);
        Assert.Equal(HttpStatusCode.OK, mesmoProjeto.StatusCode); // não é "Contrato novo" no projeto

        var outro = await ProjetoAsync("P2", "Projeto P2", ProjetoStatus.Inativo);
        var contratoAtivo = await ContratoAsync(await ProjetoAsync("P3", "Projeto P3"), "CT-3");
        var troca = await Admin().PutAsync($"/api/v1/contratos/{contratoAtivo}", Http.Body($$"""{"projeto_id":{{outro}}}"""), Ct);
        (await troca.JsonAsync()).AssertError("VALIDATION_ERROR", "O Projeto P2 está Inativo e não aceita Contrato novo.");
    }

    [Fact]
    public async Task PRJ03_encerrar_com_ciclo_Pendente_recusa_e_lista_o_ciclo()
    {
        var id = await ProjetoAsync("P1", "Projeto P1");
        var ciclo = await CicloAsync(id, "BI-2026-000007", CicloStatus.Pendente);
        await CicloAsync(id, "BI-2026-000008", CicloStatus.Encerrado, CicloSituacao.Encerrado);

        var response = await SituacoAsyncConflict(id, "encerrar");

        var error = response.AssertError("PROJETO_COM_PENDENCIAS",
            "O projeto tem Ciclos da Base Instalada não encerrados e não pode ser encerrado nem cancelado.");
        var details = error.GetProperty("details").EnumerateArray().ToList();
        Assert.Equal(["CICLOS_NAO_ENCERRADOS", "CICLO_NAO_ENCERRADO"], details.Select(d => d.GetProperty("code").GetString()));
        Assert.Equal((ciclo, "BI-2026-000007", "PENDENTE"), (details[1].GetProperty("ciclo_id").GetInt32(), details[1].GetProperty("ciclo_codigo").GetString(),
            details[1].GetProperty("status").GetString()));
        Assert.Equal(ProjetoStatus.Ativo, (await LerAsync(id)).Status);
    }

    private async Task<JsonElement> SituacoAsyncConflict(int id, string acao)
    {
        var response = await SituacaoAsync(id, acao, "Fim do projeto");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        return await response.JsonAsync();
    }

    [Fact]
    public async Task PRJ03_cancelar_encerra_os_dois_vinculos_ativos_na_mesma_operacao()
    {
        var id = await ProjetoAsync("P1", "Projeto P1");
        await VinculoAsync(id, _cliente1);
        await VinculoAsync(id, _cliente2);

        var data = (await (await SituacaoAsync(id, "cancelar", "Contrato perdido")).JsonAsync()).AssertSuccess("Projeto cancelado com sucesso.");

        Assert.Equal("CANCELADO", data.GetProperty("status").GetString());
        Assert.True(data.GetProperty("somente_leitura").GetBoolean());
        Assert.Empty(data.GetProperty("acoes_situacao").EnumerateArray());
        // AJ-PRJ-01: os Vínculos de Cliente Ativos ficam Encerrados na mesma gravação (as ligações antigas saíram com a CLI-07).
        var vinculos = await factory.WithDbAsync(db => db.VinculosClientes.Where(v => v.ProjetoId == id).ToListAsync(Ct));
        Assert.Equal(2, vinculos.Count);
        Assert.All(vinculos, v => Assert.Equal((VinculoClienteStatus.Encerrado, "Cancelamento do Projeto"), (v.Status, v.Justificativa)));
        Assert.False(await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == "encerramento_vinculo_projeto_cliente", Ct)));
    }

    [Fact]
    public async Task PRJ03_inativar_e_bloquear_nao_encerram_os_vinculos()
    {
        var id = await ProjetoAsync("P1", "Projeto P1");
        await VinculoAsync(id, _cliente1);

        (await (await SituacaoAsync(id, "bloquear", "Revisão")).JsonAsync()).AssertSuccess("Projeto bloqueado com sucesso.");

        Assert.True(await factory.WithDbAsync(db => db.VinculosClientes.AnyAsync(v => v.ProjetoId == id && v.Status == VinculoClienteStatus.Ativo, Ct)));
    }

    [Fact]
    public async Task PRJ03_Contrato_Ativo_trava_encerrar_e_cancelar_e_o_Encerrado_nao()
    {
        var id = await ProjetoAsync("P1", "Projeto P1");
        var contratoA = await ContratoAsync(id, "A");
        const string recusa = "O projeto tem Contratos Ativos e não pode ser encerrado nem cancelado.";

        foreach (var acao in new[] { "encerrar", "cancelar" })
        {
            var error = (await SituacoAsyncConflict(id, acao)).AssertError("PROJETO_COM_PENDENCIAS", recusa);
            var contrato = error.GetProperty("details").EnumerateArray().Single(d => d.GetProperty("code").GetString() == "CONTRATO_ATIVO");
            Assert.Equal((contratoA, "A"), (contrato.GetProperty("contrato_id").GetInt32(), contrato.GetProperty("numero_contrato").GetString()));
        }

        await factory.WithDbAsync(async db =>
        {
            (await db.Contratos.SingleAsync(c => c.Id == contratoA, Ct)).Status = ContratoStatus.Encerrado;
            return await db.SaveChangesAsync(Ct);
        });
        (await (await SituacaoAsync(id, "encerrar", "Concluído")).JsonAsync()).AssertSuccess("Projeto encerrado com sucesso.");
        Assert.Equal(ProjetoStatus.Encerrado, (await LerAsync(id)).Status);
    }

    [Fact]
    public async Task PRJ03_com_as_duas_travas_a_recusa_traz_as_duas_mensagens_e_as_duas_listas()
    {
        var id = await ProjetoAsync("P1", "Projeto P1", ProjetoStatus.Inativo);
        await CicloAsync(id, "BI-2026-000003", CicloStatus.EmImplantacao);
        await ContratoAsync(id, "A");

        var error = (await SituacoAsyncConflict(id, "cancelar")).AssertError("PROJETO_COM_PENDENCIAS",
            "O projeto tem Ciclos da Base Instalada não encerrados e não pode ser encerrado nem cancelado. "
            + "O projeto tem Contratos Ativos e não pode ser encerrado nem cancelado.");
        Assert.Equal(["CICLOS_NAO_ENCERRADOS", "CICLO_NAO_ENCERRADO", "CONTRATOS_ATIVOS", "CONTRATO_ATIVO"],
            error.GetProperty("details").EnumerateArray().Select(d => d.GetProperty("code").GetString()));
    }

    [Fact]
    public async Task PRJ03_reativar_o_Inativo_volta_a_aceitar_inclusoes_e_o_final_recusa_a_transicao()
    {
        var id = await ProjetoAsync("P1", "Projeto P1", ProjetoStatus.Inativo);

        (await (await SituacaoAsync(id, "reativar", "Retomada")).JsonAsync()).AssertSuccess("Projeto reativado com sucesso.");
        var contrato = await Admin().PostAsync("/api/v1/contratos", Http.Body($$"""{"projeto_id":{{id}},"numero_contrato":"CT-1","tipo":"CONTRATO"}"""), Ct);
        Assert.Equal(HttpStatusCode.Created, contrato.StatusCode);

        var encerrado = await ProjetoAsync("P9", "Encerrado", ProjetoStatus.Encerrado);
        var transicao = await SituacaoAsync(encerrado, "reativar", "Tentativa");
        Assert.Equal(HttpStatusCode.BadRequest, transicao.StatusCode);
        (await transicao.JsonAsync()).AssertError("VALIDATION_ERROR", "Transição de situação não permitida para o projeto.");
        var bloquearInativo = await SituacaoAsync(await ProjetoAsync("P8", "Inativo", ProjetoStatus.Inativo), "bloquear", "x");
        (await bloquearInativo.JsonAsync()).AssertError("VALIDATION_ERROR", "Transição de situação não permitida para o projeto.");
    }

    [Fact]
    public async Task PRJ03_justificativa_obrigatoria_inclusive_na_reativacao()
    {
        var ativo = await ProjetoAsync("P1", "Ativo");
        var bloqueado = await ProjetoAsync("P2", "Bloqueado", ProjetoStatus.Bloqueado);

        var vazia = await SituacaoAsync(ativo, "inativar", "   ");
        Assert.Equal(["justificativa"], Campos((await vazia.JsonAsync()).AssertError("VALIDATION_ERROR", "Informe a justificativa.")));
        var reativacao = await SituacaoAsync(bloqueado, "reativar", null);
        (await reativacao.JsonAsync()).AssertError("VALIDATION_ERROR", "Informe a justificativa.");
        var longa = await SituacaoAsync(ativo, "bloquear", new string('j', 1001));
        (await longa.JsonAsync()).AssertError("VALIDATION_ERROR", "O campo Justificativa permite no máximo 1000 caracteres.");

        // "Reativar" não aparece no Projeto Ativo.
        Assert.DoesNotContain("REATIVAR", (await DetalheAsync(ativo)).GetProperty("acoes_situacao").EnumerateArray().Select(a => a.GetString()));
        Assert.Equal(ProjetoStatus.Bloqueado, (await LerAsync(bloqueado)).Status);
    }

    [Fact]
    public async Task PRJ03_permissoes_excluir_para_inativar_e_alterar_para_reativar()
    {
        await factory.GrantAsync("Operador", create: false, read: true, update: true, delete: false, "projetos");
        var ana = factory.ClientFor(_seed.Ana, "ana", _seed.Bu1);
        var ativo = await ProjetoAsync("P1", "Ativo");
        var inativo = await ProjetoAsync("P2", "Inativo", ProjetoStatus.Inativo);

        Assert.Equal(HttpStatusCode.Forbidden, (await SituacaoAsync(ativo, "inativar", "x", ana)).StatusCode);
        (await (await SituacaoAsync(inativo, "reativar", "Retomada", ana)).JsonAsync()).AssertSuccess("Projeto reativado com sucesso.");
    }

    // ══ PRJ-04 — Exclusão lógica ═════════════════════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task PRJ04_sem_relacionamento_sai_da_lista_e_o_codigo_pode_ser_usado_de_novo()
    {
        var id = await CreateAsync(Admin(), "PRJ-X", "Engano");
        Assert.True((await DetalheAsync(id)).GetProperty("pode_excluir").GetBoolean());

        (await (await Admin().DeleteAsync($"/api/v1/projetos/{id}", Ct)).JsonAsync()).AssertSuccess("Projeto excluído com sucesso.");

        var lista = (await (await Admin().GetAsync("/api/v1/projetos?search=engano", Ct)).JsonAsync()).AssertSuccess("Projetos listados com sucesso.");
        Assert.Equal(0, lista.GetProperty("total").GetInt32());
        var excluido = await LerAsync(id);
        Assert.Equal((ProjetoStatus.Ativo, true), (excluido.Status, excluido.DeletedAt is not null)); // a situação continua; só o deleted_at
        Assert.True(await CreateAsync(Admin(), "PRJ-X", "Engano") > id);
        var audit = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "exclusao_projeto", Ct));
        Assert.Null(audit.NewValues);
    }

    [Fact]
    public async Task PRJ04_com_Contrato_Cancelado_ou_cliente_ligado_a_rota_recusa_e_o_projeto_continua()
    {
        var comContrato = await ProjetoAsync("PRJ-C", "Com contrato");
        await ContratoAsync(comContrato, "CT-9", ContratoStatus.Cancelado, excluidoEm: new DateTime(2026, 5, 1));
        var comCliente = await ProjetoAsync("PRJ-L", "Com cliente");
        await VinculoAsync(comCliente, _cliente1);

        foreach (var id in new[] { comContrato, comCliente })
        {
            var response = await Admin().DeleteAsync($"/api/v1/projetos/{id}", Ct);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            (await response.JsonAsync()).AssertError("PROJETO_COM_VINCULOS",
                "O projeto possui registros vinculados e não pode ser excluído. Use a inativação ou o encerramento.");
            Assert.Null((await LerAsync(id)).DeletedAt);
        }
    }

    [Fact]
    public async Task PRJ04_vinculo_encerrado_deixa_Excluir_desabilitado_com_o_motivo()
    {
        var id = await ProjetoAsync("PRJ-V", "Vínculo encerrado");
        await VinculoAsync(id, _cliente1, ativo: false); // o Vínculo de Cliente Encerrado também é relacionamento

        var detalhe = await DetalheAsync(id);

        Assert.False(detalhe.GetProperty("pode_excluir").GetBoolean());
        Assert.Equal("O projeto possui registros vinculados e não pode ser excluído. Use a inativação ou o encerramento.",
            detalhe.GetProperty("motivo_exclusao_bloqueada").GetString());
        Assert.Equal(1, detalhe.GetProperty("relacionamentos").GetProperty("vinculos_clientes").GetInt32());
    }

    [Fact]
    public async Task PRJ04_cancelar_nao_exclui_e_o_Cancelado_aparece_no_filtro()
    {
        var id = await ProjetoAsync("PRJ-K", "Cancelável");
        (await (await SituacaoAsync(id, "cancelar", "Desistência")).JsonAsync()).AssertSuccess("Projeto cancelado com sucesso.");

        var lista = (await (await Admin().GetAsync("/api/v1/projetos?status=CANCELADO", Ct)).JsonAsync()).AssertSuccess("Projetos listados com sucesso.");

        Assert.Equal([id], lista.GetProperty("data").EnumerateArray().Select(p => p.GetProperty("id").GetInt32()));
        Assert.Null((await LerAsync(id)).DeletedAt);
        (await (await Admin().DeleteAsync($"/api/v1/projetos/{id}", Ct)).JsonAsync()).AssertError("VALIDATION_ERROR", "Projeto Cancelado é somente leitura.");
    }

    // ══ PRJ-05 — Consulta, detalhe e abrangência ═════════════════════════════════════════════════════════════════════

    [Fact]
    public async Task PRJ05_busca_sem_acento_e_sem_caixa_por_codigo_ou_nome()
    {
        var expansao = await ProjetoAsync("EXP-S", "Expansão Sul");
        await ProjetoAsync("OUT-1", "Outro");

        var porNome = (await (await Admin().GetAsync("/api/v1/projetos?search=expansao", Ct)).JsonAsync()).AssertSuccess("Projetos listados com sucesso.");
        var porCodigo = (await (await Admin().GetAsync("/api/v1/projetos?search=exp-s", Ct)).JsonAsync()).AssertSuccess("Projetos listados com sucesso.");

        Assert.Equal([expansao], porNome.GetProperty("data").EnumerateArray().Select(p => p.GetProperty("id").GetInt32()));
        Assert.Equal([expansao], porCodigo.GetProperty("data").EnumerateArray().Select(p => p.GetProperty("id").GetInt32()));
        Assert.Equal(["id", "business_unit_id", "codigo_projeto", "nome_projeto", "descricao", "segmento", "data_inicio", "data_fim", "status", "origem",
            "created_at", "updated_at"], porNome.GetProperty("data")[0].Keys());
    }

    [Fact]
    public async Task PRJ05_busca_unica_tambem_pela_descricao_na_lista_e_na_exportacao()
    {
        var comDescricao = await ProjetoAsync("DSC-1", "Rede Norte");
        await ProjetoAsync("DSC-2", "Rede Sul");
        await factory.WithDbAsync(async db =>
        {
            (await db.Projetos.SingleAsync(p => p.Id == comDescricao, Ct)).Descricao = "Implantação de terminais nas lojas do litoral";
            return await db.SaveChangesAsync(Ct);
        });

        var lista = (await (await Admin().GetAsync("/api/v1/projetos?search=IMPLANTACAO%20de%20terminais", Ct)).JsonAsync())
            .AssertSuccess("Projetos listados com sucesso.");
        Assert.Equal([comDescricao], lista.GetProperty("data").EnumerateArray().Select(p => p.GetProperty("id").GetInt32()));
        var semDescricao = (await (await Admin().GetAsync("/api/v1/projetos?search=rede", Ct)).JsonAsync()).AssertSuccess("Projetos listados com sucesso.");
        Assert.Equal(2, semDescricao.GetProperty("total").GetInt32()); // código e nome continuam

        var response = await Admin().GetAsync("/api/v1/projetos/export?search=litoral", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var workbook = new XLWorkbook(new MemoryStream(await response.Content.ReadAsByteArrayAsync(Ct)));
        Assert.Equal(2, workbook.Worksheet(1).LastRowUsed()!.RowNumber());
    }

    [Fact]
    public async Task PRJ05_filtro_por_varias_situacoes_e_por_periodo_de_vigencia()
    {
        var ativo = await ProjetoAsync("A1", "Ativo A", inicio: new DateTime(2026, 12, 15), fim: new DateTime(2027, 1, 15));
        var bloqueado = await ProjetoAsync("B1", "Bloqueado B", ProjetoStatus.Bloqueado, inicio: new DateTime(2027, 3, 1));
        await ProjetoAsync("E1", "Encerrado E", ProjetoStatus.Encerrado);

        var situacoes = (await (await Admin().GetAsync("/api/v1/projetos?status=ATIVO,BLOQUEADO&pageSize=50", Ct)).JsonAsync())
            .AssertSuccess("Projetos listados com sucesso.");
        var ids = situacoes.GetProperty("data").EnumerateArray().Select(p => p.GetProperty("id").GetInt32()).ToList();
        Assert.Contains(ativo, ids);
        Assert.Contains(bloqueado, ids);
        Assert.DoesNotContain(situacoes.GetProperty("data").EnumerateArray(), p => p.GetProperty("status").GetString() == "ENCERRADO");

        var periodo = (await (await Admin().GetAsync("/api/v1/projetos?periodo_inicio=2027-01-01&periodo_fim=2027-01-31&status=ATIVO,BLOQUEADO", Ct)).JsonAsync())
            .AssertSuccess("Projetos listados com sucesso.");
        var noPeriodo = periodo.GetProperty("data").EnumerateArray().Select(p => p.GetProperty("id").GetInt32()).ToList();
        Assert.Contains(ativo, noPeriodo);
        Assert.DoesNotContain(bloqueado, noPeriodo); // começa depois do período
    }

    [Fact]
    public async Task PRJ05_ordenacao_e_segmento()
    {
        await ProjetoAsync("AAA", "Zeta", segmento: "Governo");
        await ProjetoAsync("ZZZ", "Alfa", segmento: "Corporativo");

        var desc = (await (await Admin().GetAsync("/api/v1/projetos?sort=codigo_projeto&order=desc&pageSize=50", Ct)).JsonAsync())
            .AssertSuccess("Projetos listados com sucesso.");
        Assert.Equal("ZZZ", desc.GetProperty("data")[0].GetProperty("codigo_projeto").GetString());
        var governo = (await (await Admin().GetAsync("/api/v1/projetos?segmento=governo", Ct)).JsonAsync()).AssertSuccess("Projetos listados com sucesso.");
        Assert.Equal(["AAA"], governo.GetProperty("data").EnumerateArray().Select(p => p.GetProperty("codigo_projeto").GetString()));
    }

    [Fact]
    public async Task PRJ05_detalhe_mostra_bloqueio_e_reativacao_com_as_justificativas_os_contratos_e_as_lojas()
    {
        var id = await ProjetoAsync("P1", "Projeto P1");
        await ContratoAsync(id, "CT-B");
        await ContratoAsync(id, "CT-A", ContratoStatus.Encerrado);
        await VinculoAsync(id, _cliente1);
        await SituacaoAsync(id, "bloquear", "Revisão de escopo");
        await SituacaoAsync(id, "reativar", "Escopo aprovado");

        var detalhe = await DetalheAsync(id);
        Assert.Equal(["CT-A", "CT-B"], detalhe.GetProperty("contratos").EnumerateArray().Select(c => c.GetProperty("numero_contrato").GetString()));
        Assert.Equal(["id", "numero_contrato", "tipo", "status", "data_inicio", "data_fim"], detalhe.GetProperty("contratos")[0].Keys());
        // AJ-PRJ-01: as lojas pelos Vínculos de Cliente, com o Contrato, a vigência e a situação.
        Assert.True(detalhe.GetProperty("lojas_visiveis").GetBoolean());
        var loja = Assert.Single(detalhe.GetProperty("lojas").EnumerateArray());
        Assert.Equal(("000123/01", "Alfa Ltda", "2026-01-01", JsonValueKind.Null, "ATIVO"), (loja.GetProperty("codigo_terceiros").GetString(),
            loja.GetProperty("razao_social").GetString(), loja.GetProperty("vigencia_inicial").GetString(), loja.GetProperty("contrato_id").ValueKind,
            loja.GetProperty("status").GetString()));

        var historico = (await (await Admin().GetAsync($"/api/v1/projetos/{id}/alteracoes", Ct)).JsonAsync()).AssertSuccess("Success");
        Assert.Equal(["reativacao_projeto", "bloqueio_projeto"], historico.EnumerateArray().Select(e => e.GetProperty("action").GetString()));
        string Justificativa(JsonElement e) => e.GetProperty("changes").EnumerateArray()
            .Single(c => c.GetProperty("field").GetString() == "justificativa").GetProperty("newValue").GetString()!;
        Assert.Equal(["Escopo aprovado", "Revisão de escopo"], historico.EnumerateArray().Select(Justificativa));
    }

    [Fact]
    public async Task PRJ05_todos_os_projetos_da_empresa_e_projetos_selecionados()
    {
        var p1 = await ProjetoAsync("P1", "Projeto P1");
        var p2 = await ProjetoAsync("P2", "Projeto P2", ProjetoStatus.Bloqueado);
        var p3 = await ProjetoAsync("P3", "Projeto P3");
        await ContratoAsync(p2, "CT-P2");
        await VinculoAsync(p2, _cliente2);

        // "Todos os Projetos da empresa" (GLOBAL_BU): todos.
        var todos = (await (await Admin().GetAsync("/api/v1/projetos?pageSize=50", Ct)).JsonAsync()).AssertSuccess("Projetos listados com sucesso.");
        Assert.Superset(new HashSet<int> { p1, p2, p3 }, todos.GetProperty("data").EnumerateArray().Select(p => p.GetProperty("id").GetInt32()).ToHashSet());

        // "Projetos selecionados" P1 e P2 (dado preparado no teste até a AJ-USR-02): só eles, em qualquer situação.
        await factory.RestrictProjectsAsync(_seed.Felipe, _seed.Bu1, p1, p2);
        await factory.GrantAsync("Operador", false, true, false, false, "vinculos_clientes"); // as lojas do detalhe pedem vinculos_clientes consultar
        var felipe = factory.ClientFor(_seed.Felipe, "felipe.teste", _seed.Bu1);
        var restrito = (await (await felipe.GetAsync("/api/v1/projetos?pageSize=50", Ct)).JsonAsync()).AssertSuccess("Projetos listados com sucesso.");
        Assert.Equal([p1, p2], restrito.GetProperty("data").EnumerateArray().Select(p => p.GetProperty("id").GetInt32()).Order());

        // O detalhe do P2 (da abrangência) traz os Contratos e as lojas; o do P3 é negado com 403 e registrado.
        var detalheP2 = await DetalheAsync(p2, felipe);
        Assert.Single(detalheP2.GetProperty("contratos").EnumerateArray());
        Assert.Single(detalheP2.GetProperty("lojas").EnumerateArray());
        var fora = await felipe.GetAsync($"/api/v1/projetos/{p3}", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, fora.StatusCode);
        (await fora.JsonAsync()).AssertError("projeto-fora-do-contexto", "O Projeto está fora da sua abrangência.");
        var negacao = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "acesso_negado_operacional" && a.RecordId == p3, Ct));
        Assert.Equal((_seed.Felipe, "projetos"), (negacao.ActorUserId!.Value, negacao.Entity));
        Assert.Contains("projeto-fora-do-contexto", negacao.OldValues);
        Assert.Equal(HttpStatusCode.Forbidden, (await felipe.GetAsync($"/api/v1/projetos/{p3}/alteracoes", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await EditarAsync(p3, new { descricao = "x" }, felipe)).StatusCode);
    }

    [Fact]
    public async Task PRJ05_administrador_global_ve_todos_os_projetos_da_empresa()
    {
        var p1 = await ProjetoAsync("P1", "Projeto P1");
        await factory.RestrictProjectsAsync(_seed.Felipe, _seed.Bu1, p1);
        await factory.GrantGlobalAdminAsync(_seed.Felipe);

        var lista = (await (await factory.ClientFor(_seed.Felipe, "felipe.teste", _seed.Bu1).GetAsync("/api/v1/projetos?pageSize=50", Ct)).JsonAsync())
            .AssertSuccess("Projetos listados com sucesso.");

        Assert.True(lista.GetProperty("total").GetInt32() > 1);
    }

    [Fact]
    public async Task PRJ05_sem_a_acao_consultar_o_servidor_nega_a_lista()
    {
        var response = await factory.ClientFor(_seed.Ana, "ana", _seed.Bu1).GetAsync("/api/v1/projetos", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        (await response.JsonAsync()).AssertError("BAD_REQUEST", "Você não possui permissão para executar esta ação neste módulo.");
        Assert.True(await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == "acesso_negado_operacional" && a.ActorUserId == _seed.Ana, Ct)));
    }

    // ══ AJ-PRJ-01: formulário sem clientes, lojas pelos vínculos; exportação, histórico e lookup ════════════════════════

    [Fact]
    public async Task AJPRJ01_formulario_ignora_os_clientes_e_nao_emite_os_eventos_da_escolha()
    {
        var client = Admin();
        var id = await CreateAsync(client, "PRJ-S", "S", $$""","data_inicio":"2026-06-01","clienteIds":[{{_cliente1}},{{_cliente2}}]""");
        (await (await client.PutAsync($"/api/v1/projetos/{id}", Http.Body($$"""{"clienteIds":[{{_cliente2}},{{_cliente3}}]}"""), Ct)).JsonAsync())
            .AssertSuccess("Projeto atualizado com sucesso.");

        var detalhe = await DetalheAsync(id);
        Assert.False(detalhe.TryGetProperty("clienteIds", out _));
        Assert.Empty(detalhe.GetProperty("lojas").EnumerateArray());
        Assert.Equal(0, await factory.WithDbAsync(db => db.VinculosClientes.CountAsync(v => v.ProjetoId == id, Ct)));
        Assert.Equal(0, await factory.WithDbAsync(db => db.ClienteProjetos.IgnoreQueryFilters().CountAsync(l => l.ProjetoId == id, Ct)));
        Assert.DoesNotContain(await EventTypesAsync(), t => t.StartsWith("projeto.cliente", StringComparison.Ordinal));

        // O cliente inválido nos clienteIds também é ignorado (o formulário não cria nem altera vínculos).
        var comInativo = await client.PostJsonAsync("/api/v1/projetos", new { codigo_projeto = "C", nome_projeto = "N", data_inicio = "2026-06-01", clienteIds = new[] { _cliente1, _clienteInativo } });
        Assert.Equal(HttpStatusCode.Created, comInativo.StatusCode);
    }

    [Fact]
    public async Task AJPRJ01_lojas_do_projeto_pelos_vinculos_so_com_vinculos_clientes_consultar()
    {
        var id = await ProjetoAsync("P3L", "Projeto com três lojas");
        await VinculoAsync(id, _cliente1, inicio: new DateTime(2026, 2, 1));
        await VinculoAsync(id, _cliente2, inicio: new DateTime(2026, 3, 1));
        await VinculoAsync(id, _cliente3, ativo: false);

        var detalhe = await DetalheAsync(id);
        Assert.Equal(3, detalhe.GetProperty("lojas").GetArrayLength());
        Assert.All(detalhe.GetProperty("lojas").EnumerateArray(), l => Assert.Equal(JsonValueKind.String, l.GetProperty("vigencia_inicial").ValueKind));
        var clientes = (await (await Admin().GetAsync($"/api/v1/projetos/{id}/clientes", Ct)).JsonAsync()).AssertSuccess("Clientes do projeto carregados.");
        Assert.Equal(3, clientes.GetArrayLength());

        await factory.GrantAsync("Operador", false, true, false, false, "projetos");
        var ana = factory.ClientFor(_seed.Ana, "ana", _seed.Bu1);
        var semPermissao = await DetalheAsync(id, ana);
        Assert.False(semPermissao.GetProperty("lojas_visiveis").GetBoolean());
        Assert.Empty(semPermissao.GetProperty("lojas").EnumerateArray());
    }

    [Fact]
    public async Task Exportacao_xlsx_com_as_colunas_da_lista()
    {
        await ProjetoAsync("PRJ-X", "Exportado", ProjetoStatus.Bloqueado, inicio: new DateTime(2026, 6, 1), fim: new DateTime(2026, 12, 31), segmento: "Governo");

        var response = await Admin().GetAsync("/api/v1/projetos/export?search=export", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var workbook = new XLWorkbook(new MemoryStream(await response.Content.ReadAsByteArrayAsync(Ct)));
        var sheet = workbook.Worksheet(1);
        Assert.Equal(["Código do Projeto", "Nome do Projeto", "Segmento", "Data de Início", "Data de Fim", "Situação", "Origem"],
            Enumerable.Range(1, 7).Select(c => sheet.Cell(1, c).GetString()));
        Assert.Equal(("PRJ-X", "Bloqueado", "Interno"), (sheet.Cell(2, 1).GetString(), sheet.Cell(2, 6).GetString(), sheet.Cell(2, 7).GetString()));
        Assert.Equal(new DateTime(2026, 6, 1), sheet.Cell(2, 4).GetDateTime());
    }

    [Fact]
    public async Task Historico_de_outra_empresa_nao_e_encontrado()
    {
        var outraBu = await Admin().GetAsync($"/api/v1/projetos/{_seed.ProjetoOutraBu}/alteracoes", Ct);
        (await outraBu.JsonAsync()).AssertError("NOT_FOUND", "Registro não encontrado ou não pertence à BU ativa.");
        var detalhe = await Admin().GetAsync($"/api/v1/projetos/{_seed.ProjetoOutraBu}", Ct);
        (await detalhe.JsonAsync()).AssertError("NOT_FOUND", "Projeto não encontrado.");
    }

    [Fact]
    public async Task Lookup_de_projetos_com_cliente_e_escopo_restrito()
    {
        var client = Admin();
        var vinculado = await CreateAsync(client, "PRJ-L", "Lookup");
        await VinculoAsync(vinculado, _cliente1); // o filtro por cliente segue o Vínculo de Cliente (as ligações antigas saíram)

        var all = await client.GetAsync("/api/v1/lookups/projetos", Ct);
        var items = (await all.JsonAsync()).AssertSuccess("Lookup projetos.");
        Assert.Equal(["PRJ-1 — Projeto Ativo", "PRJ-L — Lookup"], items.EnumerateArray().Select(i => i.GetProperty("label").GetString()));

        var porCliente = await client.GetAsync($"/api/v1/lookups/projetos?cliente_id={_cliente1}", Ct);
        Assert.Equal([vinculado], (await porCliente.JsonAsync()).GetProperty("data").EnumerateArray().Select(i => i.GetProperty("id").GetInt32()));

        await factory.RestrictProjectsAsync(_seed.Felipe, _seed.Bu1, _seed.ProjetoAtivo);
        var restrito = await factory.ClientFor(_seed.Felipe, "felipe.teste", _seed.Bu1).GetAsync("/api/v1/lookups/projetos", Ct);
        Assert.Equal([_seed.ProjetoAtivo], (await restrito.JsonAsync()).AssertSuccess("Lookup projetos.").EnumerateArray().Select(i => i.GetProperty("id").GetInt32()));
    }

    [Fact]
    public async Task Lookup_de_projetos_sem_projeto_permitido()
    {
        await factory.RestrictProjectsAsync(_seed.Felipe, _seed.Bu1);

        var response = await factory.ClientFor(_seed.Felipe, "felipe.teste", _seed.Bu1).GetAsync("/api/v1/lookups/projetos", Ct);

        Assert.Empty((await response.JsonAsync()).AssertSuccess("Lookup projetos — sem acesso.").EnumerateArray());
    }
}
