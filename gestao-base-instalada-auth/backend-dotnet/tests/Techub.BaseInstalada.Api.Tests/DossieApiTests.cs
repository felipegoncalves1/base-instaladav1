using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Anexos;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.BaseInstalada.Domain.Eventos;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>Dossiê do ativo e do contrato, comparados ao DossieController/DossieService do Node.</summary>
public sealed class DossieApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    /// <summary>30/11/2026 12:00 em São Paulo.</summary>
    private static readonly DateTimeOffset Agora = new(2026, 11, 30, 15, 0, 0, TimeSpan.Zero);

    private CicloSeed _s = null!;
    private int _c1, _c2, _c3, _c6, _c7, _ativoOutraBu;

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        await factory.GrantAdminAsync("ativos", "contratos");
        var b = _s.Base;
        _c1 = await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000001", _s.Ativo1, c =>
        {
            c.DataInicio = new DateTime(2025, 1, 10); c.Status = "DEVOLVIDO"; c.Situacao = "ENCERRADO"; c.ProjetoId = b.ProjetoInativo; c.ClienteId = _s.ClienteB;
        });
        _c2 = await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000002", _s.Ativo1, c =>
        {
            c.DataInicio = new DateTime(2026, 6, 1); c.Status = "ATIVO"; c.ClienteId = _s.Cliente; c.ProjetoId = b.ProjetoAtivo; c.ContratoId = b.Contrato;
            c.LocalidadeId = _s.Localidade; c.FilialSaidaId = _s.Filial; c.ValorAmortizacao = 1500m; c.SaldoResidual = 250.5m; c.Monitoramento = false;
            c.NfSaida = "123"; c.NfSaidaSerie = "1"; c.DataNfSaida = new DateTime(2026, 6, 2); c.ParcelaTotal = 12; c.ParcelaAtual = 3;
        });
        _c3 = await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000003", _s.Ativo1, c =>
        {
            c.DataInicio = new DateTime(2026, 3, 1); c.Status = "INATIVO"; c.Situacao = "ENCERRADO"; c.ClienteId = _s.Cliente; // sem projeto
        });
        await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000004", _s.Ativo1, c => c.DeletedAt = new DateTime(2026, 1, 1));
        await CicloTestData.AddCicloAsync(factory, b.Bu2, "BI-2026-000005", _s.Ativo1, c => c.Status = "ATIVO");
        _c6 = await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000006", _s.Ativo2, c =>
        {
            c.DataInicio = new DateTime(2026, 7, 1); c.Status = "EM_IMPLANTACAO"; c.ContratoId = b.Contrato; c.ProjetoId = b.ProjetoAtivo; c.ClienteId = _s.Cliente;
        });
        _c7 = await CicloTestData.AddCicloAsync(factory, b.Bu1, "BI-2026-000007", _s.Ativo3, c =>
        {
            c.DataInicio = new DateTime(2026, 5, 1); c.Status = "DEVOLVIDO"; c.Situacao = "ENCERRADO"; c.ContratoId = b.Contrato; c.ClienteId = _s.ClienteB;
        });

        _ativoOutraBu = await factory.WithDbAsync(async db =>
        {
            Attachment Anexo(int bu, int ciclo, DateTime? deleted = null) => new()
            {
                BusinessUnitId = bu, EntityType = "CICLO", EntityId = ciclo, Category = "OUTRO", FileName = "f", OriginalFileName = "f.pdf",
                MimeType = "application/pdf", SizeBytes = 1, StoragePath = "ciclo/f", UploadedBy = b.Admin, UploadedAt = new DateTime(2026, 6, 1), DeletedAt = deleted,
            };
            db.Attachments.AddRange(Anexo(b.Bu1, _c2), Anexo(b.Bu1, _c2), Anexo(b.Bu1, _c2, new DateTime(2026, 7, 1)), Anexo(b.Bu1, _c1), Anexo(b.Bu2, _c2));

            DomainEvent Evento(int? bu, string tipo, DateTime quando, int? ativo = null, int? contrato = null) => new()
            {
                EventId = Guid.NewGuid().ToString(), EventType = tipo, AggregateType = "ciclo", AggregateId = _c2, BusinessUnitId = bu, AtivoId = ativo,
                ContratoId = contrato, ActorUserId = b.Admin, PayloadJson = "{}", MetadataJson = "{}", OccurredAt = quando,
            };
            db.DomainEvents.AddRange(
                Evento(b.Bu1, "ciclo.criado", new DateTime(2026, 6, 1, 10, 0, 0), _s.Ativo1, b.Contrato),
                Evento(b.Bu1, "ciclo.alterado", new DateTime(2026, 6, 5, 10, 0, 0), _s.Ativo1),
                Evento(b.Bu2, "ciclo.criado", new DateTime(2026, 6, 6, 10, 0, 0), _s.Ativo1, b.Contrato),
                Evento(b.Bu1, "ciclo.encerrado", new DateTime(2026, 6, 7, 10, 0, 0), null, b.Contrato));
            db.AuditLogs.AddRange(
                new AuditLog { Action = "criacao_ativo", Entity = "ativos", RecordId = _s.Ativo1, Result = "SUCCESS", ActorUserId = b.Admin,
                    CreatedAt = new DateTime(2026, 5, 1, 9, 0, 0), NewValues = """{"descricao":"Notebook 1","numero_serie":"SN-1"}""" },
                new AuditLog { Action = "edicao_ativo", Entity = "ativos", RecordId = _s.Ativo1, Result = "SUCCESS",
                    CreatedAt = new DateTime(2026, 5, 2, 9, 0, 0), OldValues = """{"patrimonio":null}""", NewValues = """{"patrimonio":"PAT-1"}""" },
                new AuditLog { Action = "edicao_contrato", Entity = "contratos", RecordId = b.Contrato, Result = "SUCCESS", CreatedAt = new DateTime(2026, 5, 3) });
            var outra = new Ativo { BusinessUnitId = b.Bu2, Descricao = "Outro", NumeroSerie = "SN-BU2" };
            db.Ativos.Add(outra);
            var contrato = await db.Contratos.IgnoreQueryFilters().SingleAsync(c => c.Id == b.Contrato, Ct);
            contrato.DataFim = new DateTime(2026, 12, 30);
            contrato.DataInicio = new DateTime(2026, 1, 1);
            await db.SaveChangesAsync(Ct);
            return outra.Id;
        });
        factory.Time.Set(Agora);
    }

    public ValueTask DisposeAsync()
    {
        factory.Time.Set(null);
        return ValueTask.CompletedTask;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

    private static async Task<JsonElement> GetAsync(HttpClient client, string url, HttpStatusCode status = HttpStatusCode.OK)
    {
        var response = await client.GetAsync(url, Ct);
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    private static int[] Ids(JsonElement list) => list.EnumerateArray().Select(c => c.GetProperty("id").GetInt32()).ToArray();

    [Fact]
    public async Task Dossie_do_ativo_com_as_chaves_e_regras_do_Node()
    {
        var json = await GetAsync(Admin(), $"/api/v1/ativos/{_s.Ativo1}/dossie");
        Assert.Equal(["data"], json.Keys()); // res.json({ data })
        var data = json.GetProperty("data");
        Assert.Equal(["ativo", "summary", "cicloAtual", "historicoCiclos", "relacionamentos", "eventos", "auditoria"], data.Keys());

        var ativo = data.GetProperty("ativo");
        Assert.Equal(["id", "descricao", "numero_serie", "patrimonio", "status", "codigo_terceiros", "business_unit_id", "created_at", "fabricante_nome",
            "fabricante_codigo_terceiros", "tecnologia_nome", "tecnologia_codigo_terceiros", "modelo_nome", "modelo_part_number", "modelo_codigo_terceiros",
            "tipo_ativo_nome", "tipo_ativo_codigo_terceiros"], ativo.Keys());
        Assert.Equal(("Notebook 1", "SN-1", "Dell", "Latitude", "Notebook", JsonValueKind.Null), (ativo.GetProperty("descricao").GetString(),
            ativo.GetProperty("numero_serie").GetString(), ativo.GetProperty("fabricante_nome").GetString(), ativo.GetProperty("modelo_nome").GetString(),
            ativo.GetProperty("tipo_ativo_nome").GetString(), ativo.GetProperty("tecnologia_nome").ValueKind));
        ativo.GetProperty("created_at").AssertIsoUtc();

        // Histórico por início (mais recente primeiro), sem o excluído nem o da outra BU; o escopo GLOBAL_BU mostra o ciclo sem projeto.
        var historico = data.GetProperty("historicoCiclos");
        Assert.Equal([_c2, _c3, _c1], Ids(historico));
        var atual = historico[0];
        Assert.Equal(["id", "ciclo_codigo", "status", "situacao", "data_inicio", "data_fim", "monitoramento", "motivo_monitoramento", "status_operacional",
            "valor_amortizacao", "saldo_residual", "parcela_total", "parcela_atual", "nf_saida", "nf_saida_serie", "filial_saida_id", "data_nf_saida",
            "chave_acesso_nf_saida", "observacao_fiscal", "filial_saida_codigo", "filial_saida_nome", "cliente_id", "cliente_nome", "projeto_id",
            "codigo_projeto", "nome_projeto", "contrato_id", "numero_contrato", "cliente_codigo_terceiros", "cliente_nome_fantasia", "cliente_cidade",
            "cliente_uf", "ciclo_created_at", "total_anexos"], atual.Keys()); // AJ-BI-01: a loja no lugar da Localidade
        // tinyint 0/1 e DECIMAL como texto (o mysql2 do Node); datas DATE à meia-noite de São Paulo em UTC.
        Assert.Equal((0, "1500.00", "250.50", "2026-06-01T03:00:00.000Z", "2026-06-02T03:00:00.000Z", 2), (atual.GetProperty("monitoramento").GetInt32(),
            atual.GetProperty("valor_amortizacao").GetString(), atual.GetProperty("saldo_residual").GetString(), atual.GetProperty("data_inicio").GetString(),
            atual.GetProperty("data_nf_saida").GetString(), atual.GetProperty("total_anexos").GetInt32()));
        Assert.Equal(("SP01", "São Paulo", "Cliente Alfa", "PRJ-1", "Projeto Ativo", "CT-001", "Sede Alfa", "Campinas", "SP"), (atual.GetProperty("filial_saida_codigo").GetString(),
            atual.GetProperty("filial_saida_nome").GetString(), atual.GetProperty("cliente_nome").GetString(), atual.GetProperty("codigo_projeto").GetString(),
            atual.GetProperty("nome_projeto").GetString(), atual.GetProperty("numero_contrato").GetString(), atual.GetProperty("cliente_nome_fantasia").GetString(),
            atual.GetProperty("cliente_cidade").GetString(), atual.GetProperty("cliente_uf").GetString()));
        Assert.Equal((1, 0), (historico[2].GetProperty("monitoramento").GetInt32(), historico[1].GetProperty("total_anexos").GetInt32()));
        Assert.Equal(1, historico[2].GetProperty("total_anexos").GetInt32());
        Assert.Equal(atual.GetRawText(), data.GetProperty("cicloAtual").GetRawText()); // ciclo atual = primeiro com situação ATIVO

        var ultima = await factory.WithDbAsync(db => db.BaseInstaladaCiclos.Where(c => c.AtivoId == _s.Ativo1 && c.BusinessUnitId == _s.Base.Bu1 && c.DeletedAt == null)
            .MaxAsync(c => c.CreatedAt, Ct));
        Assert.Equal($$"""{"totalCiclos":3,"ciclosAtivos":1,"hasCicloAtual":true,"clienteAtual":"Cliente Alfa","projetoAtual":"Projeto Ativo","contratoAtual":"CT-001","lojaAtual":"000100/01 — Sede Alfa","ultimaMovimentacao":"{{Techub.Core.Application.Json.NodeCompat.ToIsoUtc(ultima, TimeSpan.FromHours(-3))}}","statusOperacionalAtual":"ATIVO"}""",
            data.GetProperty("summary").GetRawText());

        Assert.Equal($$"""{"clientes":[{"id":{{_s.Cliente}},"nome":"Cliente Alfa"},{"id":{{_s.ClienteB}},"nome":"cliente beta"}],"projetos":[{"id":{{_s.Base.ProjetoAtivo}},"codigo":"PRJ-1","nome":"Projeto Ativo"},{"id":{{_s.Base.ProjetoInativo}},"codigo":"PRJ-2","nome":"Projeto Inativo"}],"contratos":[{"id":{{_s.Base.Contrato}},"numero":"CT-001"}],"lojas":[{"id":{{_s.Cliente}},"codigo_terceiros":"000100/01","nome_fantasia":"Sede Alfa","cidade":"Campinas","uf":"SP"},{"id":{{_s.ClienteB}},"codigo_terceiros":"000200/01","nome_fantasia":null,"cidade":null,"uf":null}]}""",
            data.GetProperty("relacionamentos").GetRawText());

        var eventos = data.GetProperty("eventos");
        Assert.Equal(["ciclo.alterado", "ciclo.criado"], eventos.EnumerateArray().Select(e => e.GetProperty("event_type").GetString())); // BU ativa, por ocorrência
        Assert.Equal(["id", "event_id", "event_type", "aggregate_type", "aggregate_id", "actor_user_id", "actor_type", "source", "occurred_at", "status"],
            eventos[0].Keys());

        var auditoria = data.GetProperty("auditoria");
        Assert.Equal(["edicao_ativo", "criacao_ativo"], auditoria.EnumerateArray().Select(a => a.GetProperty("action").GetString()));
        Assert.Equal(["id", "actor_user_id", "action", "entity", "record_id", "result", "created_at", "old_values", "new_values"], auditoria[0].Keys());
        Assert.Equal(("""{"patrimonio":null}""", """{"patrimonio":"PAT-1"}"""), (auditoria[0].GetProperty("old_values").GetRawText(),
            auditoria[0].GetProperty("new_values").GetRawText())); // coluna JSON: objeto, não texto
        Assert.Equal(JsonValueKind.Null, auditoria[1].GetProperty("old_values").ValueKind);
    }

    [Fact]
    public async Task Dossie_do_ativo_com_acesso_restrito_e_erros_do_Node()
    {
        await factory.GrantAsync("Operador", false, true, false, false, "ativos", "base_instalada");
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1, _s.Base.ProjetoAtivo);
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        var data = (await GetAsync(ana, $"/api/v1/ativos/{_s.Ativo1}/dossie")).GetProperty("data");
        // Node de 30/11 (applyScopeFilter): projetos liberados OU ciclo sem projeto, como a listagem; o do projeto inativo fica de fora.
        Assert.Equal([_c2, _c3], Ids(data.GetProperty("historicoCiclos")));
        Assert.Equal(2, data.GetProperty("summary").GetProperty("totalCiclos").GetInt32());

        await factory.WithDbAsync(async db =>
        {
            db.UserProjectAccesses.RemoveRange(await db.UserProjectAccesses.IgnoreQueryFilters().Where(u => u.UserId == _s.Base.Ana && u.ProjetoId != null).ToListAsync(Ct));
            return await db.SaveChangesAsync(Ct);
        });
        var semProjeto = (await GetAsync(ana, $"/api/v1/ativos/{_s.Ativo1}/dossie")).GetProperty("data");
        Assert.Empty(semProjeto.GetProperty("historicoCiclos").EnumerateArray());
        Assert.Equal((JsonValueKind.Null, false), (semProjeto.GetProperty("cicloAtual").ValueKind, semProjeto.GetProperty("summary").GetProperty("hasCicloAtual").GetBoolean()));

        foreach (var (id, status, error) in new[]
                 {
                     ("abc", HttpStatusCode.BadRequest, "ID de ativo inválido."),
                     ("0", HttpStatusCode.BadRequest, "ID de ativo inválido."),
                     ("1.5", HttpStatusCode.NotFound, "Ativo não encontrado ou não pertence à BU ativa."),
                     (_ativoOutraBu.ToString(System.Globalization.CultureInfo.InvariantCulture), HttpStatusCode.NotFound, "Ativo não encontrado ou não pertence à BU ativa."),
                 })
        {
            var response = await Admin().GetAsync($"/api/v1/ativos/{id}/dossie", Ct);
            Assert.Equal(status, response.StatusCode);
            Assert.Equal($$"""{"error":"{{error}}"}""", await response.Content.ReadAsStringAsync(Ct));
        }
    }

    [Theory]
    [InlineData("ativos", "/api/v1/ativos/{0}/dossie")]
    [InlineData("contratos", "/api/v1/contratos/{0}/dossie")]
    public async Task Dossie_confere_as_duas_permissoes_na_ordem_do_Node(string modulo, string url)
    {
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        var id = modulo == "ativos" ? _s.Ativo1 : _s.Base.Contrato;
        var path = string.Format(System.Globalization.CultureInfo.InvariantCulture, url, id);

        await factory.GrantAsync("Operador", false, true, false, false, "base_instalada"); // sem o módulo: recusa no primeiro
        var primeiro = await ana.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, primeiro.StatusCode);
        Assert.Equal(modulo, (await primeiro.JsonAsync()).GetProperty("error").GetProperty("details")[0].GetProperty("moduleName").GetString());

        await factory.GrantAsync("Operador", false, false, false, false, "base_instalada");
        await factory.GrantAsync("Operador", false, true, false, false, modulo); // com o módulo, sem base_instalada: recusa no segundo
        var segundo = await ana.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, segundo.StatusCode);
        Assert.Equal("base_instalada", (await segundo.JsonAsync()).GetProperty("error").GetProperty("details")[0].GetProperty("moduleName").GetString());
    }

    [Fact]
    public async Task Dossie_do_contrato_com_as_chaves_e_regras_do_Node()
    {
        var data = (await GetAsync(Admin(), $"/api/v1/contratos/{_s.Base.Contrato}/dossie")).GetProperty("data");
        Assert.Equal(["contrato", "summary", "baseInstalada", "clientes", "lojas", "aditivos", "eventos", "auditoria"], data.Keys());

        var contrato = data.GetProperty("contrato");
        Assert.Equal(["id", "numero_contrato", "tipo", "status", "descricao", "data_inicio", "data_fim", "projeto_id", "codigo_projeto", "nome_projeto",
            "business_unit_id", "created_at", "contrato_pai_id", "numero_contrato_pai"], contrato.Keys()); // B11 (ABI-13): o Contrato pai do Aditivo
        Assert.Equal(("CT-001", "PRJ-1", "2026-12-30T03:00:00.000Z"), (contrato.GetProperty("numero_contrato").GetString(),
            contrato.GetProperty("codigo_projeto").GetString(), contrato.GetProperty("data_fim").GetString()));

        // Contagens de todos os ciclos do contrato; 30/12 à meia-noite de SP − agora (30/11 12h) = 29,5 dias → Math.ceil = 30.
        Assert.Equal("""{"totalCiclos":3,"ciclosAtivos":1,"emImplantacao":1,"emDevolucao":0,"devolvidos":1,"clientes":2,"lojas":2,"diasParaVencimento":30}""",
            data.GetProperty("summary").GetRawText());

        var ciclos = data.GetProperty("baseInstalada");
        Assert.Equal([_c6, _c2, _c7], Ids(ciclos));
        Assert.Equal(["id", "ciclo_codigo", "status", "situacao", "data_inicio", "data_fim", "ativo_id", "ativo_descricao", "numero_serie", "patrimonio",
            "cliente_id", "cliente_nome", "projeto_id", "codigo_projeto", "nome_projeto", "cliente_codigo_terceiros", "cliente_nome_fantasia", "nf_saida", "nf_saida_serie",
            "filial_saida_id", "data_nf_saida", "chave_acesso_nf_saida", "filial_saida_codigo", "filial_saida_nome", "total_anexos"], ciclos[0].Keys());
        Assert.Equal(("Notebook 1", 2), (ciclos[1].GetProperty("ativo_descricao").GetString(), ciclos[1].GetProperty("total_anexos").GetInt32()));

        Assert.Equal($$"""[{"id":{{_s.Cliente}},"nome":"Cliente Alfa","ciclosCount":2},{"id":{{_s.ClienteB}},"nome":"cliente beta","ciclosCount":1}]""",
            data.GetProperty("clientes").GetRawText());
        Assert.Equal($$"""[{"id":{{_s.Cliente}},"nome":"000100/01 — Sede Alfa","ciclosCount":2},{"id":{{_s.ClienteB}},"nome":"000200/01","ciclosCount":1}]""",
            data.GetProperty("lojas").GetRawText());
        Assert.Equal("[]", data.GetProperty("aditivos").GetRawText()); // sem Aditivo ligado (o caso com Aditivo: AditivoContratoPaiB11ApiTests)
        Assert.Equal(["ciclo.encerrado", "ciclo.criado"], data.GetProperty("eventos").EnumerateArray().Select(e => e.GetProperty("event_type").GetString()));
        Assert.Equal(["edicao_contrato"], data.GetProperty("auditoria").EnumerateArray().Select(a => a.GetProperty("action").GetString()));

        // Vencido: dias negativos; sem data de fim: null.
        await factory.WithDbAsync(async db =>
        {
            (await db.Contratos.IgnoreQueryFilters().SingleAsync(c => c.Id == _s.Base.Contrato, Ct)).DataFim = new DateTime(2026, 11, 20);
            (await db.Contratos.IgnoreQueryFilters().SingleAsync(c => c.Id == _s.ContratoOutroProjeto, Ct)).DataFim = null;
            return await db.SaveChangesAsync(Ct);
        });
        Assert.Equal(-10, (await GetAsync(Admin(), $"/api/v1/contratos/{_s.Base.Contrato}/dossie")).GetProperty("data").GetProperty("summary")
            .GetProperty("diasParaVencimento").GetInt32());
        Assert.Equal(JsonValueKind.Null, (await GetAsync(Admin(), $"/api/v1/contratos/{_s.ContratoOutroProjeto}/dossie")).GetProperty("data")
            .GetProperty("summary").GetProperty("diasParaVencimento").ValueKind);
    }

    [Fact]
    public async Task Dossie_do_contrato_com_acesso_restrito_e_erros_do_Node()
    {
        await factory.GrantAsync("Operador", false, true, false, false, "contratos", "base_instalada");
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1, _s.Base.ProjetoAtivo);
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        var data = (await GetAsync(ana, $"/api/v1/contratos/{_s.Base.Contrato}/dossie")).GetProperty("data");
        Assert.Equal([_c6, _c2, _c7], Ids(data.GetProperty("baseInstalada"))); // o ciclo sem projeto entra (Node de 30/11); as contagens não olham o escopo
        Assert.Equal(3, data.GetProperty("summary").GetProperty("totalCiclos").GetInt32());

        var outro = await ana.GetAsync($"/api/v1/contratos/{_s.ContratoOutroProjeto}/dossie", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, outro.StatusCode);
        Assert.Equal("""{"error":"Acesso não autorizado a este contrato."}""", await outro.Content.ReadAsStringAsync(Ct));

        foreach (var (id, status, error) in new[]
                 {
                     ("abc", HttpStatusCode.BadRequest, "ID de contrato inválido."),
                     ("0", HttpStatusCode.BadRequest, "ID de contrato inválido."),
                     ("999999", HttpStatusCode.NotFound, "Contrato não encontrado ou não pertence à BU ativa."),
                 })
        {
            var response = await Admin().GetAsync($"/api/v1/contratos/{id}/dossie", Ct);
            Assert.Equal(status, response.StatusCode);
            Assert.Equal($$"""{"error":"{{error}}"}""", await response.Content.ReadAsStringAsync(Ct));
        }
        var outraBu = await factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu2).GetAsync($"/api/v1/contratos/{_s.Base.Contrato}/dossie", Ct);
        Assert.Equal(HttpStatusCode.NotFound, outraBu.StatusCode);
    }
}
