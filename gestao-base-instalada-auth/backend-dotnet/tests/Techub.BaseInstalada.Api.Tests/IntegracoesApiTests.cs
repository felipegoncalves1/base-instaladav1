using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Clientes;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Integração de escopo contratado (<c>/api/v1/integracoes/...</c>), comparada ao IntegracoesController/IntegracaoEscopoService do Node:
/// validação estrutural, cadastros localizados ou criados, ativos planejados e ciclos PENDENTES, idempotência, itens recusados, reenvio com
/// quantidade menor, acesso por projeto do solicitante restrito, registro em <c>integration_logs</c>, trilha, eventos, consultas, diagnóstico e reparo.
/// Desde o bloco B08 (AJ-API-01), o item traz a loja (<c>loja</c>, campos da CLI-01, identificada pelo Código de Terceiros) e a importação cria a loja
/// ausente e o Vínculo de Cliente com o Projeto (no lugar da Localidade e da ligação antiga).
/// </summary>
public sealed class IntegracoesApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await factory.ResetAsync();
        await factory.GrantAdminAsync("integracoes", "clientes", "vinculos_clientes");
        factory.Time.Set(new DateTimeOffset(2026, 11, 30, 22, 30, 0, TimeSpan.FromHours(-3)));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Admin, "admin", _s.Bu1);

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpClient client, HttpMethod method, string url, string? json = null,
        string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (json is not null) request.Content = Http.Body(json);
        if (idempotencyKey is not null) request.Headers.Add("idempotency-key", idempotencyKey);
        var response = await client.SendAsync(request, Ct);
        return (response.StatusCode, await response.JsonAsync());
    }

    private Task<(HttpStatusCode Status, JsonElement Body)> PostEscopoAsync(string json, string? idempotencyKey = null, HttpClient? client = null) =>
        SendAsync(client ?? Admin(), HttpMethod.Post, "/api/v1/integracoes/escopo-contratado", json, idempotencyKey);

    /// <summary>A loja do item no formato da AJ-API-01 (campos da CLI-01); sem Razão Social e CNPJ: vêm do cliente do cabeçalho.</summary>
    private const string LojaCentro = """
        {"codigoTerceiros":"244/4","nomeFantasia":"Loja Centro","tipo":"loja","endereco":"Rua das Flores","numero":"100","bairro":"Centro",
         "cidade":"Campinas","uf":"SP","cep":"13010000","responsavelNome":"Ana"}
        """;

    private static string Item(string externalItemId, int quantidade, string modelo = "Latitude 5440", string extra = "", string loja = LojaCentro) => $$"""
        {"externalItemId":"{{externalItemId}}","loja":{{loja}},
         "fabricante":{"nome":"Dell"},"tipoAtivo":{"nome":"Notebook"},"tecnologia":{"nome":"x86"},"modelo":{"nome":"{{modelo}}","partNumber":"PN-1","codigoTerceiros":"PRD-1"},
         "quantidade":{{quantidade}}{{extra}}}
        """;

    private static string Payload(string itens, string externalId = "EXT-1", string cliente = """{"cnpj":"12.345.678/0001-95","razaoSocial":"Cliente Integrado","nomeFantasia":"CI","endereco":"Rua A","cidade":"São Paulo","estado":"SP","cep":"01000-000"}""",
        // Bloco B11 (ABI-13): a importação não cria Aditivo (não traz o Contrato pai) — o escopo padrão traz um Contrato.
        string contrato = ""","contrato":{"numeroContrato":"CT-INT","tipo":"CONTRATO"}""") => $$"""
        {"sourceSystem":"TECNOSET","externalId":"{{externalId}}","description":"Lote de teste","cliente":{{cliente}},
         "projeto":{"codigoProjeto":"PRJ-INT","nomeProjeto":"Projeto Integração","dataInicio":"2026-01-01"}{{contrato}},"itens":[{{itens}}]}
        """;

    [Fact]
    public async Task ABI13_aditivo_com_contrato_pai_leva_o_ciclo_ao_contrato_de_origem_e_o_aditivo_novo_fica_com_erro()
    {
        // Aditivo já cadastrado com Contrato pai: o ciclo fica no Contrato de origem, com o Aditivo no campo novo.
        var (pai, aditivo) = await factory.WithDbAsync(async db =>
        {
            var projeto = new Domain.Projetos.Projeto
            {
                BusinessUnitId = _s.Bu1, CodigoProjeto = "PRJ-INT", NomeProjeto = "Projeto Integração", DataInicio = new DateTime(2026, 1, 1),
            };
            db.Projetos.Add(projeto);
            await db.SaveChangesAsync(Ct);
            var contratoPai = new Domain.Contratos.Contrato { BusinessUnitId = _s.Bu1, ProjetoId = projeto.Id, NumeroContrato = "CT-PAI" };
            db.Contratos.Add(contratoPai);
            await db.SaveChangesAsync(Ct);
            var ad = new Domain.Contratos.Contrato
            {
                BusinessUnitId = _s.Bu1, ProjetoId = projeto.Id, NumeroContrato = "AD-INT", Tipo = "ADITIVO", ContratoPaiId = contratoPai.Id,
            };
            db.Contratos.Add(ad);
            await db.SaveChangesAsync(Ct);
            return (contratoPai.Id, ad.Id);
        });
        var (status, body) = await PostEscopoAsync(Payload(Item("IT-AD2", 1), externalId: "EXT-AD",
            contrato: ""","contrato":{"numeroContrato":"AD-INT","tipo":"ADITIVO"}"""));
        Assert.True(status == HttpStatusCode.Created, body.GetRawText());
        var ciclo = await factory.WithDbAsync(db => db.BaseInstaladaCiclos.IgnoreQueryFilters().SingleAsync(Ct));
        Assert.Equal(((int?)pai, (int?)aditivo), (ciclo.ContratoId, ciclo.AditivoId));
        var evento = await factory.WithDbAsync(db => db.DomainEvents.SingleAsync(e => e.EventType == "ciclo.criado_pendente_por_integracao", Ct));
        var vinculos = System.Text.Json.Nodes.JsonNode.Parse(evento.PayloadJson)!["data"]!["estadoOperacional"]!["vinculos"]!;
        Assert.Equal(("CT-PAI", "AD-INT"), (vinculos["numeroContrato"]!.GetValue<string>(), vinculos["numeroAditivo"]!.GetValue<string>()));

        // O Aditivo nasce com o Contrato pai, que a importação não traz: o item fica com erro e o Aditivo não é criado.
        (status, body) = await PostEscopoAsync(Payload(Item("IT-AD", 1), externalId: "EXT-AD-NOVO",
            contrato: ""","contrato":{"numeroContrato":"AD-NOVO","tipo":"ADITIVO"}"""));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        var item = Assert.Single(body.GetProperty("data").GetProperty("items").EnumerateArray());
        Assert.Equal(("ERRO", "Contrato pai é obrigatório para o Aditivo."), (item.GetProperty("status").GetString(), item.GetProperty("errors")[0].GetString()));
        Assert.Equal(0, await factory.WithDbAsync(db => db.Contratos.CountAsync(c => c.NumeroContrato == "AD-NOVO", Ct)));
    }

    private Task<List<string>> AuditActionsAsync() =>
        factory.WithDbAsync(db => db.AuditLogs.OrderBy(a => a.Id).Select(a => a.Action).ToListAsync(Ct));

    private Task<List<string>> EventTypesAsync() =>
        factory.WithDbAsync(db => db.DomainEvents.OrderBy(e => e.Id).Select(e => e.EventType).ToListAsync(Ct));

    [Fact]
    public async Task Recebimento_cria_os_cadastros_ativos_planejados_e_ciclos_pendentes()
    {
        var (status, body) = await PostEscopoAsync(Payload(Item("IT-1", 2)));
        Assert.Equal(HttpStatusCode.Created, status);
        var data = body.AssertSuccess("Escopo contratado processado com sucesso.");
        Assert.Equal(["importId", "flowType", "sourceSystem", "externalId", "status", "totalItems", "processedItems", "failedItems", "items"], data.Keys());
        var importId = data.GetProperty("importId").GetInt32();
        Assert.Equal(("ESCOPO_CONTRATADO", "TECNOSET", "EXT-1", "PROCESSADO", 1, 1, 0), (data.GetProperty("flowType").GetString(),
            data.GetProperty("sourceSystem").GetString(), data.GetProperty("externalId").GetString(), data.GetProperty("status").GetString(),
            data.GetProperty("totalItems").GetInt32(), data.GetProperty("processedItems").GetInt32(), data.GetProperty("failedItems").GetInt32()));
        var item = Assert.Single(data.GetProperty("items").EnumerateArray());
        Assert.Equal(["externalItemId", "status", "action", "clienteId", "projetoId", "contratoId", "lojaId", "lojaCodigoTerceiros", "lojaCriada",
            "vinculoCriado", "avisos", "modeloAtivoId", "quantidadeContratada", "quantidadeImplantada", "quantidadePendente", "ativosCreated",
            "ciclosCreated"], item.Keys());
        Assert.Equal(("000244/04", true, true), (item.GetProperty("lojaCodigoTerceiros").GetString(), item.GetProperty("lojaCriada").GetBoolean(),
            item.GetProperty("vinculoCriado").GetBoolean()));
        Assert.Equal(("IT-1", "VALIDADO", "CREATED", 2, 0, 2, 2, 2), (item.GetProperty("externalItemId").GetString(), item.GetProperty("status").GetString(),
            item.GetProperty("action").GetString(), item.GetProperty("quantidadeContratada").GetInt32(), item.GetProperty("quantidadeImplantada").GetInt32(),
            item.GetProperty("quantidadePendente").GetInt32(), item.GetProperty("ativosCreated").GetInt32(), item.GetProperty("ciclosCreated").GetInt32()));

        var (cliente, projeto, contrato, modelo) = await factory.WithDbAsync(async db => (
            await db.Clientes.IgnoreQueryFilters().SingleAsync(c => c.Id == item.GetProperty("clienteId").GetInt32(), Ct),
            await db.Projetos.IgnoreQueryFilters().SingleAsync(p => p.Id == item.GetProperty("projetoId").GetInt32(), Ct),
            await db.Contratos.IgnoreQueryFilters().SingleAsync(c => c.Id == item.GetProperty("contratoId").GetInt32(), Ct),
            await db.ModelosAtivo.IgnoreQueryFilters().SingleAsync(m => m.Id == item.GetProperty("modeloAtivoId").GetInt32(), Ct)));
        // AJ-API-01: a loja ausente é criada pelas regras da CLI-01 — Razão Social e CNPJ do cliente do cabeçalho (que não é criado), o resto do item.
        Assert.Equal(("12345678000195", "Cliente Integrado", "Loja Centro", "Rua das Flores", "100", "13010-000", "000244/04", true, _s.Bu1),
            (cliente.Cnpj, cliente.RazaoSocial, cliente.NomeFantasia, cliente.Endereco, cliente.Numero, cliente.Cep, cliente.CodigoTerceiros,
                cliente.CodigoTerceirosConferido, cliente.BusinessUnitId));
        Assert.Equal(("INTERNO", "LOJA", "Ana"), (cliente.Origem, cliente.Tipo, cliente.ResponsavelNome)); // CLI-08: Interno
        Assert.Equal(1, await factory.WithDbAsync(db => db.Clientes.CountAsync(Ct))); // o cliente do cabeçalho não é criado
        Assert.Equal(("PRJ-INT", new DateTime(2026, 1, 1), "ATIVO"), (projeto.CodigoProjeto, projeto.DataInicio!.Value, projeto.Status));
        Assert.Equal(("CT-INT", "CONTRATO", "ATIVO", projeto.Id), (contrato.NumeroContrato, contrato.Tipo, contrato.Status, contrato.ProjetoId));
        Assert.Equal(("Latitude 5440", "PN-1"), (modelo.Nome, modelo.PartNumber));
        // O Vínculo de Cliente sem Contrato com a vigência do Projeto (no lugar da ligação antiga e da Localidade).
        var vinculo = await factory.WithDbAsync(db => db.VinculosClientes.SingleAsync(Ct));
        Assert.Equal((cliente.Id, projeto.Id, (int?)null, new DateTime(2026, 1, 1), (DateTime?)null, "ATIVO"),
            (vinculo.ClienteId, vinculo.ProjetoId, vinculo.ContratoId, vinculo.VigenciaInicial, vinculo.VigenciaFinal, vinculo.Status));
        Assert.Equal(0, await factory.WithDbAsync(db => db.ClienteProjetos.IgnoreQueryFilters().CountAsync(Ct)));
        Assert.Equal(0, await factory.WithDbAsync(db => db.Localidades.IgnoreQueryFilters().CountAsync(Ct)));

        // Ativos planejados e ciclos PENDENTES: um por unidade, com o código da SEQUENCE no ano de São Paulo e o início hoje (22h30 = 30/11).
        var ativos = await factory.WithDbAsync(db => db.Ativos.IgnoreQueryFilters().Where(a => a.IntegrationImportId == importId).OrderBy(a => a.Id).ToListAsync(Ct));
        Assert.Equal(["Ativo pendente - Latitude 5440 - 000244/04 - 001/002", "Ativo pendente - Latitude 5440 - 000244/04 - 002/002"], ativos.Select(a => a.Descricao));
        Assert.All(ativos, a => Assert.Equal(((string?)null, "ESCOPO_CONTRATADO", modelo.Id), (a.NumeroSerie, a.OrigemIntegracao, a.ModeloId!.Value)));
        var ciclos = await factory.WithDbAsync(db => db.BaseInstaladaCiclos.IgnoreQueryFilters().Where(c => c.IntegrationImportId == importId).OrderBy(c => c.Id).ToListAsync(Ct));
        Assert.Equal(["BI-2026-000001", "BI-2026-000002"], ciclos.Select(c => c.CicloCodigo));
        Assert.All(ciclos, c => Assert.Equal(("PENDENTE", "ATIVO", new DateTime(2026, 11, 30), false, cliente.Id, (int?)null, contrato.Id),
            (c.Status, c.Situacao, c.DataInicio, c.Monitoramento, c.ClienteId!.Value, c.LocalidadeId, c.ContratoId!.Value))); // o ciclo aponta para a loja
        Assert.Equal($"Criado por integração. ImportId: {importId}. ExternalItemId: IT-1.", ciclos[0].Observacao);

        // Importação, item, log e trilha/eventos nos pontos do Node.
        var (import, itemDb, log) = await factory.WithDbAsync(async db => (await db.IntegrationImports.IgnoreQueryFilters().SingleAsync(Ct),
            await db.EscopoContratadoItens.IgnoreQueryFilters().SingleAsync(Ct), await db.IntegrationLogs.SingleAsync(Ct)));
        Assert.Equal(("PROCESSADO", 1, 0, _s.Admin, "Lote de teste"), (import.Status, import.ProcessedItems, import.FailedItems, import.RequestedBy!.Value, import.Description));
        Assert.Contains("\"cnpj\":", import.RawPayloadJson);
        Assert.DoesNotContain("12.345.678/0001-95", import.RawPayloadJson); // o payload gravado é mascarado (sanitizePayload)
        Assert.Contains("\"status\":\"PROCESSADO\"", import.ResultJson);
        Assert.Equal(("VALIDADO", 2, 0, 2, "PN-1"), (itemDb.Status, itemDb.QuantidadeContratada, itemDb.QuantidadeImplantada, itemDb.QuantidadePendente, itemDb.PartNumber));
        // http_status = o status da resposta (201), como o Node de 30/11 (antes 200).
        Assert.Equal(("PROCESSADO", 201, "itens=1 externalId=EXT-1", "processados=1 falhas=0", "/api/v1/integracoes/escopo-contratado", "POST", _s.Bu1),
            (log.Status, log.HttpStatus!.Value, log.RequestSummary, log.ResponseSummary, log.Endpoint, log.Method, log.BusinessUnitId!.Value));
        Assert.Equal(["criacao_projeto_integracao", "criacao_contrato_integracao", "criacao_cliente_integracao", "criacao_vinculo_cliente",
            "criacao_fabricante_integracao", "criacao_tecnologia_integracao", "criacao_tipo_ativo_integracao", "criacao_modelo_integracao",
            "criacao_ativo_integracao", "criacao_ciclo_integracao", "criacao_ativo_integracao", "criacao_ciclo_integracao"], await AuditActionsAsync());
        Assert.Equal(["integracao.escopo_contratado_recebido", "vinculo_cliente.criado", "ativo.criado_pendente_por_integracao", "ciclo.criado_pendente_por_integracao",
            "ativo.criado_pendente_por_integracao", "ciclo.criado_pendente_por_integracao", "integracao.escopo_contratado_item_criado",
            "integracao.escopo_contratado_ciclos_pendentes_criados", "integracao.escopo_contratado_processado"], await EventTypesAsync());
        var ativoEvento = await factory.WithDbAsync(db => db.DomainEvents.OrderBy(e => e.Id).FirstAsync(e => e.EventType == "ativo.criado_pendente_por_integracao", Ct));
        var dataEvento = JsonDocument.Parse(ativoEvento.PayloadJson!).RootElement.GetProperty("data");
        Assert.Equal((itemDb.Id, importId, 1, 2), (dataEvento.GetProperty("escopoItemId").GetInt32(), dataEvento.GetProperty("importId").GetInt32(),
            dataEvento.GetProperty("seq").GetInt32(), dataEvento.GetProperty("total").GetInt32()));
    }

    [Fact]
    public async Task Idempotencia_pelo_id_externo_e_pela_chave()
    {
        var (_, first) = await PostEscopoAsync(Payload(Item("IT-1", 1)), idempotencyKey: "chave-1");
        var importId = first.GetProperty("data").GetProperty("importId").GetInt32();

        // Mesmo sistema + id externo de uma importação PROCESSADO: 200 com o resultado gravado (mascarado) e a situação IGNORADO_POR_IDEMPOTENCIA.
        var (status, body) = await PostEscopoAsync(Payload(Item("IT-9", 5)));
        Assert.Equal(HttpStatusCode.OK, status);
        var data = body.AssertSuccess("Escopo contratado processado com sucesso.");
        Assert.Equal((importId, "IGNORADO_POR_IDEMPOTENCIA", "IT-1"), (data.GetProperty("importId").GetInt32(), data.GetProperty("status").GetString(),
            data.GetProperty("items")[0].GetProperty("externalItemId").GetString()));
        Assert.Equal(["importId", "flowType", "sourceSystem", "externalId", "status", "totalItems", "processedItems", "failedItems", "items"], data.Keys());

        // Pela chave, mesmo com outro id externo.
        (status, body) = await PostEscopoAsync(Payload(Item("IT-9", 5), externalId: "EXT-OUTRO"), idempotencyKey: "chave-1");
        Assert.Equal((HttpStatusCode.OK, importId), (status, body.GetProperty("data").GetProperty("importId").GetInt32()));
        Assert.Equal(1, await factory.WithDbAsync(db => db.IntegrationImports.IgnoreQueryFilters().CountAsync(Ct)));
        Assert.Equal(1, await factory.WithDbAsync(db => db.IntegrationLogs.CountAsync(Ct))); // o reenvio ignorado não grava log nem eventos

        // Outra BU não vê a importação da BU 1: processa de novo.
        await factory.GrantAdminAsync("clientes");
        var (outraBu, _) = await PostEscopoAsync(Payload(Item("IT-1", 1)), client: factory.ClientFor(_s.Admin, "admin", _s.Bu2));
        Assert.Equal(HttpStatusCode.Created, outraBu);
    }

    [Fact]
    public async Task Itens_recusados_207_e_tudo_com_erro_422_com_success_true()
    {
        var invalido = """{"externalItemId":"IT-X","localidade":{"nome":"","tipo":"galpao"},"fabricante":{},"modelo":{"nome":"M"},"quantidade":0,"observacao":"obs"}"""; // formato antigo
        var (status, body) = await PostEscopoAsync(Payload(Item("IT-1", 1) + "," + invalido));
        Assert.Equal(HttpStatusCode.MultiStatus, status);
        var data = body.AssertSuccess("Escopo contratado processado com sucesso.");
        Assert.Equal(("PROCESSADO_COM_ERROS", 1, 1), (data.GetProperty("status").GetString(), data.GetProperty("processedItems").GetInt32(),
            data.GetProperty("failedItems").GetInt32()));
        var recusado = data.GetProperty("items")[1];
        Assert.Equal(["externalItemId", "status", "action", "errors"], recusado.Keys());
        // AJ-API-01: o formato antigo (com "localidade") é recusado, com o motivo.
        string[] erros =
        [
            "Quantidade deve ser maior que zero.", Techub.BaseInstalada.Application.Integracoes.IntegracaoMessages.FormatoAntigo,
            "Fabricante.nome é obrigatório.", "TipoAtivo.nome é obrigatório.",
        ];
        Assert.Equal(erros, recusado.GetProperty("errors").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(("ERRO", "REJECTED"), (recusado.GetProperty("status").GetString(), recusado.GetProperty("action").GetString()));
        var registro = await factory.WithDbAsync(db => db.EscopoContratadoItens.IgnoreQueryFilters().SingleAsync(i => i.ExternalItemId == "IT-X", Ct));
        Assert.Equal(("ERRO", 0, string.Join("; ", erros), "obs", (int?)null), (registro.Status, registro.QuantidadeContratada, registro.ErrorMessage,
            registro.Observacao, registro.ClienteId));
        var rejeitado = await factory.WithDbAsync(db => db.DomainEvents.SingleAsync(e => e.EventType == "integracao.escopo_contratado_item_rejeitado", Ct));
        Assert.Equal(("escopo_item", data.GetProperty("importId").GetInt32()), (rejeitado.AggregateType, rejeitado.AggregateId!.Value));
        Assert.Contains("integracao.escopo_contratado_processado_com_erros", await EventTypesAsync());

        // Tudo recusado: 422 com o envelope de sucesso (como o Node), situação ERRO e o evento "processado_com_erros".
        (status, body) = await PostEscopoAsync(Payload(invalido, externalId: "EXT-2"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.Equal("ERRO", body.AssertSuccess("Escopo contratado processado com sucesso.").GetProperty("status").GetString());
        var log = await factory.WithDbAsync(db => db.IntegrationLogs.OrderBy(l => l.Id).LastAsync(Ct));
        Assert.Equal(("ERRO", 422), (log.Status, log.HttpStatus!.Value)); // o mesmo status da resposta (Node de 30/11; antes 200)
        var logs = await factory.WithDbAsync(db => db.IntegrationLogs.OrderBy(l => l.Id).Select(l => l.HttpStatus).ToListAsync(Ct));
        Assert.Equal([207, 422], logs);
    }

    [Fact]
    public async Task Loja_nova_sem_razao_social_recusa_o_item_e_ERRO_nao_bloqueia_o_reenvio()
    {
        // AJ-API-01: sem a Razão Social no item nem no cabeçalho, a loja ausente não pode ser criada (regras da CLI-01).
        var (status, body) = await PostEscopoAsync(Payload(Item("IT-1", 1), cliente: """{"cnpj":"11.222.333/0001-81"}"""));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        var item = body.GetProperty("data").GetProperty("items")[0];
        Assert.Equal(["externalItemId", "status", "action", "errors"], item.Keys());
        Assert.Equal("A loja 000244/04 não pode ser criada: O campo Razão Social é obrigatório.", item.GetProperty("errors")[0].GetString());
        Assert.Equal(0, await factory.WithDbAsync(db => db.EscopoContratadoItens.IgnoreQueryFilters().CountAsync(Ct))); // o Node não grava o item aqui

        // A importação ERRO não bloqueia o reenvio do mesmo id externo.
        (status, _) = await PostEscopoAsync(Payload(Item("IT-1", 1)));
        Assert.Equal(HttpStatusCode.Created, status);
    }

    [Fact]
    public async Task Item_repetido_no_lote_atualiza_e_cancela_o_excedente()
    {
        var (status, body) = await PostEscopoAsync(Payload(Item("IT-1", 3) + "," + Item("IT-1", 1)));
        Assert.Equal(HttpStatusCode.Created, status);
        var items = body.GetProperty("data").GetProperty("items");
        Assert.Equal(("CREATED", 3, "UPDATED", 0), (items[0].GetProperty("action").GetString(), items[0].GetProperty("ativosCreated").GetInt32(),
            items[1].GetProperty("action").GetString(), items[1].GetProperty("ativosCreated").GetInt32()));
        var itemDb = await factory.WithDbAsync(db => db.EscopoContratadoItens.IgnoreQueryFilters().SingleAsync(Ct));
        Assert.Equal((1, 1), (itemDb.QuantidadeContratada, itemDb.QuantidadePendente));
        var ciclos = await factory.WithDbAsync(db => db.BaseInstaladaCiclos.IgnoreQueryFilters().OrderBy(c => c.Id).ToListAsync(Ct));
        Assert.Equal(["PENDENTE", "CANCELADO", "CANCELADO"], ciclos.Select(c => c.Status));
        Assert.Equal(("ENCERRADO", new DateTime(2026, 11, 30), "Quantidade reduzida de 3 para 1 por reenvio de integração"),
            (ciclos[1].Situacao, ciclos[1].DataCancelamento!.Value, ciclos[1].MotivoCancelamento));
        var ativos = await factory.WithDbAsync(db => db.Ativos.IgnoreQueryFilters().OrderBy(a => a.Id).ToListAsync(Ct));
        Assert.Equal([false, true, true], ativos.Select(a => a.DeletedAt is not null));
        Assert.Contains("integracao.escopo_contratado_item_atualizado", await EventTypesAsync());

        // Item 88 (Node de 30/11): cada cancelamento deixa a trilha cancelamento_ciclo, a exclusão do ativo e o evento ciclo.cancelado.
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == "cancelamento_ciclo" || a.Action == "exclusao_ativo_integracao")
            .OrderBy(a => a.Id).ToListAsync(Ct));
        Assert.Equal(["cancelamento_ciclo", "exclusao_ativo_integracao", "cancelamento_ciclo", "exclusao_ativo_integracao"], trilha.Select(a => a.Action));
        Assert.Equal((ciclos[1].Id, ativos[1].Id, ciclos[2].Id, ativos[2].Id), (trilha[0].RecordId!.Value, trilha[1].RecordId!.Value, trilha[2].RecordId!.Value,
            trilha[3].RecordId!.Value));
        Assert.Equal("""{"status":"PENDENTE","situacao":"ATIVO"}""", trilha[0].OldValues);
        Assert.Equal($$"""{"status":"CANCELADO","situacao":"ENCERRADO","motivo_cancelamento":"Quantidade reduzida de 3 para 1 por reenvio de integração","origem":"integracao","escopo_contratado_item_id":{{itemDb.Id}},"integration_import_id":{{itemDb.IntegrationImportId}}}""",
            trilha[0].NewValues);
        Assert.Equal("""{"deleted_at":null}""", trilha[1].OldValues);
        Assert.Equal($$"""{"deleted_at":"2026-12-01T01:30:00.000Z","motivo":"Quantidade reduzida de 3 para 1 por reenvio de integração","escopo_contratado_item_id":{{itemDb.Id}},"integration_import_id":{{itemDb.IntegrationImportId}}}""",
            trilha[1].NewValues);
        var cancelados = await factory.WithDbAsync(db => db.DomainEvents.Where(e => e.EventType == "ciclo.cancelado").OrderBy(e => e.Id).ToListAsync(Ct));
        Assert.Equal(2, cancelados.Count);
        Assert.Equal((ciclos[1].Id, ciclos[1].Id, ativos[1].Id, ciclos[1].ProjetoId, ciclos[1].ClienteId, ciclos[1].LocalidadeId, _s.Bu1),
            (cancelados[0].AggregateId!.Value, cancelados[0].CicloId!.Value, cancelados[0].AtivoId!.Value, cancelados[0].ProjetoId, cancelados[0].ClienteId,
                cancelados[0].LocalidadeId, cancelados[0].BusinessUnitId!.Value));
        var data = JsonDocument.Parse(cancelados[0].PayloadJson!).RootElement.GetProperty("data");
        Assert.Equal((ciclos[1].Id, "PENDENTE", true, itemDb.Id), (data.GetProperty("cicloId").GetInt32(), data.GetProperty("statusAnterior").GetString(),
            data.GetProperty("ativoExcluido").GetBoolean(), data.GetProperty("escopoItemId").GetInt32()));
    }

    [Fact]
    public async Task AJAPI01_loja_existente_pelo_codigo_nao_e_alterada_e_a_divergencia_gera_aviso()
    {
        // A loja "244/4" já existe (gravada sem os zeros, anterior à CLI-01): o item a encontra pelo código e não a altera; o CNPJ diferente gera aviso.
        var existente = await factory.WithDbAsync(async db =>
        {
            var c = Cliente.Create(_s.Bu1, "Já Existe", "Loja Antiga", "11.444.777/0001-61", "Av. Brasil", "244/4", null);
            db.Clientes.Add(c);
            await db.SaveChangesAsync(Ct);
            return c.Id;
        });
        var lojaComCnpj = LojaCentro.Replace("\"codigoTerceiros\":\"244/4\"", "\"codigoTerceiros\":\"000244/04\",\"cnpj\":\"12.345.678/0001-95\"",
            StringComparison.Ordinal);
        var (status, body) = await PostEscopoAsync(Payload(Item("IT-1", 1, loja: lojaComCnpj), contrato: ""));
        Assert.Equal(HttpStatusCode.Created, status);
        var item = body.GetProperty("data").GetProperty("items")[0];
        Assert.Equal((existente, false, JsonValueKind.Null), (item.GetProperty("clienteId").GetInt32(), item.GetProperty("lojaCriada").GetBoolean(),
            item.GetProperty("contratoId").ValueKind));
        var avisos = item.GetProperty("avisos").EnumerateArray().Select(a => a.GetString()).ToList();
        Assert.Contains(avisos, a => a!.StartsWith("Divergência: o CNPJ do item (12345678000195)", StringComparison.Ordinal));
        Assert.Contains(avisos, a => a!.StartsWith("Divergência: o endereço do item", StringComparison.Ordinal));
        var cliente = await factory.WithDbAsync(db => db.Clientes.SingleAsync(c => c.Id == existente, Ct));
        Assert.Equal(("Já Existe", "Loja Antiga", "11444777000161", "244/4"), (cliente.RazaoSocial, cliente.NomeFantasia, cliente.Cnpj, cliente.CodigoTerceiros));
        Assert.Equal(1, await factory.WithDbAsync(db => db.Clientes.CountAsync(Ct))); // nenhuma loja criada
        Assert.DoesNotContain("criacao_cliente_integracao", await AuditActionsAsync());
        var ciclo = await factory.WithDbAsync(db => db.BaseInstaladaCiclos.SingleAsync(Ct));
        Assert.Equal(existente, ciclo.ClienteId); // o ciclo aponta para a loja

        // Segundo lote: fabricante, tipo, tecnologia, projeto, loja, vínculo e modelo reaproveitados.
        (status, body) = await PostEscopoAsync(Payload(Item("IT-2", 1, modelo: "Latitude 7440"), externalId: "EXT-2", contrato: ""));
        Assert.Equal(HttpStatusCode.Created, status);
        Assert.False(body.GetProperty("data").GetProperty("items")[0].GetProperty("vinculoCriado").GetBoolean()); // vínculo vigente: nenhum criado
        Assert.Equal(1, await factory.WithDbAsync(db => db.Fabricantes.CountAsync(Ct)));
        Assert.Equal(1, await factory.WithDbAsync(db => db.VinculosClientes.CountAsync(Ct)));
        // O modelo é achado primeiro pelo part number + fabricante (o mesmo "PN-1"): o nome novo não cria outro modelo, como no Node.
        Assert.Equal(1, await factory.WithDbAsync(db => db.ModelosAtivo.CountAsync(Ct)));
    }

    [Fact]
    public async Task AJAPI01_codigo_invalido_loja_inativa_e_formato_antigo_ficam_com_erro_e_os_outros_seguem()
    {
        await factory.WithDbAsync(async db =>
        {
            var inativa = Cliente.Create(_s.Bu1, "Fechada SA", "Loja Fechada", "11444777000161", "Rua F", "000400/01", "INATIVO");
            db.Clientes.Add(inativa);
            return await db.SaveChangesAsync(Ct);
        });
        var codigoInvalido = Item("IT-A", 1, loja: """{"codigoTerceiros":"12A/01","nomeFantasia":"X"}""");
        var lojaInativa = Item("IT-B", 1, loja: """{"codigoTerceiros":"400/1"}""");
        var formatoAntigo = """{"externalItemId":"IT-C","localidade":{"nome":"Loja"},"fabricante":{"nome":"Dell"},"tipoAtivo":{"nome":"Notebook"},"modelo":{"nome":"M"},"quantidade":1}""";
        var nova = Item("IT-D", 1, loja: LojaCentro.Replace("244/4", "300/1", StringComparison.Ordinal));

        var (status, body) = await PostEscopoAsync(Payload(string.Join(",", codigoInvalido, lojaInativa, formatoAntigo, nova)));
        Assert.Equal(HttpStatusCode.MultiStatus, status);
        var items = body.GetProperty("data").GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["ERRO", "ERRO", "ERRO", "VALIDADO"], items.Select(i => i.GetProperty("status").GetString()));
        Assert.Equal(Techub.BaseInstalada.Application.Integracoes.IntegracaoMessages.LojaCodigoFormato, items[0].GetProperty("errors")[0].GetString());
        Assert.Equal("A loja 000400/01 está Inativa.", items[1].GetProperty("errors")[0].GetString());
        Assert.Equal(Techub.BaseInstalada.Application.Integracoes.IntegracaoMessages.FormatoAntigo, items[2].GetProperty("errors")[0].GetString());
        Assert.Equal("000300/01", items[3].GetProperty("lojaCodigoTerceiros").GetString());
        var loja = await factory.WithDbAsync(db => db.Clientes.SingleAsync(c => c.CodigoTerceiros == "000300/01", Ct));
        Assert.Equal(loja.Id, await factory.WithDbAsync(db => db.BaseInstaladaCiclos.Select(c => c.ClienteId!.Value).SingleAsync(Ct)));
    }

    [Fact]
    public async Task AJAPI01_vinculo_com_a_vigencia_do_projeto_nenhum_se_vigente_e_erro_se_cruzar_um_encerrado()
    {
        factory.Time.Set(new DateTimeOffset(2027, 3, 10, 12, 0, 0, TimeSpan.FromHours(-3)));
        const string P1 = "\"projeto\":{\"codigoProjeto\":\"P1\",\"nomeProjeto\":\"Projeto P1\",\"dataInicio\":\"2027-01-01\",\"dataFim\":\"2028-12-31\"}";
        string Lote(string itens, string externalId) => Payload(itens, externalId: externalId, contrato: "").Replace(
            "\"projeto\":{\"codigoProjeto\":\"PRJ-INT\",\"nomeProjeto\":\"Projeto Integração\",\"dataInicio\":\"2026-01-01\"}", P1, StringComparison.Ordinal);

        // Sem vínculo: o vínculo sem Contrato de 01/01/2027 a 31/12/2028 (a vigência do Projeto).
        var (status, _) = await PostEscopoAsync(Lote(Item("IT-1", 1), "EXT-V1"));
        Assert.Equal(HttpStatusCode.Created, status);
        var vinculo = await factory.WithDbAsync(db => db.VinculosClientes.SingleAsync(Ct));
        Assert.Equal(((int?)null, new DateTime(2027, 1, 1), (DateTime?)new DateTime(2028, 12, 31)), (vinculo.ContratoId, vinculo.VigenciaInicial, vinculo.VigenciaFinal));
        Assert.True(await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == "criacao_vinculo_cliente" && a.RecordId == vinculo.Id, Ct)));

        // Com vínculo vigente: nenhum criado.
        (status, var body) = await PostEscopoAsync(Lote(Item("IT-2", 1, modelo: "Latitude 7440"), "EXT-V2"));
        Assert.Equal(HttpStatusCode.Created, status);
        Assert.False(body.GetProperty("data").GetProperty("items")[0].GetProperty("vinculoCriado").GetBoolean());
        Assert.Equal(1, await factory.WithDbAsync(db => db.VinculosClientes.CountAsync(Ct)));

        // Vínculo Encerrado de 01/01/2027 a 30/06/2027 e a importação em 2028: o vínculo a criar (2027-2028) cruzaria o Encerrado → erro.
        await factory.WithDbAsync(async db =>
        {
            var v = await db.VinculosClientes.SingleAsync(Ct);
            v.Status = "ENCERRADO";
            v.VigenciaFinal = new DateTime(2027, 6, 30);
            return await db.SaveChangesAsync(Ct);
        });
        factory.Time.Set(new DateTimeOffset(2028, 1, 15, 12, 0, 0, TimeSpan.FromHours(-3)));
        (status, body) = await PostEscopoAsync(Lote(Item("IT-3", 1), "EXT-V3"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.StartsWith("A loja 000244/04 não tem Vínculo de Cliente vigente com o Projeto P1, e o vínculo a criar (01/01/2027 a 31/12/2028) cruzaria",
            body.GetProperty("data").GetProperty("items")[0].GetProperty("errors")[0].GetString());
        Assert.Equal(1, await factory.WithDbAsync(db => db.VinculosClientes.CountAsync(Ct)));
    }

    [Fact]
    public async Task AJAPI01_sem_permissao_de_incluir_loja_ou_vinculo_o_item_fica_com_erro()
    {
        // integracoes incluir sem clientes incluir: a loja ausente não é criada.
        await factory.GrantAsync("Operador", true, true, false, false, "integracoes");
        var ana = factory.ClientFor(_s.Ana, "ana", _s.Bu1);
        var (status, body) = await PostEscopoAsync(Payload(Item("IT-1", 1)), client: ana);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.Equal("A loja 000244/04 não existe e a importação não pode criá-la: o usuário não tem a permissão clientes – incluir.",
            body.GetProperty("data").GetProperty("items")[0].GetProperty("errors")[0].GetString());
        Assert.Equal(0, await factory.WithDbAsync(db => db.Clientes.CountAsync(Ct)));

        // Com clientes incluir e sem vinculos_clientes incluir: a loja sem vínculo com o Projeto não ganha o vínculo.
        await factory.GrantAsync("Operador", true, true, false, false, "clientes");
        (status, body) = await PostEscopoAsync(Payload(Item("IT-1", 1), externalId: "EXT-P2"), client: ana);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.StartsWith("A loja 000244/04 não tem Vínculo de Cliente vigente com o Projeto PRJ-INT e a importação não pode criá-lo",
            body.GetProperty("data").GetProperty("items")[0].GetProperty("errors")[0].GetString());
        Assert.Equal(0, await factory.WithDbAsync(db => db.VinculosClientes.CountAsync(Ct)));
    }

    [Fact]
    public async Task Validacao_estrutural_na_ordem_do_Node()
    {
        async Task Erro(string json, string message, string code = "BAD_REQUEST")
        {
            var (status, body) = await PostEscopoAsync(json);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            body.AssertError(code, message);
        }

        await Erro("{}", "sourceSystem é obrigatório.");
        await Erro("[]", "sourceSystem é obrigatório.");
        await Erro("""{"sourceSystem":5}""", "sourceSystem é obrigatório.");
        await Erro("""{"sourceSystem":"X","itens":[]}""", "itens é obrigatório e não pode estar vazio.");
        await Erro($$"""{"sourceSystem":"X","itens":[{{string.Join(",", Enumerable.Repeat("{}", 501))}}]}""", "O lote excede o limite de 500 itens por chamada.");
        await Erro("""{"sourceSystem":"X","itens":[{}],"cliente":"x"}""", "cliente é obrigatório.");
        await Erro("""{"sourceSystem":"X","itens":[{}],"cliente":{}}""", "projeto é obrigatório.");
        await Erro("""{"sourceSystem":"X","itens":[{}],"cliente":{},"projeto":[]}""", "projeto.codigoProjeto e projeto.nomeProjeto são obrigatórios.");
        await Erro("""{"sourceSystem":"X","itens":[{}],"cliente":{},"projeto":{"codigoProjeto":"P"}}""", "projeto.codigoProjeto e projeto.nomeProjeto são obrigatórios.");
        // Objeto num campo de texto e quantidade que não é inteiro: 400 INVALID_JSON (convenção do ADR-012).
        await Erro(Payload(Item("IT-1", 1), cliente: """{"razaoSocial":{"x":1}}"""), "Payload JSON inválido.", "INVALID_JSON");
        await Erro(Payload(Item("IT-1", 1).Replace("\"quantidade\":1", "\"quantidade\":1.5", StringComparison.Ordinal)), "Payload JSON inválido.", "INVALID_JSON");
        Assert.Equal(0, await factory.WithDbAsync(db => db.IntegrationImports.IgnoreQueryFilters().CountAsync(Ct)));

        // Permissão integracoes:create (Operador sem a permissão): 403.
        var (forbidden, _) = await PostEscopoAsync(Payload(Item("IT-1", 1)), client: factory.ClientFor(_s.Ana, "ana", _s.Bu1));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden);
    }

    [Fact]
    public async Task Solicitante_restrito_ganha_acesso_ao_projeto_importado()
    {
        await factory.GrantAsync("Operador", true, true, false, false, "integracoes", "clientes", "vinculos_clientes");
        await factory.RestrictProjectsAsync(_s.Ana, _s.Bu1, _s.ProjetoAtivo);
        var ana = factory.ClientFor(_s.Ana, "ana", _s.Bu1);
        var (status, body) = await PostEscopoAsync(Payload(Item("IT-1", 1)), client: ana);
        Assert.Equal(HttpStatusCode.Created, status);
        var projetoId = body.GetProperty("data").GetProperty("items")[0].GetProperty("projetoId").GetInt32();
        var acesso = await factory.WithDbAsync(db => db.UserProjectAccesses.Where(a => a.UserId == _s.Ana && a.ProjetoId == projetoId).ToListAsync(Ct));
        Assert.Equal(("PROJECT_RESTRICTED", true, _s.Bu1), (Assert.Single(acesso).AccessType, acesso[0].Ativo, acesso[0].BusinessUnitId));
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "grant_project_access_integracao", Ct));
        Assert.Equal((projetoId, $$"""{"user_id":{{_s.Ana}},"business_unit_id":{{_s.Bu1}},"projeto_id":{{projetoId}}}"""), (trilha.RecordId!.Value, trilha.NewValues));
    }

    [Fact]
    public async Task Importacoes_busca_unica_no_ID_externo_sistema_de_origem_correlacao_e_descricao()
    {
        var (a, b, c) = await factory.WithDbAsync(async db =>
        {
            Domain.Integracoes.IntegrationImport Importacao(string sistema, string? externo, string? correlacao, string? descricao) => new()
            {
                BusinessUnitId = _s.Bu1, FlowType = "ESCOPO_CONTRATADO", SourceSystem = sistema, ExternalId = externo, CorrelationId = correlacao,
                Description = descricao, Status = "PROCESSADO", ReceivedAt = new DateTime(2026, 11, 30, 10, 0, 0),
            };
            var x = Importacao("CNOS", "LOTE-901", "corr-aaa", null);
            var y = Importacao("ERP-SUL", null, "corr-bbb", "Carga de fechamento");
            var z = Importacao("CNOS", "LOTE-902", null, "Reenvio manual");
            db.IntegrationImports.AddRange(x, y, z);
            await db.SaveChangesAsync(Ct);
            return (x.Id, y.Id, z.Id);
        });

        async Task<int[]> Ids(string query) => (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/integracoes/importacoes{query}")).Body
            .GetProperty("data").GetProperty("data").EnumerateArray().Select(i => i.GetProperty("id").GetInt32()).ToArray();
        Assert.Equal([a], await Ids("?search=lote-901"));      // ID externo
        Assert.Equal([b], await Ids("?search=erp-sul"));       // sistema de origem
        Assert.Equal([c, a], await Ids("?search=cnos"));
        Assert.Equal([a], await Ids("?search=CORR-AAA"));      // ID de correlação
        Assert.Equal([c], await Ids("?search=reenvio"));       // descrição
        Assert.Equal([c], await Ids("?search=lote&source_system=CNOS&external_id=902")); // junto com os filtros antigos
        Assert.Empty(await Ids("?search=nada-casa"));
        Assert.Equal(3, (await Ids("?search=%20")).Length);    // vazia = sem filtro
    }

    [Fact]
    public async Task Consultas_das_importacoes_e_dos_itens()
    {
        var (_, created) = await PostEscopoAsync(Payload(Item("IT-1", 2)), idempotencyKey: "k-1");
        var importId = created.GetProperty("data").GetProperty("importId").GetInt32();
        await PostEscopoAsync(Payload("""{"externalItemId":"IT-X","quantidade":0}""", externalId: "EXT-2"));

        var (status, body) = await SendAsync(Admin(), HttpMethod.Get, "/api/v1/integracoes/importacoes");
        Assert.Equal(HttpStatusCode.OK, status);
        var page = body.AssertSuccess("Success");
        Assert.Equal(["data", "total", "page", "pageSize"], page.Keys());
        Assert.Equal((2, 1, 20), (page.GetProperty("total").GetInt32(), page.GetProperty("page").GetInt32(), page.GetProperty("pageSize").GetInt32()));
        var first = page.GetProperty("data")[1];
        Assert.Equal(["id", "flow_type", "source_system", "external_id", "correlation_id", "status", "description", "total_items", "processed_items",
            "failed_items", "requested_by", "received_at", "processed_at", "created_at", "total_ativos_criados", "total_ciclos_criados"], first.Keys());
        Assert.Equal((importId, 2, 2), (first.GetProperty("id").GetInt32(), first.GetProperty("total_ativos_criados").GetInt32(),
            first.GetProperty("total_ciclos_criados").GetInt32()));
        first.GetProperty("received_at").AssertIsoUtc();

        async Task<int[]> Ids(string query) => (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/integracoes/importacoes{query}")).Body
            .GetProperty("data").GetProperty("data").EnumerateArray().Select(i => i.GetProperty("id").GetInt32()).ToArray();
        Assert.Equal([importId], await Ids("?status=PROCESSADO"));
        Assert.Equal([importId], await Ids("?external_id=XT-1&source_system=CNOS"));
        Assert.Equal(2, (await Ids("?data_inicio=2026-11-30&data_fim=2026-11-30")).Length);
        Assert.Empty(await Ids("?data_inicio=2026-12-01"));
        // page/pageSize (Node de 30/11, resolveIntegracaoPagination): NaN, zero e negativo = página 1 e 20 por página (antes: null e lista inteira,
        // LIMIT 0 e 500); teto de 100.
        var nan = (await SendAsync(Admin(), HttpMethod.Get, "/api/v1/integracoes/importacoes?page=x&pageSize=y")).Body.GetProperty("data");
        Assert.Equal((1, 20, 2), (nan.GetProperty("page").GetInt32(), nan.GetProperty("pageSize").GetInt32(), nan.GetProperty("data").GetArrayLength()));
        Assert.Equal(2, (await Ids("?pageSize=0")).Length);
        Assert.Equal([importId], await Ids("?page=2&pageSize=1"));
        (status, body) = await SendAsync(Admin(), HttpMethod.Get, "/api/v1/integracoes/importacoes?page=-1&pageSize=-1");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal((1, 20), (body.GetProperty("data").GetProperty("page").GetInt32(), body.GetProperty("data").GetProperty("pageSize").GetInt32()));
        var teto = (await SendAsync(Admin(), HttpMethod.Get, "/api/v1/integracoes/escopo-contratado/itens?page=99999999999&pageSize=1000")).Body.GetProperty("data");
        Assert.Equal((99999999999L, 100, 0), (teto.GetProperty("page").GetInt64(), teto.GetProperty("pageSize").GetInt32(), teto.GetProperty("data").GetArrayLength()));

        // Detalhe: parseInt da rota; 0/NaN = 400 BAD_REQUEST; inexistente = 404 NOT_FOUND.
        (status, body) = await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/integracoes/importacoes/{importId}abc");
        Assert.Equal(HttpStatusCode.OK, status);
        var detail = body.AssertSuccess("Success");
        Assert.Equal(["id", "flow_type", "source_system", "external_id", "correlation_id", "idempotency_key", "status", "description", "total_items",
            "processed_items", "failed_items", "requested_by", "received_at", "processed_at", "created_at"], detail.Keys());
        Assert.Equal("k-1", detail.GetProperty("idempotency_key").GetString());
        foreach (var id in new[] { "0", "abc" })
            (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/integracoes/importacoes/{id}")).Body.AssertError("BAD_REQUEST", "ID inválido.");
        var (notFound, nf) = await SendAsync(Admin(), HttpMethod.Get, "/api/v1/integracoes/importacoes/999");
        Assert.Equal(HttpStatusCode.NotFound, notFound);
        nf.AssertError("NOT_FOUND", "Importação não encontrada.");
        // Outra BU não enxerga a importação.
        await factory.GrantAdminAsync("clientes");
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(factory.ClientFor(_s.Admin, "admin", _s.Bu2), HttpMethod.Get, $"/api/v1/integracoes/importacoes/{importId}")).Status);

        // Itens do escopo.
        (status, body) = await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/integracoes/escopo-contratado/itens?import_id={importId}");
        var itens = body.AssertSuccess("Success");
        var linha = Assert.Single(itens.GetProperty("data").EnumerateArray());
        Assert.Equal(["id", "integration_import_id", "external_item_id", "cliente_id", "projeto_id", "contrato_id", "modelo_ativo_id",
            "fabricante_id", "tipo_ativo_id", "tecnologia_id", "part_number", "codigo_terceiros_modelo", "quantidade_contratada", "quantidade_implantada",
            "quantidade_pendente", "status", "observacao", "error_message", "created_at", "cliente_nome", "nome_projeto", "codigo_projeto", "numero_contrato",
            "loja_codigo_terceiros", "loja_nome_fantasia", "cidade", "uf", "modelo_nome", "modelo_part_number", "fabricante_nome", "tipo_ativo_nome",
            "tecnologia_nome", "ativos_count", "ciclos_count"], linha.Keys()); // AJ-API-01: a loja no lugar da Localidade
        Assert.Equal(("000244/04", "Loja Centro", "Campinas", "SP"), (linha.GetProperty("loja_codigo_terceiros").GetString(),
            linha.GetProperty("loja_nome_fantasia").GetString(), linha.GetProperty("cidade").GetString(), linha.GetProperty("uf").GetString()));
        Assert.Equal(("Cliente Integrado", "Latitude 5440", "Dell", 2, 2), (linha.GetProperty("cliente_nome").GetString(), linha.GetProperty("modelo_nome").GetString(),
            linha.GetProperty("fabricante_nome").GetString(), linha.GetProperty("ativos_count").GetInt32(), linha.GetProperty("ciclos_count").GetInt32()));
        async Task<int> CountItens(string query) => (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/integracoes/escopo-contratado/itens{query}")).Body
            .GetProperty("data").GetProperty("total").GetInt32();
        Assert.Equal(2, await CountItens(""));
        Assert.Equal(1, await CountItens("?status=ERRO"));
        Assert.Equal(1, await CountItens("?search=Latitude"));
        Assert.Equal(2, await CountItens("?import_id=abc")); // NaN = sem filtro
        Assert.Equal(0, await CountItens("?import_id=1.5")); // nunca casa com a coluna inteira
    }

    [Fact]
    public async Task Diagnostico_e_reparo_da_importacao()
    {
        await factory.GrantAsync("Operador", true, true, false, false, "integracoes", "clientes", "vinculos_clientes");
        var (_, created) = await PostEscopoAsync(Payload(Item("IT-1", 2)), client: factory.ClientFor(_s.Ana, "ana", _s.Bu1));
        var importId = created.GetProperty("data").GetProperty("importId").GetInt32();

        // Um ativo some (exclusão lógica) e a solicitante passa a ter acesso restrito sem o projeto importado.
        await factory.WithDbAsync(async db =>
        {
            (await db.Ativos.IgnoreQueryFilters().OrderBy(a => a.Id).LastAsync(Ct)).DeletedAt = new DateTime(2026, 11, 30, 23, 0, 0);
            return await db.SaveChangesAsync(Ct);
        });
        await factory.RestrictProjectsAsync(_s.Ana, _s.Bu1, _s.ProjetoAtivo);

        var (status, body) = await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/integracoes/importacoes/{importId}/diagnostico");
        Assert.Equal(HttpStatusCode.OK, status);
        var diag = body.AssertSuccess("Success");
        Assert.Equal(["importacao", "kpis", "alertas", "itens"], diag.Keys());
        Assert.Equal(["id", "flow_type", "source_system", "external_id", "status", "total_items", "processed_items", "failed_items", "received_at",
            "processed_at", "requested_by"], diag.GetProperty("importacao").Keys());
        Assert.Equal("""{"totalAtivos":1,"totalCiclos":2,"itensSemAtivos":1,"itensSemCliente":0,"ciclosSemFkPopulada":0}""",
            diag.GetProperty("kpis").GetRawText());
        var alertas = diag.GetProperty("alertas");
        Assert.Equal(["ATIVOS_FALTANDO", "PROJETO_INACESSIVEL_AO_SOLICITANTE"], alertas.EnumerateArray().Select(a => a.GetProperty("tipo").GetString()));
        Assert.Equal(["tipo", "itemId", "externalItemId", "detalhe"], alertas[0].Keys());
        Assert.Equal("Contratado: 2, Criados: 1", alertas[0].GetProperty("detalhe").GetString());
        Assert.Equal(["tipo", "projetoId", "detalhe"], alertas[1].Keys());
        Assert.Equal(["id", "external_item_id", "status", "error_message", "cliente_id", "projeto_id", "contrato_id", "modelo_ativo_id",
            "quantidade_contratada", "quantidade_implantada", "quantidade_pendente", "cliente_nome", "nome_projeto", "loja_codigo_terceiros",
            "loja_nome_fantasia", "modelo_nome", "ativos_count", "ciclos_count", "ciclos_sem_cliente"], diag.GetProperty("itens")[0].Keys());

        // Reparo: o ativo e o ciclo que faltam, o item VALIDADO e o acesso da solicitante ao projeto.
        (status, body) = await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/integracoes/importacoes/{importId}/reparar");
        Assert.Equal(HttpStatusCode.OK, status);
        var reparo = body.AssertSuccess("Success");
        Assert.Equal($$"""{"importId":{{importId}},"reparados":1,"accessGranted":1,"erros":[]}""", reparo.GetRawText());
        var novo = await factory.WithDbAsync(db => db.Ativos.Where(a => a.IntegrationImportId == importId).OrderBy(a => a.Id).LastAsync(Ct));
        Assert.Equal("Ativo pendente - Latitude 5440 - reparo - 002/002", novo.Descricao);
        var cicloNovo = await factory.WithDbAsync(db => db.BaseInstaladaCiclos.SingleAsync(c => c.AtivoId == novo.Id, Ct));
        Assert.Equal(($"Criado por reparo. ImportId: {importId}.", "BI-2026-000003", "PENDENTE"), (cicloNovo.Observacao, cicloNovo.CicloCodigo, cicloNovo.Status));
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.NewValues != null && a.NewValues.Contains("\"reparo\":true")).OrderBy(a => a.Id)
            .Select(a => a.Action + " " + a.NewValues).ToListAsync(Ct));
        Assert.Equal(["criacao_ativo_integracao {\"descricao\":\"Ativo pendente - Latitude 5440 - reparo - 002/002\",\"reparo\":true}",
            "criacao_ciclo_integracao {\"status\":\"PENDENTE\",\"reparo\":true}"], trilha);
        // Item 89 (Node de 30/11): o reparo grava os eventos *.criado_pendente_por_integracao e ciclos_pendentes_criados, com reparo: true.
        var eventosReparo = await factory.WithDbAsync(db => db.DomainEvents.Where(e => e.PayloadJson!.Contains("\"reparo\":true")).OrderBy(e => e.Id)
            .ToListAsync(Ct));
        Assert.Equal(["ativo.criado_pendente_por_integracao", "ciclo.criado_pendente_por_integracao", "integracao.escopo_contratado_ciclos_pendentes_criados"],
            eventosReparo.Select(e => e.EventType));
        var dataAtivo = JsonDocument.Parse(eventosReparo[0].PayloadJson!).RootElement.GetProperty("data");
        Assert.Equal((importId, 2, 2), (dataAtivo.GetProperty("importId").GetInt32(), dataAtivo.GetProperty("seq").GetInt32(), dataAtivo.GetProperty("total").GetInt32()));
        Assert.Equal(novo.Id, eventosReparo[0].AggregateId!.Value);
        var dataResumo = JsonDocument.Parse(eventosReparo[2].PayloadJson!).RootElement.GetProperty("data");
        Assert.Equal((1, 1), (dataResumo.GetProperty("ciclosCreated").GetInt32(), dataResumo.GetProperty("ativosCreated").GetInt32()));
        Assert.True(await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == "grant_project_access_reparo" && a.ActorUserId == _s.Admin, Ct)));
        var projetoImportado = created.GetProperty("data").GetProperty("items")[0].GetProperty("projetoId").GetInt32();
        Assert.True(await factory.WithDbAsync(db => db.UserProjectAccesses.AnyAsync(a => a.UserId == _s.Ana && a.ProjetoId == projetoImportado && a.Ativo, Ct)));

        // Nada a reparar: zero; ignorada por idempotência = 400; inexistente = 404; id 0 = 400.
        (status, body) = await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/integracoes/importacoes/{importId}/reparar");
        Assert.Equal($$"""{"importId":{{importId}},"reparados":0,"accessGranted":0,"erros":[]}""", body.GetProperty("data").GetRawText());
        await factory.WithDbAsync(async db =>
        {
            (await db.IntegrationImports.IgnoreQueryFilters().SingleAsync(i => i.Id == importId, Ct)).Status = "IGNORADO_POR_IDEMPOTENCIA";
            return await db.SaveChangesAsync(Ct);
        });
        (status, body) = await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/integracoes/importacoes/{importId}/reparar");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        body.AssertError("VALIDATION_ERROR", "Importações ignoradas por idempotência não podem ser reparadas.");
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(Admin(), HttpMethod.Post, "/api/v1/integracoes/importacoes/999/reparar")).Status);
        (await SendAsync(Admin(), HttpMethod.Post, "/api/v1/integracoes/importacoes/0/reparar")).Body.AssertError("BAD_REQUEST", "ID inválido.");
    }

    // ── Etapa 10a: alinhamento às correções do Node de 30/11 (itens 81 a 90 da seção 6) ─────────────────────────────

    /// <summary>Gerador do código do ciclo que falha (falha técnica no meio do item, depois do ativo e da trilha/eventos acumulados).</summary>
    private sealed class FailingCicloCodigoGenerator : Techub.BaseInstalada.Application.Ciclos.ICicloCodigoGenerator
    {
        public Task<long> NextNumberAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Table 'base.base_instalada_ciclos' doesn't exist");
    }

    [Fact]
    public async Task Item_81_item_desfeito_nao_deixa_trilha_nem_eventos_do_item()
    {
        await using var failing = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            foreach (var d in services.Where(d => d.ServiceType == typeof(Techub.BaseInstalada.Application.Ciclos.ICicloCodigoGenerator)).ToList())
                services.Remove(d);
            services.AddScoped<Techub.BaseInstalada.Application.Ciclos.ICicloCodigoGenerator, FailingCicloCodigoGenerator>();
        }));
        var client = failing.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", factory.TokenFor(_s.Admin, "admin", _s.Bu1));

        var (status, body) = await PostEscopoAsync(Payload(Item("IT-1", 1)), client: client);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        var item = body.AssertSuccess("Escopo contratado processado com sucesso.").GetProperty("items")[0];
        Assert.Equal("""{"externalItemId":"IT-1","status":"ERRO","action":"REJECTED","errors":["Erro inesperado no processamento do item."]}""", item.GetRawText());

        // A trilha e os eventos do item iam pela transação do item: desfeito o item, nada deles fica (no SQL Server os registros também somem — suíte
        // Techub.BaseInstalada.SqlServer.Tests). Ficam só os da importação.
        var tipos = await EventTypesAsync();
        Assert.Equal(["integracao.escopo_contratado_recebido", "integracao.escopo_contratado_processado_com_erros"], tipos);
        Assert.Empty(await AuditActionsAsync());
        var log = await factory.WithDbAsync(db => db.IntegrationLogs.SingleAsync(Ct));
        Assert.Equal(("ERRO", 422), (log.Status, log.HttpStatus!.Value));
    }

    [Fact]
    public async Task Item_82_reenvio_de_importacao_com_erros_nao_recria_o_que_ja_tinha_dado_certo()
    {
        var invalido = """{"externalItemId":"IT-2","loja":{"codigoTerceiros":"244/4"},"fabricante":{"nome":"Dell"},"tipoAtivo":{"nome":"Notebook"},"modelo":{"nome":"M"},"quantidade":0}""";
        var (status, first) = await PostEscopoAsync(Payload(Item("IT-1", 2) + "," + invalido));
        Assert.Equal(HttpStatusCode.MultiStatus, status);
        var primeiraImportacao = first.GetProperty("data").GetProperty("importId").GetInt32();

        // Mesmo lote (sistema + id externo), agora com o IT-2 válido: o IT-1 VALIDADO da importação anterior é atualizado (sem ativo novo); o IT-2,
        // que tinha dado ERRO, é processado de novo.
        (status, var second) = await PostEscopoAsync(Payload(Item("IT-1", 2) + "," + Item("IT-2", 1, modelo: "Latitude 7440")));
        Assert.Equal(HttpStatusCode.Created, status);
        var items = second.GetProperty("data").GetProperty("items");
        Assert.Equal(("UPDATED", 0, 0, "CREATED", 1), (items[0].GetProperty("action").GetString(), items[0].GetProperty("ativosCreated").GetInt32(),
            items[0].GetProperty("ciclosCreated").GetInt32(), items[1].GetProperty("action").GetString(), items[1].GetProperty("ativosCreated").GetInt32()));
        Assert.Equal(3, await factory.WithDbAsync(db => db.Ativos.CountAsync(Ct)));
        var it1 = await factory.WithDbAsync(db => db.EscopoContratadoItens.Where(i => i.ExternalItemId == "IT-1").ToListAsync(Ct));
        // Item 107 (Node de 30/11): o mesmo item (sem duplicar), atualizado e passado para a importação atual — diagnóstico, reparo, contagens e
        // escopo por projeto da importação nova o enxergam.
        var segundaImportacao = second.GetProperty("data").GetProperty("importId").GetInt32();
        Assert.NotEqual(primeiraImportacao, segundaImportacao);
        Assert.Equal(segundaImportacao, Assert.Single(it1).IntegrationImportId);
        Assert.Contains("integracao.escopo_contratado_item_atualizado", await EventTypesAsync());

        // Pela chave de idempotência também (outro id externo); item com ERRO não casa.
        (status, var third) = await PostEscopoAsync(Payload(Item("IT-9", 1), externalId: "EXT-K"), idempotencyKey: "k-82");
        Assert.Equal(HttpStatusCode.Created, status);
        var terceira = third.GetProperty("data").GetProperty("importId").GetInt32();
        await factory.WithDbAsync(async db =>
        {
            (await db.IntegrationImports.SingleAsync(i => i.Id == terceira, Ct)).Status = "PROCESSADO_COM_ERROS";
            return await db.SaveChangesAsync(Ct);
        });
        (status, var fourth) = await PostEscopoAsync(Payload(Item("IT-9", 1), externalId: "EXT-K2"), idempotencyKey: "k-82");
        Assert.Equal((HttpStatusCode.Created, "UPDATED"), (status, fourth.GetProperty("data").GetProperty("items")[0].GetProperty("action").GetString()));
    }

    [Fact]
    public async Task Item_86_reenvio_idempotente_responde_os_ids_da_primeira_resposta()
    {
        var (status, first) = await PostEscopoAsync(Payload(Item("12345678901", 1), externalId: "1234567890"));
        Assert.Equal(HttpStatusCode.Created, status);
        var importId = first.GetProperty("data").GetProperty("importId").GetInt32();
        var stored = await factory.WithDbAsync(db => db.IntegrationImports.SingleAsync(Ct));
        Assert.Contains("\"externalId\":\"1234567890\"", stored.ResultJson);        // sem máscara (antes "********90")
        Assert.Contains("\"externalItemId\":\"12345678901\"", stored.ResultJson);   // antes "*********01"

        var (replayStatus, replay) = await PostEscopoAsync(Payload(Item("12345678901", 1), externalId: "1234567890"));
        Assert.Equal(HttpStatusCode.OK, replayStatus);
        var data = replay.GetProperty("data");
        Assert.Equal((importId, "IGNORADO_POR_IDEMPOTENCIA", "1234567890", "12345678901"), (data.GetProperty("importId").GetInt32(),
            data.GetProperty("status").GetString(), data.GetProperty("externalId").GetString(), data.GetProperty("items")[0].GetProperty("externalItemId").GetString()));

        // Importação gravada antes da correção (result_json todo mascarado): os ids saem das colunas da importação e dos itens.
        await factory.WithDbAsync(async db =>
        {
            var row = await db.IntegrationImports.SingleAsync(Ct);
            row.ResultJson = Techub.Core.Application.Security.SensitiveDataMasker.MaskToJson(System.Text.Json.Nodes.JsonNode.Parse(row.ResultJson!));
            return await db.SaveChangesAsync(Ct);
        });
        Assert.Contains("*********01", (await factory.WithDbAsync(db => db.IntegrationImports.SingleAsync(Ct))).ResultJson);
        (_, replay) = await PostEscopoAsync(Payload(Item("12345678901", 1), externalId: "1234567890"));
        data = replay.GetProperty("data");
        Assert.Equal(("1234567890", "12345678901"), (data.GetProperty("externalId").GetString(), data.GetProperty("items")[0].GetProperty("externalItemId").GetString()));
    }

    [Fact]
    public async Task Item_89_reparo_usa_so_o_modelo_da_BU_nao_excluido()
    {
        var (_, created) = await PostEscopoAsync(Payload(Item("IT-1", 2)));
        var importId = created.GetProperty("data").GetProperty("importId").GetInt32();
        var modeloId = created.GetProperty("data").GetProperty("items")[0].GetProperty("modeloAtivoId").GetInt32();
        await factory.WithDbAsync(async db =>
        {
            (await db.Ativos.IgnoreQueryFilters().OrderBy(a => a.Id).LastAsync(Ct)).DeletedAt = new DateTime(2026, 11, 30, 23, 0, 0);
            (await db.ModelosAtivo.IgnoreQueryFilters().SingleAsync(m => m.Id == modeloId, Ct)).DeletedAt = new DateTime(2026, 11, 30, 23, 0, 0);
            return await db.SaveChangesAsync(Ct);
        });
        var eventosAntes = (await EventTypesAsync()).Count;

        var (status, body) = await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/integracoes/importacoes/{importId}/reparar");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal($$"""{"importId":{{importId}},"reparados":0,"accessGranted":0,"erros":["Item IT-1: Modelo {{modeloId}} não encontrado"]}""",
            body.GetProperty("data").GetRawText());
        Assert.Equal(1, await factory.WithDbAsync(db => db.Ativos.CountAsync(Ct)));
        Assert.Equal(eventosAntes, (await EventTypesAsync()).Count);
    }

    [Fact]
    public async Task Item_90_consultas_e_reparo_com_o_escopo_por_projeto()
    {
        // Importação do admin num projeto novo (fora do acesso da Ana) e outra só com item recusado (sem projeto: não restringe).
        var (_, created) = await PostEscopoAsync(Payload(Item("IT-1", 1)));
        var importId = created.GetProperty("data").GetProperty("importId").GetInt32();
        var (_, rejected) = await PostEscopoAsync(Payload("""{"externalItemId":"IT-X","quantidade":0}""", externalId: "EXT-2"));
        var rejectedId = rejected.GetProperty("data").GetProperty("importId").GetInt32();

        await factory.GrantAsync("Operador", true, true, false, false, "integracoes");
        await factory.RestrictProjectsAsync(_s.Ana, _s.Bu1, _s.ProjetoAtivo);
        var ana = factory.ClientFor(_s.Ana, "ana", _s.Bu1);

        var lista = (await SendAsync(ana, HttpMethod.Get, "/api/v1/integracoes/importacoes")).Body.GetProperty("data");
        Assert.Equal([rejectedId], lista.GetProperty("data").EnumerateArray().Select(i => i.GetProperty("id").GetInt32()));
        Assert.Equal(1, lista.GetProperty("total").GetInt32());
        var itens = (await SendAsync(ana, HttpMethod.Get, "/api/v1/integracoes/escopo-contratado/itens")).Body.GetProperty("data");
        Assert.Equal(["IT-X"], itens.GetProperty("data").EnumerateArray().Select(i => i.GetProperty("external_item_id").GetString()));

        foreach (var (method, url) in new[]
                 {
                     (HttpMethod.Get, $"/api/v1/integracoes/importacoes/{importId}"), (HttpMethod.Get, $"/api/v1/integracoes/importacoes/{importId}/diagnostico"),
                     (HttpMethod.Post, $"/api/v1/integracoes/importacoes/{importId}/reparar"),
                 })
        {
            var (status, body) = await SendAsync(ana, method, url);
            Assert.Equal(HttpStatusCode.Forbidden, status);
            body.AssertError("FORBIDDEN", "Acesso não autorizado a esta importação.");
        }
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(ana, HttpMethod.Get, $"/api/v1/integracoes/importacoes/{rejectedId}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(ana, HttpMethod.Get, "/api/v1/integracoes/importacoes/999")).Status); // 404 antes do 403

        // Com o projeto importado liberado: vê tudo. O acesso à BU inteira (admin) nunca foi restrito.
        var projetoImportado = created.GetProperty("data").GetProperty("items")[0].GetProperty("projetoId").GetInt32();
        await factory.WithDbAsync(async db =>
        {
            db.UserProjectAccesses.Add(new UserProjectAccess { UserId = _s.Ana, BusinessUnitId = _s.Bu1, ProjetoId = projetoImportado, AccessType = "PROJECT_RESTRICTED" });
            return await db.SaveChangesAsync(Ct);
        });
        Assert.Equal(2, (await SendAsync(ana, HttpMethod.Get, "/api/v1/integracoes/importacoes")).Body.GetProperty("data").GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(ana, HttpMethod.Get, $"/api/v1/integracoes/importacoes/{importId}/diagnostico")).Status);
        Assert.Equal(2, (await SendAsync(Admin(), HttpMethod.Get, "/api/v1/integracoes/importacoes")).Body.GetProperty("data").GetProperty("total").GetInt32());

        // Acesso restrito sem nenhum projeto liberado: listas vazias e 403 no detalhe.
        await factory.RestrictProjectsAsync(_s.Felipe, _s.Bu1);
        var felipe = factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1);
        Assert.Equal("""{"data":[],"total":0,"page":1,"pageSize":20}""",
            (await SendAsync(felipe, HttpMethod.Get, "/api/v1/integracoes/importacoes")).Body.GetProperty("data").GetRawText());
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(felipe, HttpMethod.Get, $"/api/v1/integracoes/importacoes/{rejectedId}")).Status);
    }
}
