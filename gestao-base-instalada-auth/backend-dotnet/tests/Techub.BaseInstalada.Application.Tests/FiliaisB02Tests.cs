using Techub.BaseInstalada.Application.Filiais;
using Techub.BaseInstalada.Domain.Filiais;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Bloco B02 — FIL-01: regras puras da filial (chave do código como a collation do banco, UF, transições) e o relatório da conversão das filiais
/// atuais (<see cref="FilialConversaoRelatorio"/>, as mesmas regras do SQL da migration <c>B02_Filiais</c>).
/// </summary>
public sealed class FiliaisB02Tests
{
    private static FilialConversaoRow Row(int id, string codigo, bool excluida = false, bool usada = false, int bu = 1, string nome = "Filial") =>
        new(id, bu, $"BU{bu}", codigo, nome, FilialStatus.Ativo, excluida, usada);

    [Theory]
    [InlineData("SP01", "sp01")]
    [InlineData("SP01", "SP01  ")]
    [InlineData("SÃO1", "sao1")]
    public void Chave_do_codigo_sem_caixa_sem_acento_e_sem_espacos_a_direita(string a, string b) =>
        Assert.Equal(Filial.ChaveCodigo(a), Filial.ChaveCodigo(b));

    [Fact]
    public void UF_valida_so_as_27_unidades_federativas()
    {
        Assert.Equal(27, Filial.Ufs.Count);
        Assert.True(Filial.UfValida("SP"));
        Assert.False(Filial.UfValida("XX"));
        Assert.False(Filial.UfValida("sp")); // a aplicação normaliza para maiúsculas antes
        Assert.Equal("SP", Filial.UfOuNulo(" sp "));
    }

    [Fact]
    public void Inativar_so_a_Ativa_e_reativar_so_a_Inativa()
    {
        var filial = new Filial { Codigo = "SP01", Nome = "SP" };
        Assert.Equal([FilialAcao.Inativar], FilialAcao.Possiveis(filial.Status));
        Assert.False(filial.Reativar());
        Assert.True(filial.Inativar());
        Assert.Equal(FilialStatus.Inativo, filial.Status);
        Assert.False(filial.Inativar());
        Assert.Equal([FilialAcao.Reativar], FilialAcao.Possiveis(filial.Status));
        Assert.True(filial.Reativar());
        Assert.True(filial.IsAtiva);
    }

    [Fact]
    public void CA4_Excluida_usada_que_repete_o_codigo_vai_ao_relatorio_com_a_Ativa()
    {
        var relatorio = FilialConversaoRelatorio.Gerar([Row(1, "SP01"), Row(2, "sp01", excluida: true, usada: true)]);

        Assert.Equal([1, 2], relatorio.Itens.Select(i => i.Id));
        Assert.All(relatorio.Itens, i => Assert.Equal([FilialConversaoMotivo.CodigoRepetido], i.Motivos));
        Assert.Equal([2], relatorio.AConverter);
        Assert.Empty(relatorio.PermanecemExcluidas);
    }

    [Fact]
    public void CA4_Excluida_sem_uso_que_repete_o_codigo_continua_excluida_e_fora_do_relatorio()
    {
        var relatorio = FilialConversaoRelatorio.Gerar([Row(1, "SP01"), Row(2, "sp01", excluida: true)]);

        Assert.Empty(relatorio.Itens);
        Assert.Equal([2], relatorio.PermanecemExcluidas);
        Assert.Empty(relatorio.AConverter);
    }

    [Fact]
    public void Conversao_por_empresa_tamanhos_e_excluidas_sem_repeticao()
    {
        var relatorio = FilialConversaoRelatorio.Gerar(
        [
            Row(1, "SP01"),
            Row(2, "SP01", bu: 2), // outra empresa: não repete
            Row(3, "RJ01", excluida: true), // única: vira Inativa
            Row(4, "MG01", excluida: true), Row(5, "mg01", excluida: true), // duas excluídas sem uso que se repetem: as duas continuam excluídas
            Row(6, "PR01", excluida: true, usada: true), Row(7, "pr01", excluida: true), // a sem uso sai; a usada vira Inativa sem repetição
            Row(8, new string('C', 31), nome: new string('D', 121)),
        ]);

        var item = Assert.Single(relatorio.Itens);
        Assert.Equal((8, 31, 121), (item.Id, item.TamanhoCodigo, item.TamanhoDescricao));
        Assert.Equal([FilialConversaoMotivo.CodigoTamanho, FilialConversaoMotivo.DescricaoTamanho], item.Motivos);
        Assert.Equal(["Código com mais de 30 caracteres", "Descrição com mais de 120 caracteres"], item.DescricaoMotivos);
        Assert.Equal([3, 6], relatorio.AConverter);
        Assert.Equal([4, 5, 7], relatorio.PermanecemExcluidas);
    }

    [Fact]
    public void Descricao_com_120_e_codigo_com_30_cabem()
    {
        var relatorio = FilialConversaoRelatorio.Gerar([Row(1, new string('C', 30), nome: new string('D', 120))]);
        Assert.Empty(relatorio.Itens);
    }
}
