using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Domain.Clientes;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Bloco B08 (CLI-07): as regras puras do relatório e do plano da conversão das Localidades (<see cref="LocalidadeConversaoRelatorio"/>), as mesmas do
/// SQL da migration <c>B08_ConversaoLocalidades</c>.
/// </summary>
public sealed class LocalidadeConversaoB08Tests
{
    private const int Bu = 1;
    private const int Projeto = 10;

    private static ConversaoLocalidadeRow Localidade(int id, int clienteId, string? codigo, string nome = "Loja", string? numero = "1",
        string status = "ATIVO", DateTime? deletedAt = null, string? cnpj = null, string? cep = "13010000", string? endereco = null) =>
        new(id, Bu, clienteId, $"P{id}", nome, "LOJA", cnpj, endereco ?? $"Rua {id}", numero, null, "Centro", "Campinas", "SP", cep, null, null, null,
            codigo, status, deletedAt, new DateTime(2026, 9, 1, 8, 0, 0));

    private static ConversaoClienteRow Cliente(int id, string? codigo = null, string status = "ATIVO", DateTime? inativacao = null,
        string cnpj = "11222333000181", string? numero = null) =>
        new(id, Bu, $"Cliente {id}", null, cnpj, $"Rua C{id}", numero, null, null, null, null, null, codigo, false, status, inativacao);

    private static ConversaoCicloRow Ciclo(int id, int clienteId, int? localidadeId, DateTime? envio = null, DateTime? implantacao = null,
        string status = "ATIVO", bool excluido = false, int? contratoId = null) =>
        new(id, Bu, clienteId, localidadeId, Projeto, contratoId, status, excluido, envio, implantacao);

    private static ConversaoLigacaoRow Ligacao(int id, int clienteId, bool ativa = true, DateTime? deletedAt = null, int? contratoId = null,
        string? tipo = null) =>
        new(contratoId is null ? VinculoClienteOrigem.ClienteProjetos : VinculoClienteOrigem.ClienteContratos, id, Bu, clienteId, Projeto, contratoId, tipo,
            ativa, deletedAt, new DateTime(2026, 9, 1));

    private static LocalidadeConversaoRelatorio.Resultado Gerar(IEnumerable<ConversaoLocalidadeRow>? localidades = null,
        IEnumerable<ConversaoClienteRow>? clientes = null, IEnumerable<ConversaoCicloRow>? ciclos = null, IEnumerable<ConversaoLigacaoRow>? ligacoes = null,
        IEnumerable<ConversaoVinculoRow>? vinculos = null) =>
        LocalidadeConversaoRelatorio.Gerar(new ConversaoLocalidadesDados([.. localidades ?? []], [.. clientes ?? []], [.. ciclos ?? []],
            [.. ligacoes ?? []], [.. vinculos ?? []], new Dictionary<int, string> { [Bu] = "BU1" }, new Dictionary<int, string> { [Projeto] = "PRJ-1" },
            new Dictionary<int, string>()));

    private static IEnumerable<(string Origem, int Id, string Motivo)> Itens(IEnumerable<LocalidadeConversaoItemDto> itens) =>
        itens.Select(i => (i.Origem, i.Id, i.Motivo));

    [Fact]
    public void Campos_da_loja_CEP_com_mascara_e_CNPJ_da_unidade_ou_do_pai()
    {
        Assert.Equal("13010-000", LocalidadeConversaoRelatorio.CepDaLoja(" 13010000 "));
        Assert.Equal("1301-000", LocalidadeConversaoRelatorio.CepDaLoja("1301-000")); // fora do padrão: fica como está
        Assert.Null(LocalidadeConversaoRelatorio.CepDaLoja("  "));
        var pai = Cliente(1);
        Assert.Equal("11222333000181", LocalidadeConversaoRelatorio.CnpjDaLoja(Localidade(1, 1, null), pai));
        Assert.Equal("11444777000161", LocalidadeConversaoRelatorio.CnpjDaLoja(Localidade(1, 1, null, cnpj: "11.444.777/0001-61"), pai));
        Assert.True(LocalidadeConversaoRelatorio.FicaInativa(Localidade(1, 1, null, deletedAt: new DateTime(2026, 2, 1))));
        Assert.Equal(new DateTime(2026, 2, 1), LocalidadeConversaoRelatorio.DataInativacao(Localidade(1, 1, null, status: "INATIVO",
            deletedAt: new DateTime(2026, 2, 1, 15, 0, 0))));
        Assert.Equal(new DateTime(2026, 9, 1), LocalidadeConversaoRelatorio.DataInativacao(Localidade(1, 1, null, status: "INATIVO")));
    }

