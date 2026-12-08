using Techub.BaseInstalada.Domain.Clientes;

namespace Techub.BaseInstalada.Domain.Tests;

/// <summary>
/// Bloco B07 — regras do Vínculo de Cliente: "vínculo vigente numa data" (CLI-04, componente comum), a duplicidade por vigências que se cruzam,
/// "ciclo sem vínculo" (CLI-05: cobertura do dia seguinte em diante, sem lacuna), o primeiro dia que a edição tira da cobertura e o encerramento por
/// efeito (CLI-06 e o encerramento do Projeto, regra da AJ-PRJ-01) com a marca "Encerrado antes do início".
/// </summary>
public sealed class VinculoClienteTests
{
    private static readonly DateTime D20270101 = new(2027, 1, 1);

    private static VinculoVigencia V(int projeto, int? contrato, string inicio, string? fim = null, bool antesDoInicio = false) =>
        new(projeto, contrato, DateTime.Parse(inicio), fim is null ? null : DateTime.Parse(fim), antesDoInicio);

    private static DateTime D(string data) => DateTime.Parse(data);

    // ── Vínculo vigente numa data (CLI-04) ──

    [Theory]
    [InlineData("2027-01-01", true)] // a Vigência Inicial conta
    [InlineData("2027-06-30", true)] // a Vigência Final conta
    [InlineData("2026-12-31", false)]
    [InlineData("2027-07-01", false)]
    public void Vigente_quando_a_vigencia_cobre_a_data(string data, bool vigente) =>
        Assert.Equal(vigente, V(1, null, "2027-01-01", "2027-06-30").VigenteEm(D(data)));

    [Fact]
    public void Encerrado_depois_da_data_conta_e_o_Encerrado_antes_do_inicio_nao_conta_em_nenhuma_data()
    {
        var vinculo = VinculoCliente.Create(1, 10, 20, null, D20270101, null);
        vinculo.Encerrar(D("2027-07-31"), "Fim");
        Assert.True(vinculo.VigenteEm(D("2027-07-20"))); // a AJ-BI-01 confere na data efetiva: encerrado depois, conta
        Assert.False(vinculo.VigenteEm(D("2027-08-01")));

        Assert.False(V(1, null, "2027-09-01", "2027-09-01", antesDoInicio: true).VigenteEm(D("2027-09-01")));
    }

    [Fact]
    public void Vale_para_o_Projeto_sem_Contrato_ou_com_o_mesmo_Contrato_e_sem_Contrato_informado_so_o_sem_Contrato()
    {
        var vinculos = new[] { V(1, null, "2027-01-01"), V(2, 7, "2027-01-01") };

        Assert.True(CoberturaDosCiclos.VigenteNumaData(vinculos, 1, 99, D("2027-02-01"))); // sem Contrato vale para qualquer Contrato do Projeto
        Assert.True(CoberturaDosCiclos.VigenteNumaData(vinculos, 2, 7, D("2027-02-01")));
        Assert.False(CoberturaDosCiclos.VigenteNumaData(vinculos, 2, 8, D("2027-02-01"))); // outro Contrato
        Assert.False(CoberturaDosCiclos.VigenteNumaData(vinculos, 2, null, D("2027-02-01"))); // sem Contrato informado: só o vínculo sem Contrato
        Assert.False(CoberturaDosCiclos.VigenteNumaData(vinculos, 3, null, D("2027-02-01")));
    }

    // ── Duplicidade (CLI-04) ──

    [Theory]
    [InlineData("2027-06-01", null, true)] // sem fim × sem fim
    [InlineData("2026-01-01", "2026-12-31", false)] // termina antes
    [InlineData("2026-01-01", "2027-01-01", true)] // encosta no primeiro dia
    public void Duplicidade_com_vigencias_que_se_cruzam(string inicio, string? fim, bool cruza)
    {
        var existente = VinculoCliente.Create(1, 10, 20, null, D20270101, null);
        Assert.Equal(cruza, existente.CruzaCom(10, 20, null, D(inicio), fim is null ? null : D(fim)));
    }

