using Techub.BaseInstalada.Domain.Clientes;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Security;
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Tests;

public sealed class ClienteTests
{
    [Fact]
    public void Novo_cliente_normaliza_CNPJ_e_textos_opcionais()
    {
        var cliente = Cliente.Create(7, "Razão", "  ", "12.abc.345/01de-35", "Rua A", "", null);

        Assert.Equal(7, cliente.BusinessUnitId);
        Assert.Equal("12ABC34501DE35", cliente.Cnpj);
        Assert.Null(cliente.NomeFantasia);
        Assert.Null(cliente.CodigoTerceiros);
        Assert.Equal(ClienteStatus.Ativo, cliente.Status);
        Assert.True(cliente.IsTransient);
    }

    [Theory]
    [InlineData("INATIVO", "INATIVO")]
    [InlineData("ATIVO", "ATIVO")]
    [InlineData("QUALQUER", "ATIVO")] // situação inválida na inclusão vira ATIVO (como no Node)
    [InlineData(null, "ATIVO")]
    public void Situacao_na_inclusao(string? informada, string esperada) =>
        Assert.Equal(esperada, Cliente.Create(1, "R", null, "11222333000181", "E", null, informada).Status);

    [Fact]
    public void Inativar_muda_so_a_situacao_sem_exclusao_logica_e_reativar_volta_a_Ativo()
    {
        // Bloco B07 (CLI-06): a inativação deixou de ser exclusão lógica — o cliente continua na lista e no histórico.
        var cliente = Cliente.Create(1, "R", null, "11222333000181", "E", null, null);

        Assert.True(cliente.Inativar());
        Assert.Equal((ClienteStatus.Inativo, (DateTime?)null, false), (cliente.Status, cliente.DeletedAt, cliente.IsDeleted()));
        Assert.False(cliente.Inativar()); // transição que não cabe: nada muda
        Assert.True(cliente.Reativar());
        Assert.Equal(ClienteStatus.Ativo, cliente.Status);
        Assert.False(cliente.Reativar());
    }

    [Fact]
    public void Exclusao_logica_mantem_a_primeira_data()
    {
        var cliente = Cliente.Create(1, "R", null, "11222333000181", "E", null, null);
        var first = new DateTime(2026, 11, 26, 10, 0, 0);
        cliente.MarkAsDeleted(first);
        cliente.MarkAsDeleted(first.AddHours(1));

        Assert.Equal(first, cliente.DeletedAt);
        Assert.True(cliente.IsDeleted());
    }

    [Fact]
    public void CNPJ_diferente_compara_pela_forma_normalizada()
    {
        var cliente = Cliente.Create(1, "R", null, "11.222.333/0001-81", "E", null, null);
        Assert.False(cliente.CnpjDiffers("11222333000181"));
        Assert.True(cliente.CnpjDiffers("12ABC34501DE35"));
    }

    [Fact]
    public void Vinculos_nascem_ativos_e_encerram_com_exclusao_logica()
    {
        var link = ClienteProjeto.Create(3, 10, 20);
        Assert.True(link.Ativo);
        link.Encerrar(new DateTime(2026, 1, 1));
        Assert.False(link.Ativo);
        Assert.NotNull(link.DeletedAt);

        var contrato = ClienteContrato.Create(3, 10, 30);
        contrato.Encerrar(new DateTime(2026, 1, 1));
        Assert.False(contrato.Ativo);
    }
}

