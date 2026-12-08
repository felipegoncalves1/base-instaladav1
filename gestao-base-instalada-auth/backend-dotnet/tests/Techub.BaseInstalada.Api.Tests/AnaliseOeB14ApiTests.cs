using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using static Techub.BaseInstalada.Api.Tests.SolicitacoesOeTestData;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B14 — ABI-03 (Análise da Solicitação de Conciliação), pelos critérios de aceite: a comparação (Muda, Igual e Divergente; a Inclusão de ciclo com
/// "—"; os dois ciclos da Troca de Endereço), as verificações que impedem e os alertas (a mesma função da confirmação), a prévia dos cadastros a criar
/// (D-010: o que existe nunca muda; o que falta é criado com os dados do OE ou impede com os motivos da tela do cadastro), os documentos, as versões e a
/// permissão (a abrangência, não o Projeto ativo).
/// </summary>
public sealed class AnaliseOeB14ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;
    private int _p2;
    private const string Fila = "/api/v1/solicitacoes-oe";

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        await factory.GrantAdminAsync(SolicitacaoOeMessages.Module, "clientes");
        await HabilitarAsync(factory);
        _p2 = await factory.WithDbAsync(async db =>
        {
            var p2 = new Projeto { BusinessUnitId = _s.Base.Bu1, CodigoProjeto = "PRJ-20", NomeProjeto = "Projeto Dois", DataInicio = new DateTime(2026, 1, 1) };
            db.Projetos.Add(p2);
            (await db.Projetos.SingleAsync(p => p.Id == _s.Base.ProjetoAtivo, Ct)).DataInicio = new DateTime(2026, 1, 1);
            db.Tecnologias.Add(new Tecnologia().Preencher(_s.Base.Bu1, "Laser", null));
            var modelo = await db.ModelosAtivo.FirstAsync(Ct);
            db.ModelosAtivo.Add(ModeloAtivo.Create(_s.Base.Bu1, modelo.FabricanteId, null, modelo.TipoAtivoId, "Modelo PN-001", "PN-001", "PRD-001", null));
            await db.SaveChangesAsync(Ct);
            return p2.Id;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin(int? projetoAtivo = null) => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1, projetoAtivo);

    private async Task<int> ReceberAsync(JsonObject corpo)
    {
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(factory, corpo)).StatusCode);
        return (await SolicitacoesAsync(factory, corpo["numeroSolicitacao"]!.GetValue<string>())).Single().Id;
    }

    private async Task<JsonElement> AnaliseAsync(int id, string query = "", HttpClient? cliente = null)
    {
        var resposta = await (cliente ?? Admin()).GetAsync($"{Fila}/{id}{query}", Ct);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (await resposta.JsonAsync()).AssertSuccess(SolicitacaoOeMessages.AnaliseCarregada);
    }

    private static List<(string Codigo, string Resultado, string Mensagem)> Verificacoes(JsonElement a) =>
        a.GetProperty("verificacoes").EnumerateArray()
            .Select(v => (v.GetProperty("codigo").GetString()!, v.GetProperty("resultado").GetString()!, v.GetProperty("mensagem").GetString()!)).ToList();

    private static JsonElement Linha(JsonElement a, string campo, string bloco = "ciclo") =>
        a.GetProperty("comparacao").EnumerateArray().Single(b => b.GetProperty("chave").GetString() == bloco).GetProperty("linhas").EnumerateArray()
            .Single(l => l.GetProperty("campo").GetString() == campo);

    private static JsonElement Previa(JsonElement a, string cadastro) =>
        a.GetProperty("cadastros").EnumerateArray().Single(c => c.GetProperty("cadastro").GetString() == cadastro);

    private static JsonObject Loja(string codigo, string cnpj) => new()
    {
        ["codigoTerceiros"] = codigo, ["razaoSocial"] = "Loja Nova Ltda", ["nomeFantasia"] = "Loja Nova", ["cnpj"] = cnpj,
        ["endereco"] = new JsonObject
        {
            ["logradouro"] = "Rua Nova", ["numero"] = "10", ["bairro"] = "Centro", ["cidade"] = "Campinas", ["uf"] = "SP", ["cep"] = "13010000",
        },
    };

    /// <summary>Inclusão de ciclo com os dados informados (Pendente, Projeto PRJ-1, Modelo PN-001 cadastrado), ajustada por <paramref name="ajustar"/>.</summary>
    private static JsonObject Inclusao(string numero, Action<JsonObject, JsonObject>? ajustar = null, string serie = "SN-NOVO")
    {
        var dados = new JsonObject { ["numeroSerie"] = serie, ["partNumber"] = "PN-001", ["codigoProjeto"] = "PRJ-1", ["status"] = "PENDENTE" };
        var cadastros = new JsonObject { ["projeto"] = new JsonObject { ["codigo"] = "PRJ-1", ["nome"] = "Projeto Ativo" } };
        ajustar?.Invoke(dados, cadastros);
        return Cabecalho(numero, 1, SolicitacaoOeTipo.InclusaoCiclo, "BU1", "2026-11-20T10:00:00-03:00", dados, Item($"OE-{numero}", serie), cadastros);
    }

    private Task<int> CicloAsync(string codigo, int ativo, Action<BaseInstaladaCiclo>? ajustar = null) =>
        CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, codigo, ativo, c =>
        {
            c.ProjetoId = _s.Base.ProjetoAtivo;
            c.ContratoId = _s.Base.Contrato;
            c.ClienteId = _s.Cliente;
            c.Status = CicloStatus.Ativo;
            c.DataAtivacao = new DateTime(2026, 6, 1);
            ajustar?.Invoke(c);
        });

    // ── CA1: Comparação ─────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA1_correcao_da_Data_de_Envio_muda_e_com_o_atual_diferente_do_anterior_no_OE_fica_divergente()
    {
        var ciclo = await CicloAsync("BI-2026-000101", _s.Ativo1, c => c.DataNfSaida = new DateTime(2026, 11, 10));
        var corpo = Cabecalho("501", 1, SolicitacaoOeTipo.CorrecaoDados, "BU1", "2026-11-20T10:00:00-03:00",
            new JsonObject { ["dataEnvio"] = "2026-11-12" }, Item("OE-C1", "SN-1", ciclo));
        corpo["valoresAnterioresOe"] = new JsonObject { ["dataEnvio"] = "2026-11-10" };
        var id = await ReceberAsync(corpo);

        var linha = Linha(await AnaliseAsync(id), "dataEnvio");
        Assert.Equal(("10/11/2026", "10/11/2026", "12/11/2026", "MUDA", "Muda"), (linha.GetProperty("antes_oe").GetString(), linha.GetProperty("atual").GetString(),
            linha.GetProperty("proposto").GetString(), linha.GetProperty("situacao").GetString(), linha.GetProperty("situacao_rotulo").GetString()));

        await factory.WithDbAsync(async db =>
        {
            (await db.BaseInstaladaCiclos.SingleAsync(c => c.Id == ciclo, Ct)).DataNfSaida = new DateTime(2026, 11, 11);
            return await db.SaveChangesAsync(Ct);
        });
        linha = Linha(await AnaliseAsync(id), "dataEnvio");
        Assert.Equal(("10/11/2026", "11/11/2026", "12/11/2026", "DIVERGENTE"), (linha.GetProperty("antes_oe").GetString(), linha.GetProperty("atual").GetString(),
            linha.GetProperty("proposto").GetString(), linha.GetProperty("situacao").GetString()));
    }

    [Fact]
    public async Task CA1_inclusao_mostra_o_atual_como_traco_e_tudo_muda_e_a_troca_de_endereco_mostra_origem_e_destino()
    {
        var inclusao = await AnaliseAsync(await ReceberAsync(Inclusao("502")));
        var linhas = inclusao.GetProperty("comparacao")[0].GetProperty("linhas").EnumerateArray().ToList();
        Assert.NotEmpty(linhas);
        Assert.All(linhas, l => Assert.Equal((JsonValueKind.Null, "MUDA"), (l.GetProperty("atual").ValueKind, l.GetProperty("situacao").GetString())));

        var origem = await CicloAsync("BI-2026-000102", _s.Ativo1);
        var troca = Cabecalho("503", 1, SolicitacaoOeTipo.TrocaEndereco, "BU1", "2026-11-20T10:00:00-03:00",
            new JsonObject
            {
                ["codigoTerceirosDestino"] = "000200/01", ["dataSaidaLocalidadeOrigem"] = "2026-11-19", ["idCicloOeDestino"] = "OE-DEST", ["statusDestino"] = "PENDENTE",
            },
            new JsonArray(new JsonObject { ["idCicloOe"] = "OE-C1", ["numeroSerie"] = "SN-1", ["cicloId"] = origem, ["papel"] = "ORIGEM" },
                new JsonObject { ["idCicloOe"] = "OE-DEST", ["numeroSerie"] = "SN-1", ["papel"] = "DESTINO" }),
            new JsonObject { ["projeto"] = new JsonObject { ["codigo"] = "PRJ-1" } });
        var a = await AnaliseAsync(await ReceberAsync(troca));
        Assert.Equal(["origem", "destino"], a.GetProperty("comparacao").EnumerateArray().Select(b => b.GetProperty("chave").GetString()!).ToList());
        Assert.Equal(("000100/01", "000200/01"), (Linha(a, "codigoTerceirosDestino", "destino").GetProperty("atual").GetString(),
            Linha(a, "codigoTerceirosDestino", "destino").GetProperty("proposto").GetString()));
        // Bloco B15 (ABI-06): a decisão da Troca de Endereço passou a existir — a análise não tem mais o impedimento "decisão não disponível" e o
        // Confirmar fica habilitado (a loja de destino existe e tem Vínculo de Cliente vigente com o Projeto).
        Assert.DoesNotContain(Verificacoes(a), v => v.Resultado == "IMPEDE");
        Assert.True(a.GetProperty("acoes").GetProperty("pode_decidir").GetBoolean());
        Assert.True(a.GetProperty("pode_confirmar").GetBoolean());
    }

    // ── CA2: Verificações que impedem e a prévia dos cadastros ─────────────────────────────────────────────────────

    [Fact]
    public async Task CA2_projeto_que_falta_com_dados_completos_e_alerta_com_a_previa_e_o_existente_com_outro_nome_so_informa()
    {
        var id = await ReceberAsync(Inclusao("510", (d, c) =>
        {
            d["codigoProjeto"] = "PRJ01";
            c["projeto"] = new JsonObject { ["codigo"] = "PRJ01", ["nome"] = "Projeto Um", ["dataInicio"] = "2026-01-01" };
        }));
        var a = await AnaliseAsync(id);
        Assert.Contains(("CADASTRO_A_CRIAR", "ALERTA", "Projeto PRJ01 não existe na Base Instalada e será criado na confirmação, com os dados recebidos do OE."),
            Verificacoes(a));
        var projeto = Previa(a, SolicitacaoOeCadastro.Projeto);
        Assert.Equal("CRIAR", projeto.GetProperty("situacao").GetString());
        Assert.Contains(projeto.GetProperty("dados").EnumerateArray(), d => d.GetProperty("rotulo").GetString() == "Nome" && d.GetProperty("valor").GetString() == "Projeto Um");
        Assert.True(a.GetProperty("pode_confirmar").GetBoolean());

        // O Projeto PRJ-1 existe com o nome "Projeto Ativo": não é cadastro a criar; a diferença do nome recebido aparece só como informação.
        var existente = await AnaliseAsync(await ReceberAsync(Inclusao("511", (_, c) => c["projeto"]!["nome"] = "Projeto A.")));
        Assert.DoesNotContain(Verificacoes(existente), v => v.Mensagem.StartsWith("Projeto PRJ-1", StringComparison.Ordinal));
        var previa = Previa(existente, SolicitacaoOeCadastro.Projeto);
        Assert.Equal("EXISTE", previa.GetProperty("situacao").GetString());
        var diferenca = previa.GetProperty("diferencas")[0];
        Assert.Equal(("Nome", "Projeto Ativo", "Projeto A."), (diferenca.GetProperty("rotulo").GetString(), diferenca.GetProperty("na_base_instalada").GetString(),
            diferenca.GetProperty("recebido").GetString()));
    }

    [Fact]
    public async Task CA2_loja_com_CNPJ_invalido_impede_e_depois_de_cadastrada_pela_tela_deixa_de_impedir()
    {
        var id = await ReceberAsync(Inclusao("512", (d, c) =>
        {
            d["codigoTerceiros"] = "000244/04";
            c["loja"] = Loja("000244/04", "11444777000162");
        }));
        var a = await AnaliseAsync(id);
        Assert.Contains(("CADASTRO_INSUFICIENTE", "IMPEDE",
                "Cliente 000244/04 não existe na Base Instalada, e os dados recebidos do OE não bastam para criá-lo: O CNPJ informado é inválido. Complete o cadastro antes de confirmar."),
            Verificacoes(a));
        Assert.False(a.GetProperty("pode_confirmar").GetBoolean());
        var loja = Previa(a, SolicitacaoOeCadastro.Loja);
        Assert.Equal("INSUFICIENTE", loja.GetProperty("situacao").GetString());
        Assert.StartsWith("/clientes?action=new&codigo_terceiros=000244%2F04", loja.GetProperty("link").GetString());

        // O analista cadastra a loja pela tela de Clientes e usa "Verificar de novo": a análise passa a mostrar a loja cadastrada.
        var criada = await Admin().PostAsJsonAsync("/api/v1/clientes", new
        {
            razao_social = "Loja Cadastrada Ltda", nome_fantasia = "Loja Cadastrada", cnpj = "11444777000161", endereco = "Rua Nova", numero = "10",
            bairro = "Centro", cidade = "Campinas", uf = "SP", cep = "13010000", codigo_terceiros = "000244/04",
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, criada.StatusCode);
        a = await AnaliseAsync(id);
        Assert.DoesNotContain(Verificacoes(a), v => v.Codigo == SolicitacaoOeVerificacaoCodigo.CadastroInsuficiente);
        Assert.Equal("EXISTE", Previa(a, SolicitacaoOeCadastro.Loja).GetProperty("situacao").GetString());
    }

    [Fact]
    public async Task CA2_loja_nova_mostra_o_Vinculo_de_Cliente_com_o_Projeto_sem_Contrato_com_a_vigencia_do_Projeto()
    {
        var a = await AnaliseAsync(await ReceberAsync(Inclusao("513", (d, c) =>
        {
            d["codigoTerceiros"] = "000245/01";
            c["loja"] = Loja("000245/01", "11444777000161");
        })));
        Assert.Equal("CRIAR", Previa(a, SolicitacaoOeCadastro.Loja).GetProperty("situacao").GetString());
        var dados = Previa(a, SolicitacaoOeCadastro.VinculoCliente).GetProperty("dados").EnumerateArray()
            .ToDictionary(d => d.GetProperty("rotulo").GetString()!, d => d.GetProperty("valor").GetString());
        Assert.Equal(("PRJ-1", "sem Contrato", "01/01/2026", "sem fim"), (dados["Projeto"], dados["Contrato"], dados["Vigência Inicial"], dados["Vigência Final"]));
        Assert.Contains(Verificacoes(a), v => v.Mensagem == "Cliente 000245/01 não existe na Base Instalada e será criado na confirmação, com os dados recebidos do OE.");
    }

    [Fact]
    public async Task CA2_modelo_que_falta_sem_o_Tipo_de_Ativo_impede_e_com_o_Tipo_escolhido_vira_alerta_de_cadastro_a_criar()
    {
        var id = await ReceberAsync(Inclusao("514", (d, c) =>
        {
            d["partNumber"] = "PN-NOVO";
            c["modelo"] = new JsonObject { ["partNumber"] = "PN-NOVO", ["codigoProduto"] = "PRD-NOVO", ["nome"] = "Modelo Novo", ["fabricante"] = "dell", ["tecnologia"] = "Laser" };
        }));
        var a = await AnaliseAsync(id);
        Assert.Contains(("CADASTRO_INSUFICIENTE", "IMPEDE", "Informe o Tipo de Ativo do Modelo PN-NOVO."), Verificacoes(a));
        Assert.False(a.GetProperty("pode_confirmar").GetBoolean());
        var tipo = a.GetProperty("tipos_ativo")[0].GetProperty("id").GetInt32();

        a = await AnaliseAsync(id, $"?tipo_ativo_id={tipo}");
        Assert.DoesNotContain(Verificacoes(a), v => v.Mensagem.StartsWith("Informe o Tipo de Ativo", StringComparison.Ordinal));
        Assert.Contains(("CADASTRO_A_CRIAR", "ALERTA", "Modelo PN-NOVO não existe na Base Instalada e será criado na confirmação, com os dados recebidos do OE."),
            Verificacoes(a));
        Assert.True(a.GetProperty("pode_confirmar").GetBoolean());

        // Fabricante que não existe: dados insuficientes, com o motivo.
        var b = await AnaliseAsync(await ReceberAsync(Inclusao("515", (d, c) =>
        {
            d["partNumber"] = "PN-OUTRO";
            c["modelo"] = new JsonObject { ["partNumber"] = "PN-OUTRO", ["codigoProduto"] = "PRD-OUTRO", ["nome"] = "Outro", ["fabricante"] = "Acme", ["tecnologia"] = "Laser" };
        })), $"?tipo_ativo_id={tipo}");
        Assert.Contains(Verificacoes(b), v => v.Mensagem.Contains("Fabricante Acme não existe na Base Instalada.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CA2_passagem_fora_da_tabela_versao_substituida_e_dependencia_nao_decidida_impedem()
    {
        var encerrado = await CicloAsync("BI-2026-000103", _s.Ativo1, c => { c.Status = CicloStatus.Encerrado; c.Situacao = CicloSituacao.Encerrado; });
        var mudanca = Cabecalho("520", 1, SolicitacaoOeTipo.MudancaStatus, "BU1", "2026-11-20T10:00:00-03:00",
            new JsonObject { ["statusNovo"] = "ATIVO", ["dataEfetiva"] = "2026-11-19", ["dataImplantacao"] = "2026-11-19" }, Item("OE-C1", "SN-1", encerrado));
        var a = await AnaliseAsync(await ReceberAsync(mudanca));
        Assert.Contains(("TRANSICAO_FORA_DA_TABELA", "IMPEDE", "A passagem de Encerrado para Ativo não é permitida."), Verificacoes(a));
        Assert.False(a.GetProperty("pode_confirmar").GetBoolean());

        // Versão 1 aberta e a versão 2 recebida: "Verificar de novo" na versão 1 mostra que ela foi substituída (e a tela oferece a 2).
        var id = await ReceberAsync(Inclusao("521"));
        var v2 = Inclusao("521", (d, _) => d["status"] = "PENDENTE");
        v2["versao"] = 2;
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(factory, v2)).StatusCode);
        var v1 = await AnaliseAsync(id, "?versao=1");
        Assert.Contains(("VERSAO_VIGENTE", "IMPEDE", "Esta versão foi substituída pela versão 2."), Verificacoes(v1));
        Assert.Equal((1, 2, true), (v1.GetProperty("versao").GetInt32(), v1.GetProperty("versao_vigente").GetInt32(), v1.GetProperty("somente_leitura").GetBoolean()));

        // Depende de outra Aguardando análise.
        await ReceberAsync(Inclusao("522", serie: "SN-522"));
        var dependente = Inclusao("523", serie: "SN-523");
        dependente["dependeDe"] = new JsonArray("522");
        var d523 = await AnaliseAsync(await ReceberAsync(dependente));
        Assert.Contains(("DEPENDENCIA_NAO_DECIDIDA", "IMPEDE", "Depende da solicitação nº 522, ainda Aguardando análise."), Verificacoes(d523));
        Assert.Equal("522", d523.GetProperty("dependencias").GetProperty("depende_de")[0].GetProperty("numero_solicitacao").GetString());
        Assert.Contains("nº 522", d523.GetProperty("dependencias").GetProperty("ordem").GetString());
        Assert.False(d523.GetProperty("pode_confirmar").GetBoolean());
    }

    [Fact]
    public async Task CA2_ciclo_vigente_Projeto_Bloqueado_Contrato_Encerrado_e_Ativo_Baixado_impedem_a_Inclusao()
    {
        var vigente = await CicloAsync("BI-2026-000104", _s.Ativo1);
        var a = await AnaliseAsync(await ReceberAsync(Inclusao("530", (d, _) =>
        {
            d["status"] = "ATIVO";
            d["numeroContrato"] = "CT-001";
            d["codigoTerceiros"] = "000100/01";
            d["dataImplantacao"] = "2026-11-05";
        }, serie: "SN-1")));
        Assert.Contains(("CICLO_VIGENTE", "IMPEDE", "O Ativo SN-1 já tem o ciclo vigente BI-2026-000104."), Verificacoes(a));

        var baixado = await AnaliseAsync(await ReceberAsync(Inclusao("531", serie: "SN-9")));
        Assert.Contains(("ATIVO_STATUS", "IMPEDE", "O Ativo está Baixado."), Verificacoes(baixado));

        await factory.WithDbAsync(async db =>
        {
            (await db.Projetos.SingleAsync(p => p.Id == _s.Base.ProjetoAtivo, Ct)).Status = ProjetoStatus.Bloqueado;
            (await db.Contratos.SingleAsync(c => c.Id == _s.Base.Contrato, Ct)).Status = ContratoStatus.Encerrado;
            return await db.SaveChangesAsync(Ct);
        });
        var bloqueado = await AnaliseAsync(await ReceberAsync(Inclusao("532", (d, _) => d["numeroContrato"] = "CT-001", serie: "SN-532")));
        Assert.Contains(("PROJETO_NAO_ATIVO", "IMPEDE", "O Projeto PRJ-1 está Bloqueado e não aceita ciclo novo."), Verificacoes(bloqueado));
        Assert.Contains(("CONTRATO_NAO_ATIVO", "IMPEDE", "O Contrato CT-001 está Encerrado e não aceita ciclo novo."), Verificacoes(bloqueado));
        Assert.False(bloqueado.GetProperty("pode_confirmar").GetBoolean());
        _ = vigente;
    }

    [Fact]
    public async Task CA2_vinculo_da_loja_impede_a_passagem_a_Ativo_e_nao_e_conferido_no_Encerramento()
    {
        // Vínculo da loja beta com o PRJ-1 até 31/10/2026 (o de 2020 sem fim é trocado).
        await factory.WithDbAsync(async db =>
        {
            var vinculo = await db.VinculosClientes.SingleAsync(v => v.ClienteId == _s.ClienteB, Ct);
            vinculo.VigenciaFinal = new DateTime(2026, 10, 31);
            return await db.SaveChangesAsync(Ct);
        });
        var implantacao = await CicloAsync("BI-2026-000105", _s.Ativo2, c =>
        {
            c.ClienteId = _s.ClienteB;
            c.Status = CicloStatus.EmImplantacao;
            c.DataAtivacao = null;
        });
        var aAtivo = Cabecalho("540", 1, SolicitacaoOeTipo.MudancaStatus, "BU1", "2026-11-20T10:00:00-03:00",
            new JsonObject { ["statusNovo"] = "ATIVO", ["dataEfetiva"] = "2026-11-05", ["dataImplantacao"] = "2026-11-05" }, Item("OE-C2", "SN-2", implantacao));
        var a = await AnaliseAsync(await ReceberAsync(aAtivo));
        Assert.Contains(("LOJA_VINCULO", "IMPEDE", "A loja cliente beta não tem Vínculo de Cliente vigente com o Projeto PRJ-1 na data da operação."), Verificacoes(a));
        Assert.False(a.GetProperty("pode_confirmar").GetBoolean());

        var ativo = await CicloAsync("BI-2026-000106", _s.Ativo3, c => c.ClienteId = _s.ClienteB);
        var encerramento = await AnaliseAsync(await ReceberAsync(Encerramento("541", ativo, "SN-3", "PRJ-1")));
        Assert.DoesNotContain(Verificacoes(encerramento), v => v.Codigo == SolicitacaoOeVerificacaoCodigo.LojaVinculo);
        Assert.True(encerramento.GetProperty("pode_confirmar").GetBoolean());
    }

    // ── CA3: Alertas ────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA3_cancelamento_com_NF_contrato_vencido_e_ciclo_alterado_depois_da_abertura_sao_alertas()
    {
        var implantacao = await CicloAsync("BI-2026-000107", _s.Ativo1, c => { c.Status = CicloStatus.EmImplantacao; c.DataAtivacao = null; c.NfSaida = "999"; });
        var cancelamento = Cabecalho("550", 1, SolicitacaoOeTipo.Cancelamento, "BU1", "2026-11-20T10:00:00-03:00",
            new JsonObject { ["dataCancelamento"] = "2026-11-19", ["motivo"] = "Cancelado no OE" }, Item("OE-C1", "SN-1", implantacao));
        var id = await ReceberAsync(cancelamento);
        // O ciclo é alterado na aplicação depois da abertura, pela edição (o evento entra no Bloco 4).
        Assert.Equal(HttpStatusCode.OK, (await Admin().PutAsJsonAsync($"/api/v1/base-instalada/{implantacao}", new { observacao = "Ajuste" }, Ct)).StatusCode);
        var a = await AnaliseAsync(id);
        var v = Verificacoes(a);
        Assert.Contains(("CANCELAMENTO_COM_NF", "ALERTA", "O ciclo tem NF de Envio. Confirme o cancelamento só depois da regularização fiscal."), v);
        Assert.Contains(v, x => x.Codigo == "ALTERADA_NA_BASE_INSTALADA" && x.Resultado == "ALERTA" && x.Mensagem.Contains("por Usuário admin", StringComparison.Ordinal));
        Assert.Contains(a.GetProperty("alteracoes").EnumerateArray(), e => e.GetProperty("evento").GetString() == "ciclo.alterado"
                                                                           && e.GetProperty("campos")[0].GetProperty("campo").GetString() == "observacao");
        Assert.True(a.GetProperty("pode_confirmar").GetBoolean());
        Assert.True(a.GetProperty("acoes").GetProperty("exige_regularizacao_fiscal").GetBoolean());

        await factory.WithDbAsync(async db =>
        {
            (await db.Contratos.SingleAsync(c => c.Id == _s.Base.Contrato, Ct)).DataFim = new DateTime(2026, 1, 31);
            return await db.SaveChangesAsync(Ct);
        });
        var vencido = await AnaliseAsync(await ReceberAsync(Inclusao("551", (d, _) => d["numeroContrato"] = "CT-001")));
        Assert.Contains(("CONTRATO_VENCIDO", "ALERTA", "O Contrato CT-001 está com a data de fim vencida."), Verificacoes(vencido));
        Assert.True(vencido.GetProperty("pode_confirmar").GetBoolean());
    }

    // ── CA4: Documentos e versões ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA4_devolucao_com_XML_mostra_o_DANFE_e_baixa_o_XML_e_tres_versoes_com_os_campos_que_mudaram()
    {
        var devolucao = await CicloAsync("BI-2026-000108", _s.Ativo1, c => { c.Status = CicloStatus.EmProcessoDevolucao; c.MotivoDevolucao = "Fim"; });
        JsonObject Corpo(int versao, string motivo) =>
            Cabecalho("560", versao, SolicitacaoOeTipo.Devolucao, "BU1", "2026-11-20T10:00:00-03:00",
                new JsonObject
                {
                    ["statusNovo"] = "DEVOLVIDO", ["dataDevolucao"] = "2026-11-19", ["motivoDevolucao"] = motivo,
                    ["nfDevolucao"] = new JsonObject { ["numero"] = "1234", ["serie"] = "1", ["dataEmissao"] = "2026-11-19", ["chaveAcesso"] = NfeSamples.Chave },
                }, Item("OE-C1", "SN-1", devolucao));
        var v1 = Corpo(1, "Fim do contrato");
        v1["documentos"] = new JsonArray(new JsonObject { ["tipo"] = "NF_DEVOLUCAO_XML", ["nomeArquivo"] = "nf-devolucao.xml", ["conteudo"] = NfeSamples.Xml });
        var id = await ReceberAsync(v1);
        var a = await AnaliseAsync(id);
        Assert.Equal(("NF_DEVOLUCAO_XML", "XML da NF de devolução"), (a.GetProperty("documentos")[0].GetProperty("tipo").GetString(),
            a.GetProperty("documentos")[0].GetProperty("rotulo").GetString()));
        var xml = await Admin().GetAsync($"{Fila}/{id}/documentos/0?formato=xml", Ct);
        Assert.Equal(HttpStatusCode.OK, xml.StatusCode);
        Assert.Contains("<nfeProc", await xml.Content.ReadAsStringAsync(Ct));
        var danfe = await Admin().GetAsync($"{Fila}/{id}/documentos/0?formato=danfe", Ct);
        Assert.Equal(HttpStatusCode.OK, danfe.StatusCode);
        Assert.Equal("application/pdf", danfe.Content.Headers.ContentType!.MediaType);
        Assert.Equal(HttpStatusCode.NotFound, (await Admin().GetAsync($"{Fila}/{id}/documentos/5", Ct)).StatusCode);

        foreach (var (versao, motivo) in new[] { (2, "Fim do contrato"), (3, "Troca de fornecedor") })
        {
            var corpo = Corpo(versao, motivo);
            corpo["documentos"] = v1["documentos"]!.DeepClone();
            if (versao == 2) corpo["justificativa"] = "Corrigido";
            Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(factory, corpo)).StatusCode);
        }
        var versoes = (await AnaliseAsync(id)).GetProperty("versoes").EnumerateArray().ToList();
        Assert.Equal([1, 2, 3], versoes.Select(v => v.GetProperty("versao").GetInt32()).ToList());
        Assert.Equal(["SUBSTITUIDA", "SUBSTITUIDA", "VIGENTE"], versoes.Select(v => v.GetProperty("situacao").GetString()).ToList());
        Assert.Equal(["Justificativa do OE"], versoes[1].GetProperty("campos_alterados").EnumerateArray().Select(c => c.GetString()).ToList());
        Assert.Contains("Motivo da devolução", versoes[2].GetProperty("campos_alterados").EnumerateArray().Select(c => c.GetString()));
        var antiga = await AnaliseAsync(id, "?versao=1");
        Assert.True(antiga.GetProperty("somente_leitura").GetBoolean());
        Assert.False(antiga.GetProperty("acoes").GetProperty("pode_decidir").GetBoolean());
    }

    // ── CA5: Permissão ──────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA5_sem_acesso_ao_Projeto_403_e_com_o_Projeto_ativo_P1_a_solicitacao_do_P2_da_abrangencia_abre()
    {
        var c3 = await CicloAsync("BI-2026-000109", _s.Ativo3, c => { c.ProjetoId = _p2; c.ContratoId = null; });
        var id = await ReceberAsync(Encerramento("570", c3, "SN-3", "PRJ-20"));
        // Projeto ativo P1, solicitação do P2 (abrangência "Todos os Projetos"): abre.
        Assert.Equal("570", (await AnaliseAsync(id, cliente: Admin(_s.Base.ProjetoAtivo))).GetProperty("numero_solicitacao").GetString());

        // Ana só com o P1 na abrangência: 403 projeto-fora-do-contexto, com a negação na trilha.
        await factory.GrantAsync("Operador", false, true, false, false, SolicitacaoOeMessages.Module);
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1, _s.Base.ProjetoAtivo);
        var negada = await factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1).GetAsync($"{Fila}/{id}", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, negada.StatusCode);
        Assert.Equal("projeto-fora-do-contexto", (await negada.JsonAsync()).GetProperty("error").GetProperty("code").GetString());
        Assert.True(await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(l => l.Action == "acesso_negado_operacional" && l.Entity == "oe_solicitacoes", Ct)));
        Assert.Equal(HttpStatusCode.NotFound, (await Admin().GetAsync($"{Fila}/999999", Ct)).StatusCode);
    }
}
