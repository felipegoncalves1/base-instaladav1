using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.BaseInstalada.Domain.SolicitacoesOe;
using static Techub.BaseInstalada.Api.Tests.SolicitacoesOeTestData;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B13 — ABI-02 (Fila de Solicitações do OE), pelos critérios de aceite: a permissão <c>solicitacoes_oe</c> e a abrangência (não o Projeto
/// ativo), as situações e os indicadores, a lista padrão com os filtros e os contadores, o aviso na tela do ciclo, o resumo do cartão da página Início,
/// a exportação CSV e os três modos da fila. As solicitações chegam pela rota de entrada (ABI-01); as decisões são dado preparado no teste (ABI-04).
/// </summary>
public sealed class FilaOeB13ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;
    private int _p2;
    private int _c1;
    private int _c2;
    private int _c3;

    private const string Fila = "/api/v1/solicitacoes-oe";

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        await factory.GrantAdminAsync(SolicitacaoOeMessages.Module);
        await HabilitarAsync(factory);
        // Ciclos e Ativos alterados pela última vez antes da abertura das solicitações (01/11): o relógio volta para a gravação deles.
        factory.Time.Set(new DateTimeOffset(2026, 11, 1, 8, 0, 0, TimeSpan.FromHours(-3)));
        await factory.WithDbAsync(async db =>
        {
            foreach (var ativo in await db.Ativos.ToListAsync(Ct)) ativo.UpdatedAt = DateTime.MinValue; // o interceptor grava a hora do relógio
            return await db.SaveChangesAsync(Ct);
        });
        _p2 = await factory.WithDbAsync(async db =>
        {
            var p2 = new Projeto { BusinessUnitId = _s.Base.Bu1, CodigoProjeto = "PRJ-20", NomeProjeto = "Projeto Dois" };
            db.Projetos.Add(p2);
            await db.SaveChangesAsync(Ct);
            return p2.Id;
        });
        _c1 = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000001", _s.Ativo1, c => { c.ProjetoId = _s.Base.ProjetoAtivo; c.Status = "ATIVO"; });
        _c2 = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000002", _s.Ativo2, c => { c.ProjetoId = _s.Base.ProjetoAtivo; c.Status = "ATIVO"; });
        _c3 = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000003", _s.Ativo3, c => { c.ProjetoId = _p2; c.Status = "ATIVO"; });
        factory.Time.Set(null);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin(int? projetoAtivo = null) => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1, projetoAtivo);

    private HttpClient Ana(int? projetoAtivo = null) => factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1, projetoAtivo);

    private static async Task<JsonElement> Data(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.JsonAsync()).GetProperty("data");
    }

    private static List<string> Numeros(JsonElement fila) =>
        fila.GetProperty("itens").EnumerateArray().Select(i => i.GetProperty("numero_solicitacao").GetString()!).ToList();

    private static List<string> Indicadores(JsonElement item) =>
        item.GetProperty("indicadores").EnumerateArray().Select(i => i.GetProperty("codigo").GetString()!).ToList();

    private async Task Receber(JsonNode corpo) => Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(factory, corpo)).StatusCode);

    private static JsonObject MudancaDeProjeto(string numero, int cicloId, string serie, string projetoNovo) =>
        Cabecalho(numero, 1, SolicitacaoOeTipo.MudancaVinculo, "BU1", "2026-11-20T10:00:00-03:00",
            new JsonObject { ["codigoProjeto"] = projetoNovo, ["dataEfetiva"] = "2026-11-19" }, Item($"OE-C{cicloId}", serie, cicloId));

    private static JsonObject TrocaEndereco(string numero, int cicloOrigem, string serie) =>
        Cabecalho(numero, 1, SolicitacaoOeTipo.TrocaEndereco, "BU1", "2026-11-21T10:00:00-03:00",
            new JsonObject
            {
                ["codigoTerceirosDestino"] = "000200/01", ["dataSaidaLocalidadeOrigem"] = "2026-11-19", ["idCicloOeDestino"] = "OE-DEST",
                ["statusDestino"] = "PENDENTE",
            },
            new JsonArray(
                new JsonObject { ["idCicloOe"] = "OE-DEST", ["numeroSerie"] = serie, ["papel"] = "DESTINO" },
                new JsonObject { ["idCicloOe"] = $"OE-C{cicloOrigem}", ["numeroSerie"] = serie, ["cicloId"] = cicloOrigem, ["papel"] = "ORIGEM" }),
            new JsonObject { ["projeto"] = new JsonObject { ["codigo"] = "PRJ-1" } });

    // ── CA1: Permissão e escopo ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA1_sem_solicitacoes_oe_consultar_a_fila_nega_com_403_e_registra_a_negacao()
    {
        foreach (var rota in new[] { Fila, $"{Fila}/resumo", $"{Fila}/export" })
        {
            var resposta = await Ana().GetAsync(rota, Ct);
            Assert.Equal(HttpStatusCode.Forbidden, resposta.StatusCode);
            var detalhe = (await resposta.JsonAsync()).GetProperty("error").GetProperty("details")[0];
            Assert.Equal(("OPERATIONAL_PERMISSION_DENIED", SolicitacaoOeMessages.Module),
                (detalhe.GetProperty("code").GetString(), detalhe.GetProperty("moduleName").GetString()));
        }
        Assert.Equal(3, await factory.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.Action == "acesso_negado_operacional"
                                                                                && a.Entity == SolicitacaoOeMessages.Module, Ct)));
    }

    [Fact]
    public async Task CA1_abrangencia_so_P1_mudanca_P1_para_P2_e_Projeto_inexistente_so_para_quem_ve_todos()
    {
        await Receber(Inclusao("1", projeto: "PRJ-1"));
        await Receber(Inclusao("2", projeto: "PRJ-20"));
        await Receber(MudancaDeProjeto("3", _c1, "SN-1", "PRJ-20")); // do P1 (ciclo) para o P2 (proposto)
        await Receber(Inclusao("4", projeto: "PRJ09")); // Projeto que não existe na aplicação
        await factory.GrantAsync("Operador", false, true, false, false, SolicitacaoOeMessages.Module);

        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1, _s.Base.ProjetoAtivo);
        Assert.Equal(["1"], Numeros(await Data(await Ana().GetAsync($"{Fila}?modo=todas", Ct))));
        Assert.Equal(1, (await Data(await Ana().GetAsync($"{Fila}/resumo", Ct))).GetProperty("aguardando_analise").GetInt32());

        // "Todos os Projetos da empresa": as quatro, inclusive a do Projeto que não existe.
        Assert.Equal(["1", "2", "3", "4"], Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas", Ct))).Order().ToList());

        // Administrador global (mesmo com a abrangência restrita no vínculo): vê todos os Projetos da empresa.
        await factory.GrantGlobalAdminAsync(_s.Base.Ana);
        Assert.Contains("4", Numeros(await Data(await Ana().GetAsync($"{Fila}?modo=todas", Ct))));
    }

    [Fact]
    public async Task CA1_fila_segue_a_abrangencia_e_nao_o_Projeto_ativo_o_filtro_de_Projeto_restringe_e_limpo_mostra_todos()
    {
        await Receber(Inclusao("1", projeto: "PRJ-1"));
        await Receber(Inclusao("2", projeto: "PRJ-20"));
        await factory.GrantAsync("Operador", false, true, false, false, SolicitacaoOeMessages.Module);
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1, _s.Base.ProjetoAtivo, _p2);
        var ana = Ana(projetoAtivo: _s.Base.ProjetoAtivo);
        Assert.Equal(["1"], Numeros(await Data(await ana.GetAsync($"{Fila}?modo=todas&projeto_id={_s.Base.ProjetoAtivo}", Ct))));
        Assert.Equal(["1", "2"], Numeros(await Data(await ana.GetAsync($"{Fila}?modo=todas", Ct))).Order().ToList());
    }

    // ── CA2: Situações e indicadores ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA2_Atrasada_com_mais_de_3_dias_idade_3_e_a_versao_nova_nao_reinicia_a_contagem()
    {
        factory.Time.Set(new DateTimeOffset(2026, 11, 23, 10, 1, 0, TimeSpan.FromHours(-3)));
        await Receber(Inclusao("100", abertaEm: "2026-11-20T10:00:00-03:00"));
        await Receber(Inclusao("101", abertaEm: "2026-11-20T10:02:00-03:00")); // 2 dias e 23h59
        var itens = (await Data(await Admin().GetAsync($"{Fila}?modo=todas", Ct))).GetProperty("itens").EnumerateArray().ToList();
        var atrasada = itens.Single(i => i.GetProperty("numero_solicitacao").GetString() == "100");
        Assert.True(atrasada.GetProperty("atrasada").GetBoolean());
        Assert.Equal(3, atrasada.GetProperty("idade_dias").GetInt32());
        Assert.Contains("ATRASADA", Indicadores(atrasada));
        var noPrazo = itens.Single(i => i.GetProperty("numero_solicitacao").GetString() == "101");
        Assert.False(noPrazo.GetProperty("atrasada").GetBoolean());
        Assert.Equal(2, noPrazo.GetProperty("idade_dias").GetInt32());

        // A versão 2, registrada em 22/11, não reinicia a contagem.
        var v2 = Inclusao("100", versao: 2, abertaEm: "2026-11-20T10:00:00-03:00");
        v2["versaoRegistradaEm"] = "2026-11-22T09:00:00-03:00";
        await Receber(v2);
        var depois = (await Data(await Admin().GetAsync($"{Fila}?modo=todas&numero=100", Ct))).GetProperty("itens")[0];
        Assert.Equal((2, true, 3), (depois.GetProperty("versao").GetInt32(), depois.GetProperty("atrasada").GetBoolean(), depois.GetProperty("idade_dias").GetInt32()));
    }

    [Fact]
    public async Task CA2_dependente_de_solicitacao_Aguardando_analise_aparece_Bloqueada_por_dependencia()
    {
        await Receber(Inclusao("100"));
        var dependente = Inclusao("101");
        dependente["dependeDe"] = new JsonArray("100");
        await Receber(dependente);
        var item = (await Data(await Admin().GetAsync($"{Fila}?modo=todas&numero=101", Ct))).GetProperty("itens")[0];
        Assert.Contains("BLOQUEADA_DEPENDENCIA", Indicadores(item));
        Assert.Equal(["101"], Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&indicador=BLOQUEADA_DEPENDENCIA", Ct))));

        // Decidida a 100 (dado preparado no teste — ABI-04), a 101 deixa de estar bloqueada.
        await AlterarAsync(factory, "100", s => { s.Situacao = SolicitacaoOeSituacao.Confirmada; s.VersaoDecidida = 1; });
        var liberada = (await Data(await Admin().GetAsync($"{Fila}?modo=todas&numero=101", Ct))).GetProperty("itens")[0];
        Assert.DoesNotContain("BLOQUEADA_DEPENDENCIA", Indicadores(liberada));
    }

    [Fact]
    public async Task CA2_ciclo_alterado_na_aplicacao_depois_da_abertura_mostra_Alterada_na_Base_Instalada()
    {
        await Receber(Encerramento("700", _c1, "SN-1", "PRJ-1"));
        var antes = (await Data(await Admin().GetAsync($"{Fila}?modo=todas", Ct))).GetProperty("itens")[0];
        Assert.DoesNotContain("ALTERADA_NA_BASE_INSTALADA", Indicadores(antes));

        // O ciclo muda na aplicação (a hora da alteração é depois de "Aberta em").
        await factory.WithDbAsync(async db =>
        {
            (await db.BaseInstaladaCiclos.SingleAsync(c => c.Id == _c1, Ct)).Observacao = "Ajuste na Base Instalada";
            return await db.SaveChangesAsync(Ct);
        });
        var depois = (await Data(await Admin().GetAsync($"{Fila}?modo=todas", Ct))).GetProperty("itens")[0];
        Assert.Contains("ALTERADA_NA_BASE_INSTALADA", Indicadores(depois));
        Assert.Equal(["700"], Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&indicador=ALTERADA_NA_BASE_INSTALADA", Ct))));
    }

    [Fact]
    public async Task CA2_cadastro_ausente_e_obsoleta_e_falha_na_entrega_sao_indicadores_e_filtros()
    {
        await Receber(Inclusao("1", projeto: "PRJ-1", partNumber: "PN-INEXISTENTE", serie: "SN-1")); // o Ativo SN-1 existe; o Modelo não
        await Receber(Inclusao("2", projeto: "PRJ-1", partNumber: "PN-INEXISTENTE", serie: "SN-NOVO"));
        await factory.WithDbAsync(async db =>
        {
            (await db.ModelosAtivo.FirstAsync(Ct)).PartNumber = "PN-OK";
            return await db.SaveChangesAsync(Ct);
        });
        await Receber(Inclusao("3", projeto: "PRJ-1", partNumber: "PN-OK", serie: "SN-2"));
        await AlterarAsync(factory, "3", s => s.RespostaSituacao = SolicitacaoOeResposta.FalhaEntrega);
        Assert.Equal(["1", "2"], Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&indicador=CADASTRO_AUSENTE", Ct))).Order().ToList());
        var fila = await Data(await Admin().GetAsync($"{Fila}?modo=todas&indicador=FALHA_ENTREGA", Ct));
        Assert.Equal(["3"], Numeros(fila));
        Assert.Equal(1, fila.GetProperty("contadores").GetProperty("falha_entrega").GetInt32());
        Assert.Equal("FALHA_ENTREGA", fila.GetProperty("itens")[0].GetProperty("resposta_situacao").GetString());
    }

    // ── CA3: Lista, filtros e contadores ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA3_sem_filtro_so_as_quatro_situacoes_em_aberto_com_as_atrasadas_primeiro()
    {
        factory.Time.Set(new DateTimeOffset(2026, 11, 23, 12, 0, 0, TimeSpan.FromHours(-3)));
        await Receber(Inclusao("A", abertaEm: "2026-11-18T10:00:00-03:00")); // atrasada
        await Receber(Inclusao("B", abertaEm: "2026-11-19T10:00:00-03:00")); // atrasada (Em reanálise)
        await Receber(Inclusao("C", abertaEm: "2026-11-21T13:00:00-03:00")); // no prazo (Aguardando correção no OE)
        await Receber(Inclusao("D", abertaEm: "2026-11-10T10:00:00-03:00")); // Confirmada
        await Receber(Inclusao("E", abertaEm: "2026-11-11T10:00:00-03:00")); // Recusada
        await Receber(Inclusao("F", abertaEm: "2026-11-12T10:00:00-03:00")); // Conflito de versão
        await AlterarAsync(factory, "B", s => s.Situacao = SolicitacaoOeSituacao.EmReanalise);
        await AlterarAsync(factory, "C", s => s.Situacao = SolicitacaoOeSituacao.AguardandoCorrecaoOe);
        await AlterarAsync(factory, "D", s => { s.Situacao = SolicitacaoOeSituacao.Confirmada; s.VersaoDecidida = 1; });
        await AlterarAsync(factory, "E", s => { s.Situacao = SolicitacaoOeSituacao.Recusada; s.VersaoDecidida = 1; });
        await AlterarAsync(factory, "F", s =>
        {
            s.Situacao = SolicitacaoOeSituacao.ConflitoVersao;
            s.VersaoDecidida = 1;
            s.ConflitoSituacao = SolicitacaoOeConflito.EmConciliacao;
        });

        var padrao = await Data(await Admin().GetAsync($"{Fila}?modo=todas", Ct));
        Assert.Equal(["F", "A", "B", "C"], Numeros(padrao));
        var contadores = padrao.GetProperty("contadores");
        Assert.Equal(["aguardando_analise", "em_reanalise", "aguardando_correcao_oe", "conflito_versao", "atrasadas", "falha_entrega"], contadores.Keys());
        Assert.Equal((1, 1, 1, 1, 3, 0), (contadores.GetProperty("aguardando_analise").GetInt32(), contadores.GetProperty("em_reanalise").GetInt32(),
            contadores.GetProperty("aguardando_correcao_oe").GetInt32(), contadores.GetProperty("conflito_versao").GetInt32(),
            contadores.GetProperty("atrasadas").GetInt32(), contadores.GetProperty("falha_entrega").GetInt32()));

        // Todas as situações: as atrasadas primeiro e, depois, da mais antiga para a mais nova.
        Assert.Equal(["F", "A", "B", "D", "E", "C"], Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&situacao=todas", Ct))));
        // O contador é um filtro rápido: a situação filtrada.
        Assert.Equal(["B"], Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&situacao=EM_REANALISE", Ct))));
        Assert.Equal(["D", "E"], Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&situacao=CONFIRMADA,RECUSADA", Ct))));
        // As colunas da lista.
        var linha = padrao.GetProperty("itens")[1];
        Assert.Equal(["id", "numero_solicitacao", "versao", "versao_decidida", "tipo_operacao", "tipo_rotulo", "situacao", "situacao_rotulo", "ativo_id",
            "numero_serie", "ciclo_id", "ciclo_codigo", "id_ciclo_oe", "projeto_id", "projeto_codigo", "projeto_nome", "numero_contrato",
            "loja_codigo_terceiros", "loja_nome", "aberta_em", "idade_dias", "atrasada", "responsavel_oe_nome", "indicadores", "resposta_situacao",
            "conflito_situacao", "decidida_por_nome", "decidida_em", "motivo_reanalise", "solicitacao_relacionada"], linha.Keys());
        Assert.Equal(("Inclusão de ciclo", "Aguardando análise", "Fulano do OE", "PRJ-1", "Projeto Ativo"), (linha.GetProperty("tipo_rotulo").GetString(),
            linha.GetProperty("situacao_rotulo").GetString(), linha.GetProperty("responsavel_oe_nome").GetString(),
            linha.GetProperty("projeto_codigo").GetString(), linha.GetProperty("projeto_nome").GetString()));
        linha.GetProperty("aberta_em").AssertIsoUtc();
        Assert.Equal(JsonValueKind.Null, linha.GetProperty("ciclo_codigo").ValueKind); // na Inclusão de ciclo, só o ID do Ciclo no OE
        Assert.Equal("OE-A", linha.GetProperty("id_ciclo_oe").GetString());
    }

    [Fact]
    public async Task CA3_contador_Atrasadas_com_4_e_o_filtro_somente_atrasadas_mostra_as_4()
    {
        factory.Time.Set(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.FromHours(-3)));
        foreach (var (numero, aberta) in new[] { ("1", "2026-11-20"), ("2", "2026-11-21"), ("3", "2026-11-22"), ("4", "2026-11-23"), ("5", "2026-11-29") })
            await Receber(Inclusao(numero, abertaEm: $"{aberta}T10:00:00-03:00"));
        var fila = await Data(await Admin().GetAsync($"{Fila}?modo=todas", Ct));
        Assert.Equal(4, fila.GetProperty("contadores").GetProperty("atrasadas").GetInt32());
        var atrasadas = await Data(await Admin().GetAsync($"{Fila}?modo=todas&somente_atrasadas=1", Ct));
        Assert.Equal(["1", "2", "3", "4"], Numeros(atrasadas));
        Assert.Equal(4, atrasadas.GetProperty("total").GetInt32());
        Assert.Equal(["1", "2", "3", "4"], Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&indicador=ATRASADA", Ct))));
    }

    [Fact]
    public async Task CA3_filtro_por_numero_de_serie_usa_a_serie_normalizada_e_os_demais_filtros()
    {
        await Receber(Inclusao("1", serie: "abc  123"));
        await Receber(Inclusao("2", serie: "XYZ 9"));
        Assert.Equal(["1"], Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&numero_serie={Uri.EscapeDataString("ABC 123")}", Ct))));
        Assert.Equal(["1"], Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&numero_serie={Uri.EscapeDataString(" abc 123 ")}", Ct))));
        Assert.Equal(["2"], Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&numero=2", Ct))));
        Assert.Equal(["1", "2"], Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&tipo=INCLUSAO_CICLO&aberta_de=2026-11-20&aberta_ate=2026-11-20", Ct))));
        Assert.Empty(Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&aberta_de=2026-11-21", Ct))));
        Assert.Empty(Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&tipo=TROCA_TECNICA", Ct))));
    }

    [Fact]
    public async Task CA3_busca_unica_contem_em_cada_campo_identificador_inclusive_nos_itens_da_versao_vigente_e_nos_contadores()
    {
        await Receber(Inclusao("7001", projeto: "PRJ-1", serie: "SN-INC-1", idCicloOe: "OE-INC-1"));
        await Receber(Encerramento("7002", _c2, "SN-2", "PRJ-1"));
        await Receber(Inclusao("7003", projeto: "PRJ-20", serie: "SN-INC-3", idCicloOe: "OE-INC-3"));
        await AlterarAsync(factory, "7001", s => (s.NumeroContrato, s.LojaNome, s.NumeroSerieProposto) = ("CT-9001", "Loja Paulista", "PROPOSTO-77"));
        await AlterarAsync(factory, "7002", s => s.LojaCodigoTerceiros = "000100/01"); // Cliente Alfa (Nome Fantasia "Sede Alfa")
        // A 7003: o cabeçalho com outros identificadores; o item da versão vigente com os do OE e o ciclo C3 — a busca casa pelo item.
        await AlterarAsync(factory, "7003", s => (s.IdCicloOe, s.NumeroSerie, s.NumeroSerieProposto) = ("OE-CAB-3", "SN-CAB-3", "SN-CAB-3"));
        await factory.WithDbAsync(async db =>
        {
            var ids = await db.SolicitacoesOe.Where(s => s.NumeroSolicitacao == "7002" || s.NumeroSolicitacao == "7003")
                .ToDictionaryAsync(s => s.NumeroSolicitacao, s => s.Id, Ct);
            (await db.SolicitacaoOeItens.SingleAsync(i => i.SolicitacaoId == ids["7003"], Ct)).CicloId = _c3;
            (await db.SolicitacaoOeItens.SingleAsync(i => i.SolicitacaoId == ids["7002"], Ct)).CicloId = null; // a 7002 casa pelo ciclo do cabeçalho
            return await db.SaveChangesAsync(Ct);
        });

        async Task<List<string>> Buscar(string busca) =>
            Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&busca={Uri.EscapeDataString(busca)}", Ct))).Order().ToList();

        Assert.Equal(["7002"], await Buscar("7002"));             // Nº da solicitação
        Assert.Equal(["7001"], await Buscar("ct-90"));            // Contrato
        Assert.Equal(["7001"], await Buscar("PAULISTA"));         // nome da loja informado pelo OE
        Assert.Equal(["7002"], await Buscar("000100"));           // Código de Terceiros da loja
        Assert.Equal(["7002"], await Buscar("sede alf"));         // Nome Fantasia do Cliente da loja
        Assert.Equal(["7002"], await Buscar("cliente alfa"));     // Razão Social do Cliente da loja
        Assert.Equal(["7003"], await Buscar("prj-20"));           // código do Projeto
        Assert.Equal(["7003"], await Buscar("projeto dois"));     // nome do Projeto (pelo código)
        Assert.Equal(["7001"], await Buscar("oe-inc-1"));         // ID do Ciclo no OE do cabeçalho
        Assert.Equal(["7002"], await Buscar("000002"));           // código do ciclo do cabeçalho (BI-2026-000002)
        Assert.Equal(["7002"], await Buscar("sn-2"));             // número de série do item principal
        Assert.Equal(["7001"], await Buscar("proposto-77"));      // número de série proposto
        Assert.Equal(["7003"], await Buscar("oe-inc-3"));         // ID do Ciclo no OE do item
        Assert.Equal(["7003"], await Buscar("sn-inc-3"));         // número de série do item
        Assert.Equal(["7003"], await Buscar("000003"));           // código do ciclo do item (BI-2026-000003)
        Assert.Empty(await Buscar("nada-casa"));
        Assert.Equal(["7001", "7002", "7003"], await Buscar("   ")); // vazia = sem filtro

        // Junto com os filtros antigos (que mantêm a semântica) e nos contadores do topo.
        Assert.Equal(["7001"], Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&busca=prj-1&contrato=CT-9001", Ct))));
        Assert.Empty(Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&busca=7002&numero=7001", Ct))));
        var fila = await Data(await Admin().GetAsync($"{Fila}?modo=todas&busca=sn-inc", Ct));
        Assert.Equal((2, 2), (fila.GetProperty("total").GetInt32(), fila.GetProperty("contadores").GetProperty("aguardando_analise").GetInt32()));
        Assert.Equal(["PRJ-20 — Projeto Dois"], (await Data(await Admin().GetAsync($"{Fila}?busca=000003", Ct))).GetProperty("grupos").EnumerateArray()
            .Select(g => g.GetProperty("titulo").GetString()));

        // A exportação CSV respeita a busca.
        var csv = await Admin().GetAsync($"{Fila}/export?busca=paulista", Ct);
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        var linhas = Encoding.UTF8.GetString((await csv.Content.ReadAsByteArrayAsync(Ct))[3..]).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("7001 / v1;", Assert.Single(linhas.Skip(1)), StringComparison.Ordinal);

        // Só os itens da versão vigente contam.
        await factory.WithDbAsync(async db =>
        {
            var id = await db.SolicitacoesOe.Where(s => s.NumeroSolicitacao == "7003").Select(s => s.Id).SingleAsync(Ct);
            (await db.SolicitacaoOeItens.SingleAsync(i => i.SolicitacaoId == id, Ct)).Versao = 99;
            return await db.SaveChangesAsync(Ct);
        });
        Assert.Empty(await Buscar("sn-inc-3"));
    }

    // ── CA4: Aviso no ciclo e cartão ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA4_ciclo_com_solicitacao_Aguardando_analise_mostra_o_aviso_e_a_edicao_continua_disponivel()
    {
        await Receber(Encerramento("700", _c1, "SN-1", "PRJ-1"));
        // Pelo Ativo do ciclo (o item traz só o número de série).
        await Receber(Cabecalho("701", 1, SolicitacaoOeTipo.CorrecaoDados, "BU1", "2026-11-21T10:00:00-03:00",
            new JsonObject { ["dataEnvio"] = "2026-11-01" }, Item("OE-X", "sn-1"), new JsonObject { ["projeto"] = new JsonObject { ["codigo"] = "PRJ-1" } }));
        await Receber(Encerramento("702", _c1, "SN-1", "PRJ-1"));
        await AlterarAsync(factory, "702", s => { s.Situacao = SolicitacaoOeSituacao.Recusada; s.VersaoDecidida = 1; }); // decidida: sem aviso

        var avisos = (await (await Admin().GetAsync($"/api/v1/base-instalada/{_c1}/solicitacoes-oe", Ct)).JsonAsync())
            .AssertSuccess("Solicitações do OE do ciclo.").EnumerateArray().ToList();
        Assert.Equal(["700", "701"], avisos.Select(a => a.GetProperty("numero_solicitacao").GetString()));
        Assert.Equal("Há Solicitação do OE em análise para este ciclo: nº 700 (Encerramento)", avisos[0].GetProperty("aviso").GetString());
        Assert.Equal("Há Solicitação do OE em análise para este ciclo: nº 701 (Correção de dados)", avisos[1].GetProperty("aviso").GetString());
        Assert.Empty((await Data(await Admin().GetAsync($"/api/v1/base-instalada/{_c2}/solicitacoes-oe", Ct))).EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await Admin().GetAsync("/api/v1/base-instalada/999999/solicitacoes-oe", Ct)).StatusCode);

        // O aviso não bloqueia a edição do ciclo.
        var ciclo = await CicloTestData.CicloAsync(factory, _c1);
        var edicao = await Admin().PutAsync($"/api/v1/base-instalada/{_c1}",
            Http.Body($$"""{"observacao":"Editado com solicitação em análise","version":{{ciclo.Version}}}"""), Ct);
        Assert.Equal(HttpStatusCode.OK, edicao.StatusCode);
    }

    [Fact]
    public async Task CA4_cartao_da_pagina_Inicio_com_Aguardando_analise_e_Atrasadas()
    {
        factory.Time.Set(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.FromHours(-3)));
        await Receber(Inclusao("1", abertaEm: "2026-11-20T10:00:00-03:00"));
        await Receber(Inclusao("2", abertaEm: "2026-11-29T10:00:00-03:00"));
        await Receber(Inclusao("3", abertaEm: "2026-11-29T10:00:00-03:00"));
        await AlterarAsync(factory, "3", s => s.Situacao = SolicitacaoOeSituacao.EmReanalise);
        var resumo = (await (await Admin().GetAsync($"{Fila}/resumo", Ct)).JsonAsync()).AssertSuccess(SolicitacaoOeMessages.Resumo);
        // Bloco B14: o cartão também traz as próximas a analisar (ligadas à análise — ABI-03), na ordem da fila (as atrasadas primeiro).
        Assert.Equal(["aguardando_analise", "em_reanalise", "atrasadas", "proximas"], resumo.Keys());
        Assert.Equal((2, 1, 1), (resumo.GetProperty("aguardando_analise").GetInt32(), resumo.GetProperty("em_reanalise").GetInt32(),
            resumo.GetProperty("atrasadas").GetInt32()));
        Assert.Equal(["1", "2", "3"], resumo.GetProperty("proximas").EnumerateArray().Select(p => p.GetProperty("numero_solicitacao").GetString()!).ToList());
        Assert.True(resumo.GetProperty("proximas")[0].GetProperty("atrasada").GetBoolean());
    }

    // ── CA5: Exportação ─────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA5_exportacao_CSV_traz_so_as_linhas_filtradas_com_as_colunas_da_lista()
    {
        await Receber(Inclusao("1", projeto: "PRJ-1", serie: "SN-A"));
        await Receber(Inclusao("2", projeto: "PRJ-20", serie: "SN-B"));
        var resposta = await Admin().GetAsync($"{Fila}/export?projeto_id={_s.Base.ProjetoAtivo}", Ct);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal("text/csv", resposta.Content.Headers.ContentType!.MediaType);
        var bytes = await resposta.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);
        var linhas = Encoding.UTF8.GetString(bytes[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries)
            .SelectMany(l => l.Split('\n', StringSplitOptions.RemoveEmptyEntries)).ToList();
        Assert.Equal("Nº / versão;Tipo;Ativo;Ciclo;Projeto / Contrato;Loja;Aberta em;Idade (dias);Responsável no OE;Situação;Decidida por / em", linhas[0]);
        var dado = Assert.Single(linhas.Skip(1));
        Assert.StartsWith("1 / v1;Inclusão de ciclo;SN-A;OE OE-1;PRJ-1;;20/11/2026 10:00;", dado, StringComparison.Ordinal);
        Assert.Contains("Aguardando análise", dado, StringComparison.Ordinal);
        Assert.Contains("solicitacoes-oe-", resposta.Content.Headers.ContentDisposition!.ToString(), StringComparison.Ordinal);
    }

    // ── CA6: Organização da fila ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task CA6_modos_Por_Projeto_Por_ciclo_e_Todas_com_os_mesmos_filtros()
    {
        factory.Time.Set(new DateTimeOffset(2026, 11, 23, 12, 0, 0, TimeSpan.FromHours(-3)));
        await Receber(Encerramento("10", _c1, "SN-1", "PRJ-1", abertaEm: "2026-11-22T10:00:00-03:00")); // C1, no prazo
        await Receber(TrocaEndereco("11", _c1, "SN-1")); // C1 (o ciclo de origem), no prazo
        await Receber(Encerramento("12", _c2, "SN-2", "PRJ-1", abertaEm: "2026-11-22T11:00:00-03:00")); // C2
        await Receber(Encerramento("13", _c3, "SN-3", "PRJ-20", abertaEm: "2026-11-15T10:00:00-03:00")); // C3 do P2, atrasada
        await Receber(Inclusao("14", projeto: "PRJ09", abertaEm: "2026-11-22T10:00:00-03:00", idCicloOe: "OE-NOVO"));

        // Por Projeto (padrão): um grupo por Projeto, com os contadores; o grupo com atrasada primeiro; o Projeto inexistente forma o seu grupo.
        var porProjeto = await Data(await Admin().GetAsync(Fila, Ct));
        Assert.Equal("projeto", porProjeto.GetProperty("modo").GetString());
        var grupos = porProjeto.GetProperty("grupos").EnumerateArray().ToList();
        Assert.Equal(["PRJ-20 — Projeto Dois", "PRJ-1 — Projeto Ativo", "PRJ09 — não cadastrado na Base Instalada"],
            grupos.Select(g => g.GetProperty("titulo").GetString()));
        Assert.Equal((1, 0, 1), (grupos[0].GetProperty("contadores").GetProperty("aguardando_analise").GetInt32(),
            grupos[0].GetProperty("contadores").GetProperty("em_reanalise").GetInt32(), grupos[0].GetProperty("contadores").GetProperty("atrasadas").GetInt32()));
        Assert.Equal((3, 3, 0), (grupos[1].GetProperty("total").GetInt32(), grupos[1].GetProperty("contadores").GetProperty("aguardando_analise").GetInt32(),
            grupos[1].GetProperty("contadores").GetProperty("atrasadas").GetInt32()));
        Assert.True(grupos[2].GetProperty("nao_cadastrado").GetBoolean());
        Assert.Empty(porProjeto.GetProperty("itens").EnumerateArray());

        // Por ciclo: C1 com duas (o Encerramento e a Troca de Endereço, no grupo do ciclo de origem), C2 com uma, a Inclusão no grupo do ID do OE.
        var porCiclo = (await Data(await Admin().GetAsync($"{Fila}?modo=ciclo", Ct))).GetProperty("grupos").EnumerateArray()
            .ToDictionary(g => g.GetProperty("titulo").GetString()!, g => g.GetProperty("itens").EnumerateArray()
                .Select(i => i.GetProperty("numero_solicitacao").GetString()!).ToList());
        Assert.Equal(["11", "10"], porCiclo["BI-2026-000001"]); // dentro do grupo, a ordem padrão (a mais antiga primeiro)
        Assert.Equal(["12"], porCiclo["BI-2026-000002"]);
        Assert.Equal(["13"], porCiclo["BI-2026-000003"]);
        Assert.Equal(["14"], porCiclo["ID do Ciclo no OE OE-NOVO"]);

        // Todas: a lista sem agrupamento, com os mesmos filtros (o filtro de Projeto; sem ele, "Todos os Projetos").
        var todas = await Data(await Admin().GetAsync($"{Fila}?modo=todas", Ct));
        Assert.Empty(todas.GetProperty("grupos").EnumerateArray());
        Assert.Equal(5, todas.GetProperty("total").GetInt32());
        Assert.Equal(["10", "11", "12"], Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&projeto_id={_s.Base.ProjetoAtivo}", Ct))).Order().ToList());
        var soP1 = (await Data(await Admin().GetAsync($"{Fila}?projeto_id={_s.Base.ProjetoAtivo}", Ct))).GetProperty("grupos");
        Assert.Equal(["PRJ-1 — Projeto Ativo"], soP1.EnumerateArray().Select(g => g.GetProperty("titulo").GetString()));

        // Filtro pelo ciclo C1 (código na aplicação ou ID do Ciclo no OE).
        Assert.Equal(["10", "11"], Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&ciclo=BI-2026-000001", Ct))).Order().ToList());
        Assert.Equal(["14"], Numeros(await Data(await Admin().GetAsync($"{Fila}?modo=todas&ciclo=OE-NOVO", Ct))));
        var linhaDaTroca = (await Data(await Admin().GetAsync($"{Fila}?modo=todas&numero=11", Ct))).GetProperty("itens")[0];
        Assert.Equal(("BI-2026-000001", _c1, "000200/01", "cliente beta"), (linhaDaTroca.GetProperty("ciclo_codigo").GetString(),
            linhaDaTroca.GetProperty("ciclo_id").GetInt32(), linhaDaTroca.GetProperty("loja_codigo_terceiros").GetString(),
            linhaDaTroca.GetProperty("loja_nome").GetString()));
        Assert.Equal(_s.Ativo1, linhaDaTroca.GetProperty("ativo_id").GetInt32());
    }
}
