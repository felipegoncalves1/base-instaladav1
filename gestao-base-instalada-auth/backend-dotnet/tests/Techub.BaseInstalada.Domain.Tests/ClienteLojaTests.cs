using Techub.BaseInstalada.Domain.Clientes;

namespace Techub.BaseInstalada.Domain.Tests;

/// <summary>Regras puras do Cliente (loja) (bloco B06 — CLI-01, CLI-03, CLI-08).</summary>
public sealed class ClienteLojaTests
{
    [Theory]
    [InlineData("244/4", "000244/04")]
    [InlineData("000244/04", "000244/04")]
    [InlineData(" 7/1 ", "000007/01")]
    [InlineData("24A/04", null)]
    [InlineData("1234567/01", null)]
    [InlineData("000244/123", null)]
    [InlineData("000244-04", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Codigo_de_Terceiros_no_formato_do_OE_completado_com_zeros(string? informado, string? esperado) =>
        Assert.Equal(esperado, Cliente.CompletarCodigoTerceiros(informado));

    [Fact]
    public void Formas_gravadas_do_mesmo_codigo_incluem_as_sem_zeros()
    {
        var formas = Cliente.FormasDoCodigo("000244/04");
        Assert.Contains("000244/04", formas);
        Assert.Contains("244/4", formas);
        Assert.Contains("0244/04", formas);
        Assert.Equal(8, formas.Count); // 4 formas do cliente × 2 da loja
        Assert.Equal(12, Cliente.FormasDoCodigo("000000/00").Count); // "0".."000000" × "0","00"
    }

    [Theory]
    [InlineData("244", "000244", null)]
    [InlineData("000244/01", "000244", null)]
    [InlineData("12.345.678", null, "12345678")]
    [InlineData("12345678000190", null, "12345678")]
    [InlineData("12.ABC.345", null, "12ABC345")]
    [InlineData("1234567", null, null)]
    public void Rede_pelo_codigo_do_cliente_ou_pela_raiz_do_CNPJ(string informado, string? codigo, string? raiz)
    {
        var codigoDaRede = Cliente.CodigoDaRede(informado);
        Assert.Equal(codigo, codigoDaRede);
        Assert.Equal(raiz, codigoDaRede is null ? Cliente.RaizCnpjDaRede(informado) : null);
    }

    [Fact]
    public void Chave_do_endereco_sem_espacos_extras_sem_acento_e_sem_caixa()
    {
        var chave = Cliente.ChaveEndereco("Rua das Flores", "100", null, "13010-000");
        Assert.Equal(chave, Cliente.ChaveEndereco("RUA DAS FLORES ", "100", "", "13010000"));
        Assert.Equal(chave, Cliente.ChaveEndereco("  Rua  das Flôres", " 100", "  ", "13010-000"));
        Assert.NotEqual(chave, Cliente.ChaveEndereco("Rua das Flores", "200", null, "13010-000"));
        Assert.NotEqual(chave, Cliente.ChaveEndereco("Rua das Flores", "100", "Sala 2", "13010-000"));
        Assert.NotEqual(chave, Cliente.ChaveEndereco("Rua das Flores", "100", null, "13010-001"));
    }

    [Theory]
    [InlineData("13010-000", "13010-000")]
    [InlineData("13010000", "13010-000")]
    [InlineData("1301-000", null)]
    [InlineData("ABCDE-FGH", null)]
    public void CEP_no_formato_00000_000(string informado, string? esperado) => Assert.Equal(esperado, Cliente.CompletarCep(informado));

    [Theory]
    [InlineData("joao@techub.com.br", true)]
    [InlineData("joao@", false)]
    [InlineData("joao@techub", false)]
    [InlineData("jo ao@techub.com", false)]
    public void Email_do_responsavel(string email, bool valido) => Assert.Equal(valido, Cliente.EmailValido(email));

    [Theory]
    [InlineData("Escritório", "ESCRITORIO")]
    [InlineData("loja", "LOJA")]
    [InlineData("CD", "CD")]
    [InlineData("Galpão", null)]
    public void Tipo_pela_lista(string informado, string? esperado) => Assert.Equal(esperado, ClienteTipo.Normalizar(informado));

    [Fact]
    public void Texto_normalizado_e_origem()
    {
        Assert.Equal("Rua das Flores", Cliente.NormalizarTexto("  Rua \t das   Flores "));
        Assert.Null(Cliente.NormalizarTexto("   "));
        Assert.Equal(("Interno", "Integração"), (ClienteOrigem.Label(ClienteOrigem.Interno), ClienteOrigem.Label(ClienteOrigem.Integracao)));
        Assert.Equal(ClienteOrigem.Interno, Cliente.Create(1, "R", null, "11222333000181", "E", null, null).Origem);
        Assert.False(Cliente.Create(1, "R", null, "11222333000181", "E", null, null).EnderecoEmCampos);
    }
}
