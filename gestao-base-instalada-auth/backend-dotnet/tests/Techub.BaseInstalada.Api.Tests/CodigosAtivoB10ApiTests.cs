using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B10 — ABI-12 (tamanhos e formatos dos códigos, Data de Início do Projeto e status Ativo e Baixado do Ativo), pelos critérios de aceite: a
/// conferência das regras de outras histórias (Projeto — PRJ-01; Part Number — CAT-02), o número do Contrato e o número de série, a baixa por situação,
/// a reversão da baixa (permissão <c>ativos_reversao_baixa</c>) e o relatório de verificação com a conversão pela Api. A conversão pela migration (com
/// dados antigos e o banco recusando as gravações novas fora das regras) está na suíte em SQL Server real.
/// </summary>
public sealed class CodigosAtivoB10ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        await factory.GrantAdminAsync("projetos", "contratos", "ativos", "modelos_ativo", "fabricantes", "tecnologias", "tipos_ativo",
            "ativos_reversao_baixa");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

    private static async Task<JsonElement> Expect(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        return await response.JsonAsync();
    }

    private static string Field(JsonElement error) => error.GetProperty("details")[0].GetProperty("field").GetString()!;

    // ── CA1: Projeto (conferência da PRJ-01) ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA1_conferencia_do_codigo_e_da_Data_de_Inicio_do_Projeto()
    {
        var client = Admin();
        var criado = (await Expect(await client.PostAsync("/api/v1/projetos",
            Http.Body("""{"codigo_projeto":"prj01","nome_projeto":"Projeto B10","data_inicio":"2026-01-01"}"""), Ct), HttpStatusCode.Created))
            .GetProperty("data").GetProperty("id").GetInt32();
        Assert.Equal("PRJ01", await factory.WithDbAsync(db => db.Projetos.Where(p => p.Id == criado).Select(p => p.CodigoProjeto).SingleAsync(Ct)));

        // A mensagem é a da dona da regra (PRJ-01: "O campo {campo} permite no máximo {n} caracteres.").
        var longo = await Expect(await client.PostAsync("/api/v1/projetos",
            Http.Body("""{"codigo_projeto":"ABCDEFGHIJK","nome_projeto":"Longo","data_inicio":"2026-01-01"}"""), Ct), HttpStatusCode.BadRequest);
        var mensagens = longo.GetProperty("error").GetProperty("details").EnumerateArray().Select(d => d.GetProperty("message").GetString()!).ToList();
        Assert.Contains(mensagens, m => m.EndsWith("Código do Projeto permite no máximo 10 caracteres.", StringComparison.Ordinal));

        var repetido = await Expect(await client.PostAsync("/api/v1/projetos",
            Http.Body("""{"codigo_projeto":"prj01","nome_projeto":"Outro","data_inicio":"2026-01-01"}"""), Ct), HttpStatusCode.BadRequest);
        Assert.Contains("Já existe projeto cadastrado com o código informado.", repetido.GetRawText(), StringComparison.Ordinal);

        var semInicio = await Expect(await client.PostAsync("/api/v1/projetos", Http.Body("""{"codigo_projeto":"PRJ02","nome_projeto":"Sem início"}"""), Ct),
            HttpStatusCode.BadRequest);
        Assert.Contains("data_inicio", semInicio.GetRawText(), StringComparison.Ordinal);

        var fimAntes = await Expect(await client.PostAsync("/api/v1/projetos",
            Http.Body("""{"codigo_projeto":"PRJ03","nome_projeto":"Fim antes","data_inicio":"2026-03-01","data_fim":"2026-02-28"}"""), Ct),
            HttpStatusCode.BadRequest);
        Assert.Contains("data_fim", fimAntes.GetRawText(), StringComparison.Ordinal);
    }

    // ── CA2: Contrato, Ativo e Modelo ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA2_numero_do_Contrato_unico_no_Projeto_sem_diferenca_de_maiusculas_e_ate_50()
    {
        var client = Admin();
        (await Expect(await client.PostJsonAsync("/api/v1/contratos", new { projeto_id = _s.Base.ProjetoAtivo, numero_contrato = "CT-01", tipo = "CONTRATO" }),
            HttpStatusCode.Created)).GetProperty("data");
        var repetido = await Expect(await client.PostJsonAsync("/api/v1/contratos",
            new { projeto_id = _s.Base.ProjetoAtivo, numero_contrato = "ct-01", tipo = "CONTRATO" }), HttpStatusCode.BadRequest);
        Assert.Equal("numero_contrato", Field(repetido.AssertError("VALIDATION_ERROR", "Número do contrato já cadastrado neste projeto.")));

        var longo = await Expect(await client.PostJsonAsync("/api/v1/contratos",
            new { projeto_id = _s.Base.ProjetoAtivo, numero_contrato = new string('9', 51), tipo = "CONTRATO" }), HttpStatusCode.BadRequest);
        Assert.Equal("numero_contrato", Field(longo.AssertError("VALIDATION_ERROR", "Número do Contrato permite no máximo 50 caracteres.")));

        // Na edição: trocar para um número de outro Contrato do Projeto (sem diferença de maiúsculas) também é recusado.
        var outro = (await Expect(await client.PostJsonAsync("/api/v1/contratos",
            new { projeto_id = _s.Base.ProjetoAtivo, numero_contrato = "CT-02", tipo = "CONTRATO" }), HttpStatusCode.Created))
            .GetProperty("data").GetProperty("id").GetInt32();
        (await Expect(await client.PatchAsync($"/api/v1/contratos/{outro}", Http.Body("""{"numero_contrato":"Ct-01"}"""), Ct), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Número do contrato já cadastrado neste projeto.");
    }

    [Fact]
    public async Task CA2_numero_de_serie_normalizado_e_unico_na_empresa_e_Part_Number_ate_60()
    {
        var client = Admin();
        var modelo = await factory.WithDbAsync(db => db.ModelosAtivo.Select(m => m.Id).FirstAsync(Ct));
        var id = (await Expect(await client.PostJsonAsync("/api/v1/ativos", new { descricao = "Normalizado", modelo_id = modelo, numero_serie = "  abc   123 " }),
            HttpStatusCode.Created)).GetProperty("data").GetProperty("id").GetInt32();
        Assert.Equal("ABC 123", await factory.WithDbAsync(db => db.Ativos.Where(a => a.Id == id).Select(a => a.NumeroSerie).SingleAsync(Ct)));

        var repetido = await Expect(await client.PostJsonAsync("/api/v1/ativos", new { descricao = "Outro", modelo_id = modelo, numero_serie = "abc 123" }),
            HttpStatusCode.BadRequest);
        Assert.Equal("numero_serie", Field(repetido.AssertError("VALIDATION_ERROR", "Número de série já cadastrado nesta Business Unit.")));
        var longo = await Expect(await client.PostJsonAsync("/api/v1/ativos", new { descricao = "Longo", modelo_id = modelo, numero_serie = new string('S', 101) }),
            HttpStatusCode.BadRequest);
        Assert.Equal("numero_serie", Field(longo.AssertError("VALIDATION_ERROR", "Número de série permite no máximo 100 caracteres.")));
        // Na edição, a mesma regra (e o mesmo número em outra forma não é mudança).
        var segundo = (await Expect(await client.PostJsonAsync("/api/v1/ativos", new { descricao = "Segundo", modelo_id = modelo, numero_serie = "XYZ" }),
            HttpStatusCode.Created)).GetProperty("data").GetProperty("id").GetInt32();
        (await Expect(await client.PatchAsync($"/api/v1/ativos/{segundo}", Http.Body("""{"numero_serie":"ABC  123"}"""), Ct), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Número de série já cadastrado nesta Business Unit.");
        (await Expect(await client.PatchAsync($"/api/v1/ativos/{id}", Http.Body("""{"numero_serie":" abc 123","descricao":"Normalizado 2"}"""), Ct), HttpStatusCode.OK))
            .AssertSuccess("Ativo atualizado com sucesso.");

        // CAT-02 (conferência): Part Number com 61 caracteres é recusado.
        var fabricante = await factory.WithDbAsync(db => db.Fabricantes.Select(f => f.Id).FirstAsync(Ct));
        var tipo = await factory.WithDbAsync(db => db.TiposAtivo.Select(t => t.Id).FirstAsync(Ct));
        var tecnologia = await factory.WithDbAsync(async db =>
        {
            var t = new Tecnologia().Preencher(_s.Base.Bu1, "Wi-Fi", null);
            db.Tecnologias.Add(t);
            await db.SaveChangesAsync(Ct);
            return t.Id;
        });
        var pn = await Expect(await client.PostJsonAsync("/api/v1/cadastros/modelos-ativo", new
        {
            fabricante_id = fabricante, tecnologia_id = tecnologia, tipo_ativo_id = tipo, nome = "Modelo PN", part_number = new string('P', 61), codigo_produto = "PRD-1",
        }), HttpStatusCode.BadRequest);
        Assert.Equal("part_number", Field(pn.GetProperty("error")));
    }

    // ── CA3: status do Ativo ────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA3_baixa_por_situacao_continua_na_lista_e_e_recusada_com_ciclo_Pendente()
    {
        var client = Admin();
        (await Expect(await client.DeleteAsync($"/api/v1/ativos/{_s.Ativo2}", Ct), HttpStatusCode.OK)).AssertSuccess("Ativo baixado com sucesso.");
        var lista = (await (await client.GetAsync("/api/v1/ativos?search=Notebook 2", Ct)).JsonAsync()).GetProperty("data").GetProperty("data");
        var baixado = Assert.Single(lista.EnumerateArray());
        Assert.Equal("BAIXADO", baixado.GetProperty("status").GetString());

        var pendente = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000601", _s.Ativo3, c => c.Status = CicloStatus.Pendente);
        var recusa = await Expect(await client.DeleteAsync($"/api/v1/ativos/{_s.Ativo3}", Ct), HttpStatusCode.Conflict);
        var erro = recusa.AssertError("ATIVO_COM_CICLO_NAO_ENCERRADO", "O Ativo SN-3 tem o ciclo BI-2026-000601 não encerrado.");
        Assert.Equal(("CICLO_NAO_ENCERRADO", pendente, "BI-2026-000601", "PENDENTE"), (erro.GetProperty("details")[0].GetProperty("code").GetString(),
            erro.GetProperty("details")[0].GetProperty("ciclo_id").GetInt32(), erro.GetProperty("details")[0].GetProperty("ciclo_codigo").GetString(),
            erro.GetProperty("details")[0].GetProperty("status").GetString()));
        // A baixa pela edição segue a mesma regra.
        (await Expect(await client.PatchAsync($"/api/v1/ativos/{_s.Ativo3}", Http.Body("""{"status":"BAIXADO"}"""), Ct), HttpStatusCode.Conflict))
            .AssertError("ATIVO_COM_CICLO_NAO_ENCERRADO", "O Ativo SN-3 tem o ciclo BI-2026-000601 não encerrado.");
        Assert.Equal("ATIVO", await factory.WithDbAsync(db => db.Ativos.Where(a => a.Id == _s.Ativo3).Select(a => a.Status).SingleAsync(Ct)));
    }

    // ── CA4: verificação e migração (pela Api; a migration está na suíte SQL Server) ───────────────────────────────

    [Fact]
    public async Task CA4_relatorio_lista_so_os_registros_desta_historia_e_a_conversao_nao_roda_com_pendencia()
    {
        await factory.GrantGlobalAdminAsync(_s.Base.Admin);
        var contratoLongo = await factory.WithDbAsync(async db =>
        {
            var c = new Contrato { BusinessUnitId = _s.Base.Bu1, ProjetoId = _s.Base.ProjetoAtivo, NumeroContrato = new string('C', 60) };
            db.Contratos.Add(c);
            // Fora das regras de outras histórias: são dos relatórios da PRJ-03 e da CAT-05, não deste.
            db.Projetos.Add(new Projeto { BusinessUnitId = _s.Base.Bu1, CodigoProjeto = "PROJETO12345", NomeProjeto = "Código de 12", DataInicio = new DateTime(2026, 1, 1) });
            var modelo = await db.ModelosAtivo.FirstAsync(Ct);
            modelo.PartNumber = new string('P', 61);
            await db.SaveChangesAsync(Ct);
            return c.Id;
        });
        var (a1, a2) = await factory.WithDbAsync(async db =>
        {
            var modelo = await db.ModelosAtivo.FirstAsync(Ct);
            Ativo Novo(string serie)
            {
                var a = new Ativo { BusinessUnitId = _s.Base.Bu1, Descricao = serie, NumeroSerie = serie };
                a.AplicarModelo(modelo.Id, modelo.FabricanteId, null, modelo.TipoAtivoId);
                return a;
            }
            var x = Novo("ABC 123");
            var y = Novo("abc  123"); // legado gravado antes da normalização
            db.Ativos.AddRange(x, y);
            await db.SaveChangesAsync(Ct);
            return (x.Id, y.Id);
        });

        var relatorio = (await Expect(await Admin().GetAsync("/api/v1/ativos/conversao", Ct), HttpStatusCode.OK))
            .AssertSuccess("Relatório de verificação de Contratos e Ativos carregado.");
        var itens = relatorio.GetProperty("itens").EnumerateArray().ToList();
        Assert.Equal([("Ativo", a1), ("Ativo", a2), ("Contrato", contratoLongo)],
            itens.Select(i => (i.GetProperty("cadastro").GetString()!, i.GetProperty("id").GetInt32())));
        Assert.Equal(["business_unit_id", "empresa", "cadastro", "id", "campo", "valor", "tamanho", "motivos", "descricao_motivos"], itens[0].Keys());
        Assert.Equal(("BU1", "numero_contrato", 60, "NUMERO_CONTRATO_TAMANHO"), (itens[2].GetProperty("empresa").GetString(),
            itens[2].GetProperty("campo").GetString(), itens[2].GetProperty("tamanho").GetInt32(), itens[2].GetProperty("motivos")[0].GetString()));
        Assert.Equal(["NUMERO_SERIE_REPETIDO", "NUMERO_SERIE_REPETIDO"], itens.Take(2).Select(i => i.GetProperty("motivos")[0].GetString()));
        Assert.Equal(("numero_serie", "abc  123"), (itens[1].GetProperty("campo").GetString(), itens[1].GetProperty("valor").GetString()));

        var bloqueada = await Expect(await Admin().PostAsync("/api/v1/ativos/conversao", null, Ct), HttpStatusCode.Conflict);
        Assert.Equal(3, bloqueada.AssertError("CONVERSION_BLOCKED_BY_REPORT",
            "A conversão de Contratos e Ativos não foi executada: corrija os registros listados no relatório de verificação e rode de novo.")
            .GetProperty("details").GetArrayLength());
        Assert.Equal("abc  123", await factory.WithDbAsync(db => db.Ativos.Where(a => a.Id == a2).Select(a => a.NumeroSerie).SingleAsync(Ct))); // nada truncado/convertido

        // Só o administrador global.
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.GetAsync("/api/v1/ativos/conversao", Ct)).StatusCode);
    }

    [Fact]
    public async Task CA4_base_sem_registros_fora_das_regras_a_conversao_aplica_as_normalizacoes_e_os_status()
    {
        await factory.GrantGlobalAdminAsync(_s.Base.Admin);
        var (inativo, descartado, manutencao, ciclo, contrato) = await factory.WithDbAsync(async db =>
        {
            var modelo = await db.ModelosAtivo.FirstAsync(Ct);
            Ativo Novo(string serie, string status)
            {
                var a = new Ativo { BusinessUnitId = _s.Base.Bu1, Descricao = serie, NumeroSerie = serie, Status = status };
                a.AplicarModelo(modelo.Id, modelo.FabricanteId, null, modelo.TipoAtivoId);
                return a;
            }
            var i = Novo("  inat  01 ", AtivoStatus.Inativo); // legados (o InMemory não confere o CHECK)
            var d = Novo("DESC-01", AtivoStatus.Descartado);
            var m = Novo("MAN-01", AtivoStatus.EmManutencao);
            var c = new Contrato { BusinessUnitId = _s.Base.Bu1, ProjetoId = _s.Base.ProjetoAtivo, NumeroContrato = " CT-ESPACO " };
            db.Ativos.AddRange(i, d, m);
            db.Contratos.Add(c);
            await db.SaveChangesAsync(Ct);
            var vigente = new BaseInstaladaCiclo { BusinessUnitId = _s.Base.Bu1, CicloCodigo = "BI-2026-000602", AtivoId = m.Id, Status = CicloStatus.Ativo,
                DataInicio = new DateTime(2026, 6, 1), Monitoramento = true };
            db.BaseInstaladaCiclos.Add(vigente);
            await db.SaveChangesAsync(Ct);
            return (i.Id, d.Id, m.Id, vigente.Id, c.Id);
        });

        var resultado = (await Expect(await Admin().PostAsync("/api/v1/ativos/conversao", null, Ct), HttpStatusCode.OK))
            .AssertSuccess("Conversão de Contratos e Ativos executada com sucesso.");
        Assert.Equal((1, 1, 2, 1, 1), (resultado.GetProperty("contratos_normalizados").GetInt32(), resultado.GetProperty("ativos_normalizados").GetInt32(),
            resultado.GetProperty("ativos_baixados").GetInt32(), resultado.GetProperty("ativos_ativados").GetInt32(), resultado.GetProperty("ciclos_em_manutencao").GetInt32()));

        var ativos = await factory.WithDbAsync(db => db.Ativos.Where(a => a.Id == inativo || a.Id == descartado || a.Id == manutencao)
            .OrderBy(a => a.Id).Select(a => new { a.Status, a.NumeroSerie }).ToListAsync(Ct));
        Assert.Equal([("BAIXADO", "INAT 01"), ("BAIXADO", "DESC-01"), ("ATIVO", "MAN-01")], ativos.Select(a => (a.Status, a.NumeroSerie!)));
        var c = await CicloTestData.CicloAsync(factory, ciclo);
        Assert.Equal(("EM_MANUTENCAO", 2), (c.StatusOperacional, c.Version)); // a manutenção passa ao ciclo vigente
        Assert.Equal("CT-ESPACO", await factory.WithDbAsync(db => db.Contratos.Where(x => x.Id == contrato).Select(x => x.NumeroContrato).SingleAsync(Ct)));
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action.StartsWith("conversao_")).Select(a => a.Action).ToListAsync(Ct));
        Assert.Equal(1, trilha.Count(a => a == "conversao_contrato"));
        Assert.Equal(3, trilha.Count(a => a == "conversao_ativo"));
        Assert.Equal(1, trilha.Count(a => a == "conversao_ciclo"));

        var depois = (await Expect(await Admin().GetAsync("/api/v1/ativos/conversao", Ct), HttpStatusCode.OK)).GetProperty("data");
        Assert.True(depois.GetProperty("conversao_executada").GetBoolean());
        (await Expect(await Admin().PostAsync("/api/v1/ativos/conversao", null, Ct), HttpStatusCode.Conflict))
            .AssertError("CONVERSION_ALREADY_EXECUTED", "A conversão de Contratos e Ativos já foi executada.");
    }

    // ── CA5: reversão da baixa ──────────────────────────────────────────────────────────────────────────────────────

    private Task BaixarAsync(int ativoId) => factory.WithDbAsync(async db =>
    {
        (await db.Ativos.SingleAsync(a => a.Id == ativoId, Ct)).Status = AtivoStatus.Baixado;
        return await db.SaveChangesAsync(Ct);
    });

    [Fact]
    public async Task CA5_Baixado_nao_volta_a_Ativo_pela_edicao_e_volta_pela_reversao_com_justificativa_na_trilha()
    {
        var client = Admin();
        await BaixarAsync(_s.Ativo2);

        var edicao = await Expect(await client.PatchAsync($"/api/v1/ativos/{_s.Ativo2}", Http.Body("""{"status":"ATIVO"}"""), Ct), HttpStatusCode.BadRequest);
        Assert.Equal("status", Field(edicao.AssertError("VALIDATION_ERROR", "O Ativo Baixado só volta a Ativo pela operação Reverter baixa.")));
        // A edição de outro campo do Baixado continua possível (a situação enviada igual não é mudança).
        (await Expect(await client.PatchAsync($"/api/v1/ativos/{_s.Ativo2}", Http.Body("""{"descricao":"Notebook 2b","status":"BAIXADO"}"""), Ct),
            HttpStatusCode.OK)).AssertSuccess("Ativo atualizado com sucesso.");

        var semJustificativa = await Expect(await client.PostJsonAsync($"/api/v1/ativos/{_s.Ativo2}/reverter-baixa", new { justificativa = "  " }),
            HttpStatusCode.BadRequest);
        Assert.Equal("justificativa", Field(semJustificativa.AssertError("VALIDATION_ERROR", "Informe a justificativa.")));

        var revertido = (await Expect(await client.PostJsonAsync($"/api/v1/ativos/{_s.Ativo2}/reverter-baixa", new { justificativa = " Baixa indevida " }),
            HttpStatusCode.OK)).AssertSuccess("Baixa do ativo revertida.");
        Assert.Equal("ATIVO", revertido.GetProperty("status").GetString());
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "reversao_baixa_ativo", Ct));
        Assert.Equal(((int?)_s.Base.Admin, (int?)_s.Ativo2, "SUCCESS"), (trilha.ActorUserId, trilha.RecordId, trilha.Result));
        Assert.Equal("""{"status":"BAIXADO"}""", trilha.OldValues);
        Assert.Equal("""{"status":"ATIVO","justificativa":"Baixa indevida"}""", trilha.NewValues);
        Assert.NotNull(trilha.CreatedAt);
        Assert.Contains(await factory.WithDbAsync(db => db.DomainEvents.Select(e => e.EventType).ToListAsync(Ct)), t => t == "ativo.alterado");

        // Só o Baixado tem a baixa revertida.
        (await Expect(await client.PostJsonAsync($"/api/v1/ativos/{_s.Ativo2}/reverter-baixa", new { justificativa = "de novo" }), HttpStatusCode.BadRequest))
            .AssertError("VALIDATION_ERROR", "Só o Ativo Baixado tem a baixa revertida.");
    }

    [Fact]
    public async Task CA5_reversao_recusada_com_ciclo_nao_encerrado_ou_numero_de_serie_de_outro_Ativo_e_sem_a_permissao()
    {
        var client = Admin();
        // Dado preparado: o Baixado com ciclo não encerrado e o Baixado cujo número de série já pertence a outro Ativo da empresa.
        await BaixarAsync(_s.Ativo2);
        await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000603", _s.Ativo2, c => c.Status = CicloStatus.Pendente);
        (await Expect(await client.PostJsonAsync($"/api/v1/ativos/{_s.Ativo2}/reverter-baixa", new { justificativa = "x" }), HttpStatusCode.Conflict))
            .AssertError("ATIVO_COM_CICLO_NAO_ENCERRADO", "O Ativo SN-2 tem o ciclo BI-2026-000603 não encerrado.");

        await BaixarAsync(_s.Ativo3);
        var dono = await factory.WithDbAsync(async db =>
        {
            var modelo = await db.ModelosAtivo.FirstAsync(Ct);
            var outro = new Ativo { BusinessUnitId = _s.Base.Bu1, Descricao = "Dono", NumeroSerie = "sn-3" };
            outro.AplicarModelo(modelo.Id, modelo.FabricanteId, null, modelo.TipoAtivoId);
            db.Ativos.Add(outro);
            await db.SaveChangesAsync(Ct);
            return outro.Id;
        });
        (await Expect(await client.PostJsonAsync($"/api/v1/ativos/{_s.Ativo3}/reverter-baixa", new { justificativa = "x" }), HttpStatusCode.Conflict))
            .AssertError("ATIVO_NUMERO_SERIE_EM_USO", $"O número de série SN-3 já pertence ao Ativo {dono}.");
        Assert.Equal("BAIXADO", await factory.WithDbAsync(db => db.Ativos.Where(a => a.Id == _s.Ativo3).Select(a => a.Status).SingleAsync(Ct)));

        // Sem ativos_reversao_baixa alterar: 403 com a negação na trilha.
        await factory.GrantAsync("Operador", true, true, true, true, "ativos");
        await factory.GrantAsync("Operador", true, true, false, true, "ativos_reversao_baixa");
        var negado = await factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1).PostJsonAsync($"/api/v1/ativos/{_s.Ativo3}/reverter-baixa", new { justificativa = "x" });
        Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        Assert.True(await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == "acesso_negado_operacional" && a.ActorUserId == _s.Base.Ana
            && a.OldValues!.Contains("reverter-baixa"), Ct)));
    }

    // ── A importação do escopo contratado confere os mesmos limites ─────────────────────────────────────────────────

    [Fact]
    public async Task Importacao_do_escopo_recusa_o_item_com_Contrato_acima_de_50_e_Modelo_novo_sem_Codigo_do_Produto()
    {
        await factory.GrantAdminAsync("integracoes", "clientes", "vinculos_clientes");
        const string loja = """{"codigoTerceiros":"244/4","nomeFantasia":"Loja Centro","tipo":"loja","endereco":"Rua das Flores","numero":"100","bairro":"Centro","cidade":"Campinas","uf":"SP","cep":"13010000"}""";
        string Payload(string contrato, string modelo) => $$"""
            {"sourceSystem":"TECNOSET","externalId":"EXT-{{Guid.NewGuid():N}}",
             "cliente":{"cnpj":"12.345.678/0001-95","razaoSocial":"Cliente Integrado"},
             "projeto":{"codigoProjeto":"PRJ-1","nomeProjeto":"Projeto Ativo","dataInicio":"2026-01-01"},
             "contrato":{"numeroContrato":"{{contrato}}"},
             "itens":[{"externalItemId":"IT-1","loja":{{loja}},"fabricante":{"nome":"Dell"},"tipoAtivo":{"nome":"Notebook"},"modelo":{{modelo}},"quantidade":1}]}
            """;
        async Task<string> ErroDoItem(string json)
        {
            var response = await Admin().PostAsync("/api/v1/integracoes/escopo-contratado", Http.Body(json), Ct);
            var body = await response.JsonAsync();
            return body.GetProperty("data").GetProperty("items")[0].GetProperty("errors")[0].GetString()!;
        }

        Assert.Equal("Número do Contrato permite no máximo 50 caracteres.",
            await ErroDoItem(Payload(new string('C', 51), """{"nome":"Novo","partNumber":"PN-N","codigoTerceiros":"PRD-N"}""")));
        Assert.Equal("Modelo.codigoTerceiros (Código do Produto) é obrigatório para criar o Modelo.",
            await ErroDoItem(Payload("CT-OK", """{"nome":"Novo","partNumber":"PN-N"}""")));
        Assert.Equal("Modelo.partNumber: O campo Part Number permite no máximo 60 caracteres.",
            await ErroDoItem(Payload("CT-OK", $$"""{"nome":"Novo","partNumber":"{{new string('P', 61)}}","codigoTerceiros":"PRD-N"}""")));
    }
}
