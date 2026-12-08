using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Contratos;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B11 — ABI-13: o Contrato pai do Aditivo (campo, opções, mudança de tipo, trava, auditoria e eventos), o ciclo sempre no Contrato de origem com o
/// Aditivo opcional, o Dossiê com os Aditivos, o estado operacional com o Contrato e o Aditivo, e os dados antigos (filtro, aviso, painel e a conversão
/// que roda de novo quando o Contrato pai é informado).
/// </summary>
public sealed class AditivoContratoPaiB11ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;
    private int _ct1, _ct2, _cancelado;

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        await factory.GrantAdminAsync("contratos", "base_instalada", "vinculos_clientes");
        _ct1 = _s.Base.Contrato; // CT-001, Projeto Ativo
        (_ct2, _cancelado) = await factory.WithDbAsync(async db =>
        {
            var ct2 = new Contrato { BusinessUnitId = _s.Base.Bu1, ProjetoId = _s.Base.ProjetoAtivo, NumeroContrato = "CT-002" };
            var cancelado = new Contrato
            {
                BusinessUnitId = _s.Base.Bu1, ProjetoId = _s.Base.ProjetoAtivo, NumeroContrato = "CT-CANC", Status = ContratoStatus.Cancelado,
                DeletedAt = new DateTime(2026, 5, 1),
            };
            db.Contratos.AddRange(ct2, cancelado);
            await db.SaveChangesAsync(Ct);
            return (ct2.Id, cancelado.Id);
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

    private async Task<JsonElement> SendAsync(HttpMethod method, string url, object? body, HttpStatusCode status)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null) request.Content = Http.Body(body as string ?? JsonSerializer.Serialize(body));
        var response = await Admin().SendAsync(request, Ct);
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    private async Task<int> AditivoAsync(string numero, int pai) =>
        (await SendAsync(HttpMethod.Post, "/api/v1/contratos", new { projeto_id = _s.Base.ProjetoAtivo, numero_contrato = numero, tipo = "ADITIVO", contrato_pai_id = pai },
            HttpStatusCode.Created)).GetProperty("data").GetProperty("id").GetInt32();

    private Task<int> CicloAsync(string codigo, int ativo, Action<BaseInstaladaCiclo>? configure = null) =>
        CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, codigo, ativo, c =>
        {
            c.ClienteId = _s.Cliente;
            c.ProjetoId = _s.Base.ProjetoAtivo;
            c.ContratoId = _ct1;
            configure?.Invoke(c);
        });

    private Task<Contrato> ContratoAsync(int id) => factory.WithDbAsync(db => db.Contratos.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == id, Ct));

    // ── 1. Campo ─────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA1_campo_contrato_pai_obrigatorio_no_aditivo_com_as_opcoes_do_projeto()
    {
        var url = "/api/v1/contratos";
        var semPai = await SendAsync(HttpMethod.Post, url, new { projeto_id = _s.Base.ProjetoAtivo, numero_contrato = "AD-X", tipo = "ADITIVO" }, HttpStatusCode.BadRequest);
        Assert.Equal("contrato_pai_id", semPai.AssertError("VALIDATION_ERROR", "Contrato pai é obrigatório para o Aditivo.").GetProperty("details")[0]
            .GetProperty("field").GetString());
        const string invalido = "O Contrato pai precisa ser um Contrato do tipo Contrato do mesmo Projeto, que não esteja Cancelado.";
        foreach (var pai in new[] { _s.ContratoOutroProjeto, _cancelado, 999999 })
            (await SendAsync(HttpMethod.Post, url, new { projeto_id = _s.Base.ProjetoAtivo, numero_contrato = "AD-X", tipo = "ADITIVO", contrato_pai_id = pai },
                HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", invalido);

        var ad1 = await AditivoAsync("AD1", _ct1);
        (await SendAsync(HttpMethod.Post, url, new { projeto_id = _s.Base.ProjetoAtivo, numero_contrato = "AD-X", tipo = "ADITIVO", contrato_pai_id = ad1 },
            HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", invalido); // um Aditivo não é Contrato pai

        // Opções: os Contratos do tipo Contrato do Projeto, sem os Cancelados (nem os Aditivos).
        var opcoes = (await SendAsync(HttpMethod.Get, $"/api/v1/contratos/opcoes-contrato-pai?projeto_id={_s.Base.ProjetoAtivo}", null, HttpStatusCode.OK))
            .AssertSuccess("Opções de Contrato pai.");
        Assert.Equal(["CT-001", "CT-002"], opcoes.EnumerateArray().Select(o => o.GetProperty("numero_contrato").GetString()));
        Assert.Equal(["id", "numero_contrato", "status", "descricao"], opcoes[0].Keys());

        // O Aditivo mostra o número do Contrato pai; o Contrato não tem o campo (o enviado é ignorado).
        var detalhe = (await SendAsync(HttpMethod.Get, $"{url}/{ad1}", null, HttpStatusCode.OK)).AssertSuccess("Contrato encontrado.");
        Assert.Equal((_ct1, "CT-001", JsonValueKind.Null), (detalhe.GetProperty("contrato_pai_id").GetInt32(), detalhe.GetProperty("numero_contrato_pai").GetString(),
            detalhe.GetProperty("aviso").ValueKind));
        var contrato = (await SendAsync(HttpMethod.Post, url, new { projeto_id = _s.Base.ProjetoAtivo, numero_contrato = "CT-003", tipo = "CONTRATO", contrato_pai_id = _ct1 },
            HttpStatusCode.Created)).GetProperty("data").GetProperty("id").GetInt32();
        Assert.Null((await ContratoAsync(contrato)).ContratoPaiId);

        // De Aditivo (sem ciclo) para Contrato: o Contrato pai é limpo, e a auditoria registra a mudança.
        (await SendAsync(HttpMethod.Patch, $"{url}/{ad1}", new { tipo = "CONTRATO" }, HttpStatusCode.OK)).AssertSuccess("Contrato atualizado com sucesso.");
        Assert.Equal((ContratoTipo.Contrato, (int?)null), ((await ContratoAsync(ad1)).Tipo, (await ContratoAsync(ad1)).ContratoPaiId));
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "edicao_contrato" && a.RecordId == ad1, Ct));
        Assert.Contains($"\"contrato_pai_id\":{_ct1}", trilha.OldValues, StringComparison.Ordinal);
        Assert.Equal("""{"tipo":"CONTRATO","contrato_pai_id":null}""", trilha.NewValues);
        // De Contrato para Aditivo, o Contrato pai passa a ser obrigatório.
        (await SendAsync(HttpMethod.Patch, $"{url}/{contrato}", new { tipo = "ADITIVO" }, HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Contrato pai é obrigatório para o Aditivo.");
    }

    [Fact]
    public async Task CA1_trava_do_tipo_e_do_contrato_pai_lista_o_que_esta_ligado()
    {
        // CT2 com ciclo: mudar para Aditivo é recusado, com a lista dos ciclos.
        await CicloAsync("BI-2026-000701", _s.Ativo1, c => c.ContratoId = _ct2);
        var ct2 = await SendAsync(HttpMethod.Patch, $"/api/v1/contratos/{_ct2}", new { tipo = "ADITIVO", contrato_pai_id = _ct1 }, HttpStatusCode.Conflict);
        var erro = ct2.AssertError("CONTRATO_COM_LIGACOES", "O tipo e o Contrato pai não podem mudar: o registro tem o ciclo BI-2026-000701.");
        Assert.Equal("""[{"code":"CICLO","ciclo_codigo":"BI-2026-000701"}]""", erro.GetProperty("details").GetRawText());
        Assert.True((await SendAsync(HttpMethod.Get, $"/api/v1/contratos/{_ct2}", null, HttpStatusCode.OK)).GetProperty("data").GetProperty("tipo_bloqueado").GetBoolean());

        // AD1 indicado num ciclo: trocar o Contrato pai é recusado, com o ciclo.
        var ad1 = await AditivoAsync("AD1", _ct1);
        await CicloAsync("BI-2026-000702", _s.Ativo2, c => c.AditivoId = ad1);
        (await SendAsync(HttpMethod.Patch, $"/api/v1/contratos/{ad1}", new { contrato_pai_id = _ct2 }, HttpStatusCode.Conflict))
            .AssertError("CONTRATO_COM_LIGACOES", "O tipo e o Contrato pai não podem mudar: o registro tem o ciclo BI-2026-000702.");
        Assert.Equal(_ct1, (await ContratoAsync(ad1)).ContratoPaiId);

        // CT1 com Aditivo ligado (e Vínculo de Cliente): o tipo não muda.
        await factory.WithDbAsync(async db =>
        {
            db.VinculosClientes.Add(Domain.Clientes.VinculoCliente.Create(_s.Base.Bu1, _s.Cliente, _s.Base.ProjetoAtivo, _ct1, new DateTime(2026, 1, 1), null));
            return await db.SaveChangesAsync(Ct);
        });
        (await SendAsync(HttpMethod.Patch, $"/api/v1/contratos/{_ct1}", new { tipo = "ADITIVO", contrato_pai_id = _ct2 }, HttpStatusCode.Conflict))
            .AssertError("CONTRATO_COM_LIGACOES", "O tipo e o Contrato pai não podem mudar: o registro tem o ciclo BI-2026-000702, 1 Vínculo de Cliente, o Aditivo AD1.");

        // Mudanças de outros campos continuam livres.
        (await SendAsync(HttpMethod.Patch, $"/api/v1/contratos/{ad1}", new { descricao = "Ampliação" }, HttpStatusCode.OK)).AssertSuccess("Contrato atualizado com sucesso.");
    }

    [Fact]
    public async Task CA1_e_CA4_aditivo_antigo_sem_pai_tem_aviso_filtro_painel_e_o_primeiro_preenchimento_converte_os_ciclos()
    {
        var antigo = await factory.WithDbAsync(async db =>
        {
            var a = new Contrato { BusinessUnitId = _s.Base.Bu1, ProjetoId = _s.Base.ProjetoAtivo, NumeroContrato = "AD-OLD", Tipo = ContratoTipo.Aditivo };
            db.Contratos.Add(a);
            await db.SaveChangesAsync(Ct);
            return a.Id;
        });
        var ciclo = await CicloAsync("BI-2026-000801", _s.Ativo1, c => c.ContratoId = antigo);

        // Filtro "Aditivo sem Contrato pai", com o aviso.
        var lista = (await SendAsync(HttpMethod.Get, "/api/v1/contratos?sem_contrato_pai=1", null, HttpStatusCode.OK)).AssertSuccess("Contratos listados com sucesso.");
        var linha = Assert.Single(lista.GetProperty("data").EnumerateArray());
        Assert.Equal(("AD-OLD", "Contrato pai obrigatório para a integração com o OE"), (linha.GetProperty("numero_contrato").GetString(),
            linha.GetProperty("aviso").GetString()));
        // Painel do ciclo desse Aditivo.
        var painel = (await SendAsync(HttpMethod.Get, $"/api/v1/base-instalada/{ciclo}/conferencia-oe", null, HttpStatusCode.OK)).GetProperty("data");
        var ponto = Assert.Single(painel.GetProperty("pendencias").EnumerateArray(), p => p.GetProperty("codigo").GetString() == "ADITIVO_SEM_CONTRATO_PAI");
        Assert.Equal("Aditivo sem Contrato pai", ponto.GetProperty("verificacao").GetString());
        Assert.Equal($$"""{"tipo":"contrato","id":{{antigo}},"projeto_id":null}""", ponto.GetProperty("link").GetRawText());

        // O primeiro preenchimento do Contrato pai é aceito mesmo com ciclo, e a conversão roda de novo para este Aditivo.
        (await SendAsync(HttpMethod.Patch, $"/api/v1/contratos/{antigo}", new { contrato_pai_id = _ct1 }, HttpStatusCode.OK)).AssertSuccess("Contrato atualizado com sucesso.");
        var convertido = await CicloTestData.CicloAsync(factory, ciclo);
        Assert.Equal(((int?)_ct1, (int?)antigo, 2), (convertido.ContratoId, convertido.AditivoId, convertido.Version));
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "conversao_ciclo_aditivo", Ct));
        Assert.Equal((ciclo, $$"""{"contrato_id":{{antigo}},"aditivo_id":null}"""), (trilha.RecordId!.Value, trilha.OldValues));
        var evento = (await CicloTestData.EventsAsync(factory)).Single(e => e.Type == "ciclo.alterado");
        Assert.Equal(("CT-001", "AD-OLD"), (evento.Data["estadoOperacional"]!["vinculos"]!["numeroContrato"]!.GetValue<string>(),
            evento.Data["estadoOperacional"]!["vinculos"]!["numeroAditivo"]!.GetValue<string>()));
        Assert.Empty((await SendAsync(HttpMethod.Get, "/api/v1/contratos?sem_contrato_pai=1", null, HttpStatusCode.OK)).GetProperty("data").GetProperty("data").EnumerateArray());
        Assert.DoesNotContain((await SendAsync(HttpMethod.Get, $"/api/v1/base-instalada/{ciclo}/conferencia-oe", null, HttpStatusCode.OK))
            .GetProperty("data").GetProperty("pendencias").EnumerateArray(), p => p.GetProperty("codigo").GetString() == "ADITIVO_SEM_CONTRATO_PAI");
    }

    // ── 2. Exibição e eventos ────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA2_dossie_do_contrato_mostra_os_aditivos_e_o_estado_traz_o_contrato_e_o_aditivo()
    {
        var ad1 = await AditivoAsync("AD1", _ct1);
        await AditivoAsync("AD-OUTRO", _ct2);

        var dossie = await Admin().GetAsync($"/api/v1/contratos/{_ct1}/dossie", Ct);
        var aditivos = (await dossie.JsonAsync()).GetProperty("data").GetProperty("aditivos");
        Assert.Equal(["AD1"], aditivos.EnumerateArray().Select(a => a.GetProperty("numero_contrato").GetString()));
        Assert.Equal(["id", "numero_contrato", "status", "descricao", "data_inicio", "data_fim"], aditivos[0].Keys());

        var criado = await SendAsync(HttpMethod.Post, "/api/v1/base-instalada", new
        {
            ativo_id = _s.Ativo1, monitoramento = "SIM", projeto_id = _s.Base.ProjetoAtivo, contrato_id = _ct1, aditivo_id = ad1,
        }, HttpStatusCode.Created);
        var id = criado.GetProperty("data").GetProperty("id").GetInt32();
        Assert.Equal(ad1, (await CicloTestData.CicloAsync(factory, id)).AditivoId);
        var estado = (await CicloTestData.EventsAsync(factory)).Single(e => e.Type == "ciclo.criado").Data["estadoOperacional"]!;
        Assert.Equal(("CT-001", "AD1"), (estado["vinculos"]!["numeroContrato"]!.GetValue<string>(), estado["vinculos"]!["numeroAditivo"]!.GetValue<string>()));
        Assert.Equal($$"""{"id":{{ad1}},"numero":"AD1","tipo":"ADITIVO"}""", estado["cadastros"]!["aditivo"]!.ToJsonString());
        Assert.Equal("CT-001", estado["cadastros"]!["contrato"]!["numero"]!.GetValue<string>());
        // O detalhe do ciclo mostra o Aditivo.
        var detalhe = (await SendAsync(HttpMethod.Get, $"/api/v1/base-instalada/{id}", null, HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal((ad1, "AD1"), (detalhe.GetProperty("aditivo_id").GetInt32(), detalhe.GetProperty("numero_aditivo").GetString()));
    }

    // ── 3. Ciclo ─────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA3_ciclo_fica_no_contrato_de_origem_com_o_aditivo_do_contrato_escolhido()
    {
        var ad1 = await AditivoAsync("AD1", _ct1);
        var ad2 = await AditivoAsync("AD2", _ct1);
        var doCt2 = await AditivoAsync("AD-CT2", _ct2);

        object Corpo(object? contrato, object? aditivo) => new
        {
            ativo_id = _s.Ativo1, monitoramento = "SIM", projeto_id = _s.Base.ProjetoAtivo, contrato_id = contrato, aditivo_id = aditivo,
        };
        var url = "/api/v1/base-instalada";
        Assert.Equal("contrato_id", (await SendAsync(HttpMethod.Post, url, Corpo(ad1, null), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O Contrato do ciclo precisa ser do tipo Contrato: informe o Contrato de origem e o Aditivo no campo Aditivo.")
            .GetProperty("details")[0].GetProperty("field").GetString());
        (await SendAsync(HttpMethod.Post, url, Corpo(_ct1, doCt2), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "O Aditivo informado não é do Contrato do ciclo.");
        (await SendAsync(HttpMethod.Post, url, Corpo(null, ad1), HttpStatusCode.BadRequest)).AssertError("VALIDATION_ERROR", "Informe o Contrato do ciclo antes do Aditivo.");

        // As opções do campo Aditivo: só os Aditivos do Contrato escolhido.
        var opcoes = (await SendAsync(HttpMethod.Get, $"/api/v1/lookups/contratos?contrato_pai_id={_ct1}&tipo=ADITIVO", null, HttpStatusCode.OK)).GetProperty("data");
        Assert.Equal([ad1, ad2], opcoes.EnumerateArray().Select(o => o.GetProperty("id").GetInt32()));

        // A troca do Contrato do ciclo limpa o Aditivo.
        var ciclo = (await SendAsync(HttpMethod.Post, url, Corpo(_ct1, ad1), HttpStatusCode.Created)).GetProperty("data").GetProperty("id").GetInt32();
        (await SendAsync(HttpMethod.Patch, $"{url}/{ciclo}", new { contrato_id = _ct2 }, HttpStatusCode.OK)).AssertSuccess("Ciclo atualizado com sucesso.");
        var depois = await CicloTestData.CicloAsync(factory, ciclo);
        Assert.Equal(((int?)_ct2, (int?)null), (depois.ContratoId, depois.AditivoId));
        // E o Aditivo do Contrato novo pode ser indicado depois.
        (await SendAsync(HttpMethod.Patch, $"{url}/{ciclo}", new { aditivo_id = doCt2 }, HttpStatusCode.OK)).AssertSuccess("Ciclo atualizado com sucesso.");
        Assert.Equal(doCt2, (await CicloTestData.CicloAsync(factory, ciclo)).AditivoId);
        var evento = (await CicloTestData.EventsAsync(factory)).Last();
        Assert.Equal("""["aditivo_id"]""", evento.Data["camposAlterados"]!.ToJsonString());
    }

    [Fact]
    public async Task Vinculo_de_cliente_com_aditivo_recusa_com_o_numero_do_contrato_de_origem()
    {
        var ad1 = await AditivoAsync("AD1", _ct1);
        var response = await Admin().PostJsonAsync("/api/v1/vinculos-clientes", new
        {
            cliente_id = _s.ClienteB, projeto_id = _s.Base.ProjetoAtivo, contrato_id = ad1, vigencia_inicial = "2026-06-01",
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var detalhe = (await response.JsonAsync()).GetProperty("error").GetProperty("details").EnumerateArray()
            .Single(d => d.GetProperty("field").GetString() == "contrato_id");
        Assert.Equal("Aditivo não recebe vínculo: informe o Contrato de origem CT-001.", detalhe.GetProperty("message").GetString());
    }
}