/// <summary>Compatibilidade com o JavaScript usada no contrato da Api.</summary>
public sealed class NodeCompatTests
{
    [Theory]
    [InlineData("12", 12)]
    [InlineData("  7", 7)]
    [InlineData("12abc", 12)] // Number.parseInt lê os dígitos iniciais
    [InlineData("-3", -3)]
    [InlineData("abc", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ParseInt_como_o_JavaScript(string? value, int? expected) => Assert.Equal(expected, NodeCompat.ParseInt(value));

    [Theory]
    [InlineData("12", 12)]
    [InlineData(" 12 ", 12)]
    [InlineData("12abc", null)] // Number("12abc") = NaN
    [InlineData("1.5", null)]
    public void ToNumber_como_Number(string value, int? expected) => Assert.Equal(expected, NodeCompat.ToNumber(value));

    [Fact]
    public void Data_local_vira_ISO_UTC_com_milissegundos() =>
        Assert.Equal("2026-06-17T18:00:00.000Z", NodeCompat.ToIsoUtc(new DateTime(2026, 6, 17, 15, 0, 0), TimeSpan.FromHours(-3)));
}

/// <summary>Mascaramento da trilha: mesmas regras do sensitiveData.ts do Node.</summary>
public sealed class SensitiveDataMaskerTests
{
    [Fact]
    public void Chaves_sensiveis_sao_mascaradas()
    {
        var json = SensitiveDataMasker.MaskToJson(new Dictionary<string, object?> { ["password"] = "x", ["token_hash"] = "y", ["nome"] = "Ana" });
        Assert.Equal("""{"password":"***MASKED***","token_hash":"***MASKED***","nome":"Ana"}""", json);
    }

    [Fact]
    public void CNPJ_preserva_os_4_ultimos_digitos()
    {
        // Valores de referência obtidos do próprio sensitiveData.ts do Node.
        Assert.Equal("**********0181", SensitiveDataMasker.MaskString("cnpj", "11222333000181"));
        Assert.Equal("**.ABC.***/01DE-35", SensitiveDataMasker.MaskString("cnpj", "12.ABC.345/01DE-35"));
    }

    [Fact]
    public void Heuristica_por_quantidade_de_digitos_igual_ao_Node()
    {
        Assert.Equal("**.***.***.*50", SensitiveDataMasker.MaskString("ip", "10.100.200.150")); // 11 dígitos = "CPF"
        Assert.Equal("/api/v1/clientes?cnpj=123", SensitiveDataMasker.MaskString("endpoint", "/api/v1/clientes?cnpj=123"));
    }

    [Fact]
    public void Email_e_bearer_sao_ocultados()
    {
        Assert.Equal("fe***@t***.com.br", SensitiveDataMasker.MaskString("contato", "felipe@techub.com.br"));
        Assert.Equal("Bearer ***MASKED***", SensitiveDataMasker.MaskString("header", "Bearer abc.def"));
    }

    [Fact]
    public void Texto_com_14_digitos_e_tratado_como_CNPJ_e_com_11_como_CPF()
    {
        Assert.Equal("**********4567", SensitiveDataMasker.MaskString("x", "12345678904567"));
        Assert.Equal("*********01", SensitiveDataMasker.MaskString("x", "12345678901"));
    }

    // Correção do Node de 29/11 (fase5-correcoes.test.ts). Vetores gerados com o próprio sensitiveData.ts (ts-node).

    [Fact]
    public void Codigo_de_ciclo_serie_e_patrimonio_com_letras_nao_sao_mascarados()
    {
        var json = SensitiveDataMasker.MaskToJson(new Dictionary<string, object?>
        {
            ["ciclo_codigo"] = "BI-2026-000001", ["numero_serie"] = "SN-1234567890", ["camposAlterados"] = new[] { "status" },
        });
        Assert.Equal("""{"ciclo_codigo":"BI-2026-000001","numero_serie":"SN-1234567890","camposAlterados":["status"]}""", json);
        Assert.Equal("Sala 1234567890", SensitiveDataMasker.MaskString("texto_ok", "Sala 1234567890"));
        Assert.Equal("/base-instalada/geral?status=PENDENTE&situacao=ATIVO",
            SensitiveDataMasker.MaskString("route", "/base-instalada/geral?status=PENDENTE&situacao=ATIVO"));
    }

    [Theory]
    [InlineData("contato", "(11) 98765-4321", "(**) *****-**21")]
    [InlineData("doc", "123.456.789-09", "***.***.***-09")]
    [InlineData("telefone", "ramal 12", "***MASKED***")]
    [InlineData("cnpj", "12.ABC.345/01DE-35", "**.ABC.***/01DE-35")]
    [InlineData("phone_digits", "+55 (11) 98765-4321", "+** (**) *****-**21")]
    [InlineData("serie_num", "1234567890", "********90")]
    [InlineData("espacos", "   ", "   ")]
    public void Valor_numerico_ou_nome_do_campo_continuam_mascarando(string key, string value, string expected) =>
        Assert.Equal(expected, SensitiveDataMasker.MaskString(key, value));

    [Theory]
    [InlineData("Ligar (11) 98765-4321 — CPF 123.456.789-09, ciclo BI-2026-000001", "Ligar (**) *****-**21 — CPF ***.***.***-09, ciclo BI-2026-000001")]
    [InlineData("Cliente 11.222.333/0001-81 matriz", "Cliente **.***.***/**01-81 matriz")]
    [InlineData("Tel (11)3456-7890 ou (21) 2345-6789x", "Tel (**)****-**90 ou (21) 2345-6789x")]
    public void Documento_ou_telefone_formatado_em_texto_livre_e_mascarado_e_o_resto_fica(string value, string expected) =>
        Assert.Equal(expected, SensitiveDataMasker.MaskString("observacao", value));

    [Fact]
    public void Espaco_do_JavaScript_conta_como_pontuacao_numerica()
    {
        var nbsp = (char)0xA0;
        Assert.Equal($"**{nbsp}*******21", SensitiveDataMasker.MaskString("nbsp", $"11{nbsp}987654321")); // \s do JS inclui o NBSP
    }
}

/// <summary>"Hoje" e "agora" no horário de São Paulo (saoPauloTime.ts do Node, 29/11) e o relógio da aplicação.</summary>
public sealed class SaoPauloTimeTests
{
    private sealed class FixedTime(DateTimeOffset instant) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => instant;
    }

    [Fact]
    public void As_22h_de_Sao_Paulo_01h_UTC_do_dia_seguinte_ainda_e_o_mesmo_dia()
    {
        var instante = DateTimeOffset.Parse("2026-11-30T01:30:00Z", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal("2026-11-29", SaoPauloTime.Today(instante));
        Assert.Equal("2026-11-29 22:30:00", SaoPauloTime.NowDateTime(instante));

        var clock = new SystemClock(new FixedTime(instante));
        Assert.Equal(new DateTime(2026, 11, 29, 22, 30, 0), clock.Now);
        Assert.Equal(DateTimeKind.Unspecified, clock.Now.Kind);
        Assert.Equal(new DateTime(2026, 11, 29), clock.Now.Date);
        Assert.Equal(new DateTime(2026, 11, 30, 1, 30, 0, DateTimeKind.Utc), clock.UtcNow);
        Assert.Equal(TimeSpan.FromHours(-3), clock.UtcOffset);
    }

    [Fact]
    public void Meia_noite_e_comeco_do_dia()
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Equal("2026-11-29 00:00:00", SaoPauloTime.NowDateTime(DateTimeOffset.Parse("2026-11-29T03:00:00Z", culture)));
        Assert.Equal("2026-11-28", SaoPauloTime.Today(DateTimeOffset.Parse("2026-11-29T02:59:59Z", culture)));
        Assert.Equal("America/Sao_Paulo", SaoPauloTime.TimeZoneId);
    }

    [Fact]
    public void Trim_do_JavaScript()
    {
        var nbsp = (char)0xA0;
        var bom = (char)0xFEFF;
        var nel = (char)0x85;
        Assert.Equal("a b", NodeCompat.JsTrim($"{nbsp}{bom} a b \t\n"));
        Assert.Equal($"{nel}x{nel}", NodeCompat.JsTrim($"{nel}x{nel}")); // U+0085 não é espaço no JavaScript
        Assert.Equal(string.Empty, NodeCompat.JsTrim("   "));
    }
}