    [Fact]
    public void Duplicidade_so_do_mesmo_cliente_Projeto_e_Contrato_a_ausencia_de_Contrato_e_valor_proprio_e_inclusive_Encerrado()
    {
        var existente = VinculoCliente.Create(1, 10, 20, null, D20270101, D("2027-05-31"));
        existente.Encerrar(D("2027-03-31"), "Fim");

        Assert.True(existente.CruzaCom(10, 20, null, D("2027-02-01"), null)); // inclusive com o Encerrado
        Assert.False(existente.CruzaCom(10, 20, null, D("2027-04-01"), null)); // depois da Vigência Final do Encerrado
        Assert.False(existente.CruzaCom(10, 20, 5, D("2027-02-01"), null)); // com Contrato é outro valor
        Assert.False(existente.CruzaCom(11, 20, null, D("2027-02-01"), null));
        Assert.False(existente.CruzaCom(10, 21, null, D("2027-02-01"), null));

        var antesDoInicio = VinculoCliente.Create(1, 10, 20, null, D("2027-09-01"), null);
        antesDoInicio.EncerrarPorEfeito(D("2027-07-10"), "Inativação do cliente");
        Assert.False(antesDoInicio.CruzaCom(10, 20, null, D("2027-09-01"), null)); // nunca entrou em vigor
    }

    // ── Ciclo sem vínculo (CLI-05) ──

    [Fact]
    public void Cobre_em_diante_com_vinculo_sem_Vigencia_Final_ou_sequencia_sem_intervalo()
    {
        Assert.True(CoberturaDosCiclos.CobreEmDiante([V(1, 7, "2027-01-01")], 1, 7, D("2027-07-01")));
        Assert.True(CoberturaDosCiclos.CobreEmDiante([V(1, 7, "2027-07-01", "2027-07-31"), V(1, null, "2027-08-01")], 1, 7, D("2027-07-01")));
        Assert.True(CoberturaDosCiclos.CobreEmDiante([V(1, null, "2027-08-01"), V(1, 7, "2027-06-01", "2027-08-15")], 1, 7, D("2027-07-01")));
    }

    [Fact]
    public void Lacuna_ou_fim_ou_vinculo_que_nao_vale_para_o_ciclo_nao_cobrem()
    {
        Assert.False(CoberturaDosCiclos.CobreEmDiante([V(1, 7, "2027-08-01")], 1, 7, D("2027-07-01"))); // lacuna de 01/07 a 31/07
        Assert.False(CoberturaDosCiclos.CobreEmDiante([V(1, 7, "2027-01-01", "2027-12-31")], 1, 7, D("2027-07-01"))); // termina
        Assert.False(CoberturaDosCiclos.CobreEmDiante([V(1, 8, "2027-01-01")], 1, 7, D("2027-07-01"))); // outro Contrato
        Assert.False(CoberturaDosCiclos.CobreEmDiante([V(1, 7, "2027-01-01")], 1, null, D("2027-07-01"))); // ciclo sem Contrato
        Assert.False(CoberturaDosCiclos.CobreEmDiante([V(1, null, "2027-07-01", "2027-07-01", antesDoInicio: true)], 1, null, D("2027-07-01")));
        Assert.False(CoberturaDosCiclos.CobreEmDiante([], 1, null, D("2027-07-01")));
    }

    [Fact]
    public void Ciclos_verificados_no_encerramento_do_Projeto_ou_do_Contrato_do_vinculo()
    {
        Assert.True(CoberturaDosCiclos.VerificadoNoEncerramento(V(1, null, "2027-01-01"), 1, 7)); // vínculo do Projeto: todos os ciclos do Projeto
        Assert.True(CoberturaDosCiclos.VerificadoNoEncerramento(V(1, null, "2027-01-01"), 1, null));
        Assert.True(CoberturaDosCiclos.VerificadoNoEncerramento(V(1, 7, "2027-01-01"), 1, 7)); // vínculo por Contrato: só os do Contrato
        Assert.False(CoberturaDosCiclos.VerificadoNoEncerramento(V(1, 7, "2027-01-01"), 1, 8));
        Assert.False(CoberturaDosCiclos.VerificadoNoEncerramento(V(1, null, "2027-01-01"), 2, null));
        Assert.False(CoberturaDosCiclos.VerificadoNoEncerramento(V(1, null, "2027-01-01"), null, null));
    }

    // ── Edição (CLI-04 com a verificação da CLI-05) ──

