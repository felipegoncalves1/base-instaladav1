using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Localidades;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Bloco B08 (CLI-07) — conversão das Localidades e dos vínculos atuais pelos critérios de aceite: o relatório de verificação (impedimentos e
/// pendências), a conversão numa só transação (lojas, cliente pai, ciclos e Vínculos de Cliente com as origens), a preservação (histórico e tabelas
/// antigas) e a retirada da Localidade (rota e módulo de permissão). Relatório e execução só do administrador global.
/// </summary>
public sealed class LocalidadesConversaoApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _seed = null!;

    public async ValueTask InitializeAsync()
    {
        _seed = await factory.ResetAsync();
        await factory.GrantAdminAsync("clientes", "vinculos_clientes", "localidades");
        await factory.GrantGlobalAdminAsync(_seed.Admin);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_seed.Admin, "admin", _seed.Bu1);

    private const string Rota = "/api/v1/clientes/conversao-localidades";

    private async Task<JsonElement> RelatorioAsync() =>
        (await (await Admin().GetAsync(Rota, Ct)).JsonAsync()).AssertSuccess("Relatório da conversão das Localidades.");

    private Task<int> ClienteAsync(string razaoSocial, string cnpj = "11222333000181", string? codigo = null, string status = "ATIVO") =>
        factory.WithDbAsync(async db =>
        {
            var cliente = Cliente.Create(_seed.Bu1, razaoSocial, null, cnpj, $"Rua {razaoSocial}, 1", codigo, status);
            db.Clientes.Add(cliente);
            await db.SaveChangesAsync(Ct);
            return cliente.Id;
        });

    private Task<int> LocalidadeAsync(int clienteId, string nome, string? codigo, string? codigoLocalidade, string numero, string status = "ATIVO") =>
        factory.WithDbAsync(async db =>
        {
            var localidade = new Localidade
            {
                BusinessUnitId = _seed.Bu1, ClienteId = clienteId, Nome = nome, CodigoTerceiros = codigo, CodigoLocalidade = codigoLocalidade,
                TipoLocalidade = "LOJA", Endereco = $"Rua {nome}", Numero = numero, Bairro = "Centro", Cidade = "Campinas", Estado = "SP", Cep = "13010000",
                Status = status,
            };
            db.Localidades.Add(localidade);
            await db.SaveChangesAsync(Ct);
            return localidade.Id;
        });

    private Task<int> CicloAsync(string codigo, int clienteId, int? localidadeId, Action<BaseInstaladaCiclo>? configure = null) =>
        factory.WithDbAsync(async db =>
        {
            var ativo = new Domain.Ativos.Ativo { BusinessUnitId = _seed.Bu1, Descricao = $"Ativo {codigo}", NumeroSerie = $"SN-{codigo}" };
            db.Ativos.Add(ativo);
            await db.SaveChangesAsync(Ct);
            var ciclo = new BaseInstaladaCiclo
            {
                BusinessUnitId = _seed.Bu1, CicloCodigo = codigo, AtivoId = ativo.Id, ClienteId = clienteId, LocalidadeId = localidadeId,
                ProjetoId = _seed.ProjetoAtivo, DataInicio = new DateTime(2026, 6, 11), Monitoramento = true,
            };
            configure?.Invoke(ciclo);
            db.BaseInstaladaCiclos.Add(ciclo);
            await db.SaveChangesAsync(Ct);
            return ciclo.Id;
        });

    private Task<int> LigacaoProjetoAsync(int clienteId, bool ativa = true, DateTime? desativadaEm = null) =>
        factory.WithDbAsync(async db =>
        {
            var link = new ClienteProjeto { BusinessUnitId = _seed.Bu1, ClienteId = clienteId, ProjetoId = _seed.ProjetoAtivo, Ativo = ativa, DeletedAt = desativadaEm };
            db.ClienteProjetos.Add(link);
            await db.SaveChangesAsync(Ct);
            return link.Id;
        });

    private static IEnumerable<(string Origem, int Id, string Motivo)> Itens(JsonElement lista) =>
        lista.EnumerateArray().Select(i => (i.GetProperty("origem").GetString()!, i.GetProperty("id").GetInt32(), i.GetProperty("motivo").GetString()!));

    // ── 1. Verificação ──

    [Fact]
    public async Task CA1_codigos_45_2_e_000045_02_na_mesma_empresa_sao_duplicidade_e_a_conversao_nao_roda()
    {
        var pai = await ClienteAsync("Rede Dup");
        var l1 = await LocalidadeAsync(pai, "L1", "45/2", null, "1");
        var l2 = await LocalidadeAsync(pai, "L2", "000045/02", null, "2");

        var relatorio = await RelatorioAsync();
        Assert.Equal(["conversao_executada", "conversao_executada_em", "resumo", "impedimentos", "pendencias"], relatorio.Keys());
        var impedimentos = Itens(relatorio.GetProperty("impedimentos")).ToList();
        Assert.Contains(("localidade", l1, "CODIGO_REPETIDO"), impedimentos);
        Assert.Contains(("localidade", l2, "CODIGO_REPETIDO"), impedimentos);
        Assert.Contains("000045/02", relatorio.GetProperty("impedimentos")[0].GetProperty("descricao_motivo").GetString());

        var response = await Admin().PostAsync(Rota, null, Ct);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        (await response.JsonAsync()).AssertError("CONVERSION_BLOCKED_BY_REPORT",
            "A conversão das Localidades não roda: há impedimentos no relatório de verificação. Corrija a origem e execute de novo.");
        Assert.Equal(1, await factory.WithDbAsync(db => db.Clientes.CountAsync(Ct))); // nada convertido
        Assert.False(await factory.WithDbAsync(db => db.SystemConfigs.AnyAsync(c => c.ConfigKey == "CLIENTES_CONVERSAO_CLI07", Ct)));
    }

    [Fact]
    public async Task CA1_localidade_sem_codigo_vai_as_pendencias_e_a_inativa_com_ciclo_ativo_e_impedimento()
    {
        var pai = await ClienteAsync("Rede P");
        var semCodigo = await LocalidadeAsync(pai, "Loja Norte", null, "0012", "3");
        var pendencia = Itens((await RelatorioAsync()).GetProperty("pendencias")).Single(i => i.Origem == "localidade");
        Assert.Equal(("localidade", semCodigo, "CODIGO_PENDENTE"), pendencia);
        Assert.Empty((await RelatorioAsync()).GetProperty("impedimentos").EnumerateArray()); // a conversão pode rodar

        var inativa = await LocalidadeAsync(pai, "Loja Fechada", "200/1", null, "4", status: "INATIVO");
        await CicloAsync("BI-2026-000900", pai, inativa, c => c.Status = CicloStatus.Ativo);
        Assert.Contains(("localidade", inativa, "LOCALIDADE_INATIVA_COM_CICLO"), Itens((await RelatorioAsync()).GetProperty("impedimentos")));
        Assert.Equal(HttpStatusCode.Conflict, (await Admin().PostAsync(Rota, null, Ct)).StatusCode);
    }

    [Fact]
    public async Task Relatorio_e_conversao_sao_so_do_administrador_global()
    {
        await factory.GrantGlobalAdminAsync(_seed.Admin, false);
        foreach (var response in new[] { await Admin().GetAsync(Rota, Ct), await Admin().PostAsync(Rota, null, Ct) })
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            (await response.JsonAsync()).AssertError("GLOBAL_ADMIN_REQUIRED", "Acesso restrito ao administrador global.");
        }
    }

    // ── 2 a 4. Conversão, preservação e retirada ──

    [Fact]
    public async Task CA2_CA3_CA4_conversao_cria_as_lojas_reponta_os_ciclos_cria_os_vinculos_preserva_e_retira_a_Localidade()
    {
        var rede = await ClienteAsync("Rede X");
        var centro = await LocalidadeAsync(rede, "Loja Centro", "100/1", "C1", "10");
        var sul = await LocalidadeAsync(rede, "Loja Sul", "100/2", "S1", "20");
        var norte = await LocalidadeAsync(rede, "Loja Norte", null, "0012", "30");
        var y1 = await CicloAsync("BI-2026-000001", rede, centro, c => { c.DataNfSaida = new DateTime(2026, 3, 10); c.Status = CicloStatus.Ativo; });
        var y2 = await CicloAsync("BI-2026-000002", rede, centro, c => c.DataAtivacao = new DateTime(2026, 3, 20));
        var y3 = await CicloAsync("BI-2026-000003", rede, sul); // só a data_inicio de 11/06/2026 da carga da planilha
        var ligacaoRede = await LigacaoProjetoAsync(rede);
        // Cliente sem Localidade, com ciclo próprio e a ligação antiga desativada: continua, com o código completado, e o vínculo vem Encerrado.
        var solo = await ClienteAsync("Cliente Solo", cnpj: "11444777000161", codigo: "77/1");
        await CicloAsync("BI-2026-000004", solo, null, c => c.DataNfSaida = new DateTime(2026, 1, 5));
        var ligacaoSolo = await LigacaoProjetoAsync(solo, ativa: false, desativadaEm: new DateTime(2026, 4, 1, 9, 0, 0));

        var relatorio = await RelatorioAsync();
        Assert.Empty(relatorio.GetProperty("impedimentos").EnumerateArray());
        Assert.Contains(("cliente_projetos", ligacaoRede, "SEM_DATA_CONFIAVEL"), Itens(relatorio.GetProperty("pendencias"))); // a Loja Sul
        Assert.Contains(("localidade", norte, "CODIGO_PENDENTE"), Itens(relatorio.GetProperty("pendencias")));
        Assert.Equal("""{"clientes_a_criar":3,"clientes_pai_a_inativar":1,"codigos_a_completar":1,"ciclos_a_repontar":3,"vinculos_a_criar":2,"vinculos_juntados":0}""",
            relatorio.GetProperty("resumo").GetRawText());

        var response = await Admin().PostAsync(Rota, null, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var resumo = (await response.JsonAsync()).AssertSuccess("Conversão das Localidades executada.");
        Assert.Equal((3, 3, 2, 1), (resumo.GetProperty("clientes_criados").GetInt32(), resumo.GetProperty("ciclos_repontados").GetInt32(),
            resumo.GetProperty("vinculos_criados").GetInt32(), resumo.GetProperty("clientes_pai_inativados").GetInt32()));

        // Dois Clientes (lojas) com o Nome Fantasia da Localidade e a Razão Social da Rede X; cada ciclo na sua loja.
        var lojas = await factory.WithDbAsync(db => db.Clientes.Where(c => c.LocalidadeOrigemId != null).OrderBy(c => c.LocalidadeOrigemId).ToListAsync(Ct));
        Assert.Equal(["Loja Centro", "Loja Sul", "Loja Norte"], lojas.Select(l => l.NomeFantasia));
        Assert.All(lojas, l => Assert.Equal(("Rede X", "11222333000181", "13010-000", "LOJA", "ATIVO", "INTERNO"),
            (l.RazaoSocial, l.Cnpj, l.Cep, l.Tipo, l.Status, l.Origem)));
        var (lojaCentro, lojaSul, lojaNorte) = (lojas[0], lojas[1], lojas[2]);
        Assert.Equal(("000100/01", true, "C1"), (lojaCentro.CodigoTerceiros, lojaCentro.CodigoTerceirosConferido, lojaCentro.CodigoLojaPlanilha));
        var ciclos = await factory.WithDbAsync(db => db.BaseInstaladaCiclos.Where(c => c.Id == y1 || c.Id == y2 || c.Id == y3).OrderBy(c => c.Id).ToListAsync(Ct));
        Assert.Equal([lojaCentro.Id, lojaCentro.Id, lojaSul.Id], ciclos.Select(c => c.ClienteId!.Value));
        Assert.Equal([centro, centro, sul], ciclos.Select(c => c.LocalidadeId!.Value)); // o localidade_id fica preservado

        // A Rede X fica Inativa, com a observação "Convertido em lojas", sem Vínculo de Cliente.
        var redeX = await factory.WithDbAsync(db => db.Clientes.SingleAsync(c => c.Id == rede, Ct));
        Assert.Equal(("INATIVO", "Convertido em lojas"), (redeX.Status, redeX.Observacao));
        // A Loja Norte, sem código: pendente, com o aviso e o "Código da loja na planilha".
        Assert.Equal(((string?)null, "0012"), (lojaNorte.CodigoTerceiros, lojaNorte.CodigoLojaPlanilha));
        Assert.Contains("Código de Terceiros obrigatório", lojaNorte.Avisos());
        // O cliente sem Localidade continua, com o código completado e conferido.
        var clienteSolo = await factory.WithDbAsync(db => db.Clientes.SingleAsync(c => c.Id == solo, Ct));
        Assert.Equal(("ATIVO", "000077/01", true), (clienteSolo.Status, clienteSolo.CodigoTerceiros, clienteSolo.CodigoTerceirosConferido));

        // Vínculos: a Loja Centro com P1, Ativo, desde a menor data (10/03/2026), com a ligação de origem; a Loja Sul sem vínculo (sem data);
        // a ligação desativada do Cliente Solo vira Vínculo Encerrado com a Vigência Final na data da desativação.
        var vinculos = await factory.WithDbAsync(db => db.VinculosClientes.OrderBy(v => v.Id).ToListAsync(Ct));
        Assert.Equal(2, vinculos.Count);
        var vCentro = vinculos.Single(v => v.ClienteId == lojaCentro.Id);
        Assert.Equal((_seed.ProjetoAtivo, (int?)null, new DateTime(2026, 3, 10), (DateTime?)null, "ATIVO"),
            (vCentro.ProjetoId, vCentro.ContratoId, vCentro.VigenciaInicial, vCentro.VigenciaFinal, vCentro.Status));
        var vSolo = vinculos.Single(v => v.ClienteId == solo);
        Assert.Equal((new DateTime(2026, 1, 5), (DateTime?)new DateTime(2026, 4, 1), "ENCERRADO"), (vSolo.VigenciaInicial, vSolo.VigenciaFinal, vSolo.Status));
        Assert.DoesNotContain(vinculos, v => v.ClienteId == rede || v.ClienteId == lojaSul.Id);
        var origens = await factory.WithDbAsync(db => db.VinculosClientesOrigens.OrderBy(o => o.Id).ToListAsync(Ct));
        Assert.Contains(origens, o => o.VinculoClienteId == vCentro.Id && o.TabelaOrigem == "cliente_projetos" && o.RegistroOrigemId == ligacaoRede);
        Assert.Contains(origens, o => o.VinculoClienteId == vSolo.Id && o.TabelaOrigem == "cliente_projetos" && o.RegistroOrigemId == ligacaoSolo);

        // 3. Preservação: a Localidade de origem no histórico do cliente convertido; o histórico do ciclo; as tabelas antigas com os registros.
        var historico = (await (await Admin().GetAsync($"/api/v1/clientes/{lojaCentro.Id}/alteracoes", Ct)).JsonAsync()).AssertSuccess("Success");
        var conversao = historico.EnumerateArray().Single(e => e.GetProperty("action").GetString() == "conversao_localidade_cliente");
        Assert.Contains(conversao.GetProperty("changes").EnumerateArray(), c => c.GetProperty("field").GetString() == "localidade_origem_id"
            && c.GetProperty("newValue").GetInt32() == centro);
        Assert.True(await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == "conversao_ciclo_loja" && a.RecordId == y1, Ct)));
        Assert.Equal(3, await factory.WithDbAsync(db => db.Localidades.CountAsync(Ct)));
        Assert.Equal(2, await factory.WithDbAsync(db => db.ClienteProjetos.IgnoreQueryFilters().CountAsync(Ct)));

        // 4. Retirada: a rota de Localidades não existe mais; o módulo localidades saiu do catálogo; a conversão não roda duas vezes.
        var localidades = await Admin().GetAsync("/api/v1/localidades", Ct);
        Assert.Equal(HttpStatusCode.NotFound, localidades.StatusCode);
        Assert.False(await factory.WithDbAsync(db => db.Permissions.AnyAsync(p => p.ModuleName == "localidades", Ct)));
        var me = (await (await Admin().GetAsync("/api/auth/me", Ct)).JsonAsync()).GetProperty("data");
        Assert.DoesNotContain(me.GetProperty("permissions").EnumerateArray(), p => p.GetProperty("module_name").GetString() == "localidades");
        var denovo = await Admin().PostAsync(Rota, null, Ct);
        Assert.Equal(HttpStatusCode.Conflict, denovo.StatusCode);
        (await denovo.JsonAsync()).AssertError("CONVERSION_ALREADY_EXECUTED", "A conversão das Localidades já foi executada.");
        Assert.True((await RelatorioAsync()).GetProperty("conversao_executada").GetBoolean());
    }

    [Fact]
    public async Task Vinculo_antigo_com_Aditivo_vinculos_sobrepostos_e_vigencia_invertida_sao_impedimentos()
    {
        var aditivo = await factory.WithDbAsync(async db =>
        {
            var k = new Domain.Contratos.Contrato { BusinessUnitId = _seed.Bu1, ProjetoId = _seed.ProjetoAtivo, NumeroContrato = "AD-1", Tipo = "ADITIVO" };
            db.Contratos.Add(k);
            await db.SaveChangesAsync(Ct);
            return k.Id;
        });
        var cliente = await ClienteAsync("Cliente Ad", codigo: "500/1");
        await CicloAsync("BI-2026-000010", cliente, null, c => c.DataNfSaida = new DateTime(2026, 5, 1));
        var ligacaoAditivo = await factory.WithDbAsync(async db =>
        {
            var link = new ClienteContrato { BusinessUnitId = _seed.Bu1, ClienteId = cliente, ContratoId = aditivo, Ativo = true };
            db.ClienteContratos.Add(link);
            await db.SaveChangesAsync(Ct);
            return link.Id;
        });
        // Duas ligações do mesmo cliente com o Projeto: uma desativada e outra ativa (coberturas diferentes) — sobrepostas.
        var desativada = await LigacaoProjetoAsync(cliente, ativa: false, desativadaEm: new DateTime(2026, 7, 1));
        var ativa = await LigacaoProjetoAsync(cliente);
        // Ligação desativada antes do primeiro ciclo: vigência invertida.
        var outro = await ClienteAsync("Cliente Inv", cnpj: "11444777000161", codigo: "600/1");
        await CicloAsync("BI-2026-000011", outro, null, c => c.DataNfSaida = new DateTime(2026, 8, 1));
        var invertida = await LigacaoProjetoAsync(outro, ativa: false, desativadaEm: new DateTime(2026, 2, 1));

        var impedimentos = Itens((await RelatorioAsync()).GetProperty("impedimentos")).ToList();
        Assert.Contains(("cliente_contratos", ligacaoAditivo, "VINCULO_COM_ADITIVO"), impedimentos);
        Assert.Contains(("cliente_projetos", desativada, "VINCULOS_SOBREPOSTOS"), impedimentos);
        Assert.Contains(("cliente_projetos", ativa, "VINCULOS_SOBREPOSTOS"), impedimentos);
        Assert.Contains(("cliente_projetos", invertida, "VIGENCIA_INVERTIDA"), impedimentos);
        Assert.Equal(HttpStatusCode.Conflict, (await Admin().PostAsync(Rota, null, Ct)).StatusCode);
        Assert.Equal(0, await factory.WithDbAsync(db => db.VinculosClientes.CountAsync(Ct)));
    }
}
