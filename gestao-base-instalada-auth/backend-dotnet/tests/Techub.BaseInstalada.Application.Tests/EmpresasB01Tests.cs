using Techub.BaseInstalada.Application.Empresas;
using Techub.BaseInstalada.Domain.Acesso;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>Regras puras do bloco B01 na Application: relatório de tamanhos e formatos do código (EMP-05) e a data da tela (EMP-01).</summary>
public sealed class EmpresasB01Tests
{
    private static EmpresaCadastroRow Row(int id, string code) => new(id, code, $"Empresa {id}", EmpresaStatus.Ativa, null, null);

    [Fact]
    public void Relatorio_de_codigo_pelo_tamanho_pelo_formato_e_pela_repeticao_sem_diferenciar_maiusculas()
    {
        var itens = CodigoRelatorio.Gerar([Row(1, "EMPRESA-NORTE-01"), Row(2, "EMP-03"), Row(3, "EMP04"), Row(4, "emp04"), Row(5, "EMP01"), Row(6, "emp02")]);

        Assert.Equal([1, 2, 3, 4], itens.Select(i => i.Id));
        Assert.Equal([CodigoMotivo.Tamanho, CodigoMotivo.Formato], itens[0].Motivos);
        Assert.Equal([CodigoMotivo.Formato], itens[1].Motivos);
        Assert.Equal([CodigoMotivo.Repetido], itens[2].Motivos);
        Assert.Equal([CodigoMotivo.Repetido], itens[3].Motivos);
        Assert.Equal("Código com mais de 10 caracteres", itens[0].DescricaoMotivos[0]);
    }

    [Fact]
    public void Relatorio_vazio_quando_todos_os_codigos_estao_no_padrao()
    {
        Assert.Empty(CodigoRelatorio.Gerar([Row(1, "EMP01"), Row(2, "emp02"), Row(3, "A1234567B9")]));
        Assert.Equal(CodigoMotivo.Tamanho, Assert.Single(CodigoRelatorio.Gerar([Row(1, "A1234567B90")])).Motivos[0]);
    }

    [Theory]
    [InlineData("2026-06-01", 2026, 6, 1)]
    [InlineData("2026-06-01T03:00:00.000Z", 2026, 6, 1)]
    [InlineData(" 2028-02-29 ", 2028, 2, 29)]
    public void Data_da_tela_valida(string texto, int ano, int mes, int dia) =>
        Assert.Equal(new DateTime(ano, mes, dia), EmpresaService.ParseDate(texto));

    [Theory]
    [InlineData("2026-02-30")]
    [InlineData("01/06/2026")]
    [InlineData("amanhã")]
    [InlineData("")]
    public void Data_da_tela_invalida(string texto) => Assert.Null(EmpresaService.ParseDate(texto));
}