    [Fact]
    public void Numero_e_nome_acima_do_tamanho_CNPJ_e_endereco_repetidos_sao_impedimentos()
    {
        var resultado = Gerar(
            [
                Localidade(1, 1, "1/1", numero: "12345678901"), Localidade(2, 1, "1/2", nome: new string('N', 256)),
                Localidade(3, 1, "1/3", numero: "5", endereco: "Rua X"), Localidade(4, 1, "1/4", numero: " 5 ", endereco: "rua  x"),
            ],
            [Cliente(1)]);

        var impedimentos = Itens(resultado.Impedimentos).ToList();
        Assert.Contains(("localidade", 1, LocalidadeConversaoMotivo.NumeroTamanho), impedimentos);
        Assert.Contains(("localidade", 2, LocalidadeConversaoMotivo.NomeTamanho), impedimentos);
        Assert.Contains(("localidade", 3, LocalidadeConversaoMotivo.CnpjEnderecoRepetido), impedimentos);
        Assert.Contains(("localidade", 4, LocalidadeConversaoMotivo.CnpjEnderecoRepetido), impedimentos);
    }

    [Fact]
    public void Codigo_do_cliente_atual_fora_do_formato_e_pendencia_e_o_no_formato_e_completado()
    {
        var resultado = Gerar(clientes: [Cliente(1, "CLI-9999"), Cliente(2, "45/2"), Cliente(3, "000046/01")]);

        Assert.Empty(resultado.Impedimentos);
        Assert.Contains(("cliente", 1, LocalidadeConversaoMotivo.CodigoForaDoFormatoCliente), Itens(resultado.Pendencias));
        // O completado e o já completo (ainda não conferido) são conferidos; o fora do formato não é tocado.
        Assert.Equal([(2, "000045/02"), (3, "000046/01")], resultado.ClientesAlterados.Select(c => (c.ClienteId, c.CodigoCompletado!)));
    }

    [Fact]
    public void Codigo_completado_igual_ao_de_um_cliente_atual_e_impedimento()
    {
        var resultado = Gerar([Localidade(1, 1, "45/2")], [Cliente(1), Cliente(2, "000045/02")]);

        Assert.Equal([("localidade", 1, LocalidadeConversaoMotivo.CodigoRepetido), ("cliente", 2, LocalidadeConversaoMotivo.CodigoRepetido)],
            Itens(resultado.Impedimentos));
    }

    [Fact]
    public void Cliente_pai_com_ciclo_proprio_continua_e_o_ja_Inativo_nao_e_inativado_de_novo()
    {
        var resultado = Gerar(
            [Localidade(1, 1, "1/1"), Localidade(2, 2, "2/1"), Localidade(3, 3, "3/1")],
            [Cliente(1), Cliente(2), Cliente(3, status: "INATIVO", inativacao: new DateTime(2026, 5, 1))],
            [Ciclo(1, 1, null, envio: new DateTime(2026, 1, 1)), Ciclo(2, 2, 2)]);

        Assert.Equal([2], resultado.ClientesAlterados.Where(c => c.Inativar).Select(c => c.ClienteId)); // 1 tem ciclo próprio; 3 já está Inativo
        Assert.Equal([2], resultado.CiclosARepontar);
    }