    [Fact]
    public void Primeiro_dia_que_a_edicao_tira_da_cobertura_do_ciclo()
    {
        var antes = V(1, null, "2027-01-01");
        Assert.Equal(D20270101, CoberturaDosCiclos.PrimeiroDiaPerdido(antes, V(1, 8, "2027-01-01"), 1, 7)); // o Contrato deixa de valer para o ciclo
        Assert.Equal(D20270101, CoberturaDosCiclos.PrimeiroDiaPerdido(antes, V(1, null, "2027-03-01"), 1, 7)); // a Vigência Inicial adiada
        Assert.Equal(D("2027-10-01"), CoberturaDosCiclos.PrimeiroDiaPerdido(antes, V(1, null, "2027-01-01", "2027-09-30"), 1, 7)); // a Final antecipada
        Assert.Equal(D("2027-10-01"), CoberturaDosCiclos.PrimeiroDiaPerdido(V(1, null, "2027-01-01", "2027-12-31"), V(1, 7, "2027-01-01", "2027-09-30"), 1, 7));
        Assert.Null(CoberturaDosCiclos.PrimeiroDiaPerdido(antes, V(1, 7, "2026-06-01"), 1, 7)); // continua cobrindo (e mais)
        Assert.Null(CoberturaDosCiclos.PrimeiroDiaPerdido(V(1, null, "2027-01-01", "2027-06-30"), V(1, null, "2027-01-01"), 1, 7));
        Assert.Null(CoberturaDosCiclos.PrimeiroDiaPerdido(V(1, 8, "2027-01-01"), V(1, null, "2027-01-01"), 1, 7)); // antes não cobria o ciclo
    }

    // ── Encerramento por efeito (CLI-06; encerramento/cancelamento do Projeto) ──

    [Fact]
    public void Encerrar_por_efeito_vigente_vencido_futuro_e_ja_encerrado()
    {
        var hoje = D("2027-07-10");
        var vigente = VinculoCliente.Create(1, 10, 20, null, D20270101, null);
        var vigenteComFim = VinculoCliente.Create(1, 10, 21, null, D20270101, D("2027-12-31"));
        var vencido = VinculoCliente.Create(1, 10, 22, null, D20270101, D("2027-03-31"));
        var futuro = VinculoCliente.Create(1, 10, 23, null, D("2027-09-01"), null);
        var encerrado = VinculoCliente.Create(1, 10, 24, null, D20270101, null);
        encerrado.Encerrar(D("2027-03-31"), "Fim");

        Assert.True(vigente.EncerrarPorEfeito(hoje, "Inativação do cliente"));
        Assert.True(vigenteComFim.EncerrarPorEfeito(hoje, "Inativação do cliente"));
        Assert.True(vencido.EncerrarPorEfeito(hoje, "Inativação do cliente"));
        Assert.True(futuro.EncerrarPorEfeito(hoje, "Inativação do cliente"));
        Assert.False(encerrado.EncerrarPorEfeito(hoje, "Inativação do cliente"));

        Assert.Equal((VinculoClienteStatus.Encerrado, (DateTime?)hoje, false, "Inativação do cliente"),
            (vigente.Status, vigente.VigenciaFinal, vigente.EncerradoAntesDoInicio, vigente.Justificativa));
        Assert.Equal((DateTime?)hoje, vigenteComFim.VigenciaFinal);
        Assert.Equal((DateTime?)D("2027-03-31"), vencido.VigenciaFinal); // a Final anterior é mantida
        Assert.Equal(((DateTime?)D("2027-09-01"), true), (futuro.VigenciaFinal, futuro.EncerradoAntesDoInicio));
        Assert.Equal(("Fim", (DateTime?)D("2027-03-31")), (encerrado.Justificativa, encerrado.VigenciaFinal)); // não muda
    }

    [Fact]
    public void Create_grava_as_datas_sem_hora_Ativo_e_a_justificativa_aparada()
    {
        var vinculo = VinculoCliente.Create(1, 10, 20, 30, new DateTime(2027, 1, 1, 15, 30, 0), new DateTime(2027, 2, 1, 8, 0, 0), "  motivo ");
        Assert.Equal((D20270101, (DateTime?)D("2027-02-01"), VinculoClienteStatus.Ativo, "motivo", (int?)30),
            (vinculo.VigenciaInicial, vinculo.VigenciaFinal, vinculo.Status, vinculo.Justificativa, vinculo.ContratoId));
        Assert.Null(VinculoCliente.Create(1, 10, 20, null, D20270101, null, "   ").Justificativa);
        Assert.Equal("Encerrado", VinculoClienteStatus.Label(VinculoClienteStatus.Encerrado));
    }
}
