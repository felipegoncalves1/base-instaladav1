using Techub.Core.Domain.ValueObjects;

namespace Techub.BaseInstalada.Domain.Tests;

/// <summary>CNPJ numérico e alfanumérico: as regras do <see cref="Techub.Core.Domain.ValueObjects.Cnpj"/> (as mesmas do antigo backend Node).</summary>
public sealed class CnpjTests
{
    [Theory]
    [InlineData("11.222.333/0001-81")] // numérico clássico
    [InlineData("11222333000181")]
    [InlineData("12.ABC.345/01DE-35")] // alfanumérico (exemplo da documentação do Node)
    [InlineData("12abc34501de35")] // minúsculas são normalizadas
    [InlineData(" 12.abc.345/01de-35 ")]
    public void Aceita_CNPJ_valido(string value)
    {
        Assert.True(Cnpj.IsFormatValid(value));
        Assert.True(Cnpj.IsValid(value));
        Assert.NotNull(Cnpj.TryCreate(value));
    }

    [Theory]
    [InlineData("11222333000182")] // DV errado
    [InlineData("12ABC34501DE36")]
    [InlineData("00000000000000")] // sequência repetida
    [InlineData("AAAAAAAAAAAA00")]
    public void Recusa_digitos_verificadores_que_nao_conferem(string value)
    {
        Assert.True(Cnpj.IsFormatValid(value));
        Assert.False(Cnpj.IsValid(value));
        Assert.Null(Cnpj.TryCreate(value));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1122233300018")] // 13 caracteres
    [InlineData("112223330001811")] // 15 caracteres
    [InlineData("12ABC34501DEAB")] // DV com letra
    [InlineData("12ABC34501D#35")] // caractere inválido
    public void Recusa_formato_invalido(string value)
    {
        Assert.False(Cnpj.IsFormatValid(value));
        Assert.False(Cnpj.IsValid(value));
    }

    [Fact]
    public void Normaliza_sem_pontuacao_e_em_maiusculas() =>
        Assert.Equal("12ABC34501DE35", Cnpj.Normalize("12.abc.345/01de-35"));

    [Fact]
    public void Calcula_os_digitos_com_ASCII_menos_48_e_modulo_11()
    {
        Assert.Equal("35", Cnpj.ComputeCheckDigits("12ABC34501DE"));
        Assert.Equal("81", Cnpj.ComputeCheckDigits("112223330001"));
    }

    [Theory]
    [InlineData("12ABC34501DE35", "12.ABC.345/01DE-35")]
    [InlineData("11222333000181", "11.222.333/0001-81")]
    [InlineData("123", "123")] // fora do formato volta como veio
    public void Formata(string value, string expected) => Assert.Equal(expected, Cnpj.Format(value));

    [Fact]
    public void Igualdade_por_valor_normalizado()
    {
        Assert.Equal(Cnpj.Create("12.abc.345/01de-35"), Cnpj.Create("12ABC34501DE35"));
        var error = Assert.Throws<ArgumentException>(() => Cnpj.Create("11222333000182"));
        Assert.StartsWith(Cnpj.CheckDigitsMessage, error.Message);
    }
}