    [Fact]
    public void Vigencia_inicial_pela_menor_data_de_todos_os_ciclos_inclusive_cancelado_e_excluido_e_Aditivo_e_impedimento()
    {
        var resultado = Gerar(
            [Localidade(1, 1, "1/1")],
            [Cliente(1)],
            [
                Ciclo(1, 1, 1, envio: new DateTime(2026, 4, 1)), Ciclo(2, 1, 1, implantacao: new DateTime(2026, 3, 15), status: "CANCELADO"),
                Ciclo(3, 1, 1, envio: new DateTime(2026, 2, 1), excluido: true),
            ],
            [Ligacao(1, 1), Ligacao(2, 1, contratoId: 50, tipo: "ADITIVO")]);

        Assert.Equal([("cliente_contratos", 2, LocalidadeConversaoMotivo.VinculoComAditivo)], Itens(resultado.Impedimentos));
        var plano = Assert.Single(resultado.Vinculos);
        Assert.Equal((LocalidadeConversaoRelatorio.LojaRef.DaLocalidade(1), new DateTime(2026, 2, 1), (DateTime?)null),
            (plano.Loja, plano.VigenciaInicial, plano.VigenciaFinal));
    }

    [Fact]
    public void Ligacao_ativa_de_loja_de_Localidade_excluida_fica_Encerrada_na_data_da_exclusao_e_a_do_pai_Inativo_na_data_da_trilha()
    {
        var resultado = Gerar(
            [Localidade(1, 1, "1/1", deletedAt: new DateTime(2026, 6, 30, 18, 0, 0)), Localidade(2, 2, "2/1")],
            [Cliente(1), Cliente(2, status: "INATIVO", inativacao: new DateTime(2026, 7, 15))],
            [Ciclo(1, 1, 1, envio: new DateTime(2026, 1, 10), status: "ENCERRADO"), Ciclo(2, 2, 2, envio: new DateTime(2026, 2, 10))],
            [Ligacao(1, 1), Ligacao(2, 2)]);

        Assert.Empty(resultado.Impedimentos);
        Assert.Equal([(new DateTime(2026, 1, 10), (DateTime?)new DateTime(2026, 6, 30)), (new DateTime(2026, 2, 10), new DateTime(2026, 7, 15))],
            resultado.Vinculos.Select(v => (v.VigenciaInicial, v.VigenciaFinal)));
    }

    [Fact]
    public void Ligacao_de_projeto_e_de_contrato_iguais_sao_juntadas_e_o_vinculo_ja_cadastrado_igual_recebe_as_origens()
    {
        var resultado = Gerar(
            clientes: [Cliente(1, "1/1")],
            ciclos: [Ciclo(1, 1, null, envio: new DateTime(2026, 1, 10))],
            ligacoes: [Ligacao(1, 1), Ligacao(2, 1)],
            vinculos: [new ConversaoVinculoRow(77, 1, Projeto, null, new DateTime(2026, 1, 10), null, false)]);

        var plano = Assert.Single(resultado.Vinculos);
        Assert.Equal((77, 2), (plano.JuntarComVinculoId!.Value, plano.Origens.Count));
        Assert.Equal(new LocalidadeConversaoResumoDto(0, 0, 1, 0, 0, 1), resultado.Resumo);

        // Um Vínculo de Cliente já cadastrado que cruza com cobertura diferente: sobreposição (impedimento).
        var cruzado = Gerar(clientes: [Cliente(1, "1/1")], ciclos: [Ciclo(1, 1, null, envio: new DateTime(2026, 1, 10))], ligacoes: [Ligacao(1, 1)],
            vinculos: [new ConversaoVinculoRow(77, 1, Projeto, null, new DateTime(2026, 3, 1), null, false)]);
        Assert.Equal([("cliente_projetos", 1, LocalidadeConversaoMotivo.VinculosSobrepostos)], Itens(cruzado.Impedimentos));
    }
}
