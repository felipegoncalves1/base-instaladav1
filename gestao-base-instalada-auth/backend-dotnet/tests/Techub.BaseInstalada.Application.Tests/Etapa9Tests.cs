using System.Text.Json;
using Techub.BaseInstalada.Application.Diretorio;
using Techub.BaseInstalada.Application.Integracoes;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>Regras puras da etapa 9a (e o alinhamento da 10a): leitura do corpo da integração, validação do item, paginação das consultas e as recusas do AD no login.</summary>
public sealed class Etapa9Tests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private const string Base = """
        {"sourceSystem":"S","externalId":12,"cliente":{"razaoSocial":"","cnpj":0,"codigoTerceiros":false},"projeto":{"codigoProjeto":"P","nomeProjeto":"N"},
         "contrato":"x","itens":[ITEM]}
        """;

    private static (EscopoPayload Payload, bool Invalid) Read(string item)
    {
        var reader = new EscopoPayloadReader();
        var payload = reader.Read(Json(Base.Replace("ITEM", item, StringComparison.Ordinal)));
        return (payload, reader.Invalid);
    }

    [Fact]
    public void Texto_do_corpo_com_a_verdade_e_o_String_do_JavaScript()
    {
        var (payload, invalid) = Read("""{"quantidade":"3","loja":{"codigoTerceiros":"244/4","tipo":5},"fabricante":null,"modelo":[],"observacao":true}""");
        Assert.False(invalid);
        Assert.Equal(new JsText(true, true, "12"), payload.ExternalId);     // número: String(12)
        Assert.Equal(new JsText(true, false, ""), payload.Cliente.RazaoSocial);
        Assert.Equal(new JsText(true, false, "0"), payload.Cliente.Cnpj);   // 0 é falso, mas o MySQL gravaria "0"
        Assert.Equal(new JsText(true, false, "false"), payload.Cliente.CodigoTerceiros);
        Assert.Equal(JsText.Absent, payload.Description);
        var item = Assert.Single(payload.Itens);
        Assert.Equal((3, "5", true, false), (item.Quantidade, item.Loja!.Tipo.Value, item.Observacao.Truthy, item.FormatoAntigo));
        Assert.Null(item.Fabricante);                                   // null = sem o objeto
        Assert.NotNull(item.Modelo);                                    // lista = objeto sem campos (o item.modelo?.nome do Node)
        Assert.False(item.Modelo!.Nome.Present);
        Assert.False(payload.Contrato!.NumeroContrato.Truthy);          // texto no lugar do objeto: sem campos

        Assert.True(Read("""{"quantidade":1.5}""").Invalid);
        Assert.True(Read("""{"quantidade":"abc"}""").Invalid);
        Assert.True(Read("""{"quantidade":true}""").Invalid);
        Assert.True(Read("""{"loja":{"nomeFantasia":{"x":1}}}""").Invalid);
        Assert.True(Read("""{"localidade":{"nome":"L"}}""").Payload.Itens[0].FormatoAntigo); // AJ-API-01: o formato antigo é reconhecido (e recusado)
        Assert.False(Read("""{"quantidade":null}""").Invalid);
        Assert.False(Read("5").Invalid); // item que não é objeto: sem campos (o Node acusa os obrigatórios)
    }

    [Fact]
    public void Validacao_do_item_na_ordem_e_com_as_mensagens_do_Node()
    {
        // AJ-API-01: o formato antigo (com "localidade") é recusado; a loja é obrigatória, com o código no formato da CLI-01; o cliente do cabeçalho não é
        // mais exigido (só completa a loja).
        var (payload, _) = Read("""{"quantidade":-1,"localidade":{"nome":"L","tipo":"galpão"},"tipoAtivo":{"nome":"T"}}""");
        Assert.Equal(
        [
            "Quantidade deve ser maior que zero.", IntegracaoMessages.FormatoAntigo, "Fabricante.nome é obrigatório.", "Modelo.nome é obrigatório.",
        ], IntegracaoEscopoService.ValidateItem(payload, payload.Itens[0]));

        (payload, _) = Read("""{"quantidade":2,"fabricante":{"nome":"F"},"tipoAtivo":{"nome":"T"},"modelo":{"nome":"M"}}""");
        Assert.Equal([IntegracaoMessages.LojaObrigatoria], IntegracaoEscopoService.ValidateItem(payload, payload.Itens[0]));
        (payload, _) = Read("""{"quantidade":2,"loja":{"nomeFantasia":"L"},"fabricante":{"nome":"F"},"tipoAtivo":{"nome":"T"},"modelo":{"nome":"M"}}""");
        Assert.Equal([IntegracaoMessages.LojaCodigoObrigatorio], IntegracaoEscopoService.ValidateItem(payload, payload.Itens[0]));
        (payload, _) = Read("""{"quantidade":2,"loja":{"codigoTerceiros":"12A/01"},"fabricante":{"nome":"F"},"tipoAtivo":{"nome":"T"},"modelo":{"nome":"M"}}""");
        Assert.Equal([IntegracaoMessages.LojaCodigoFormato], IntegracaoEscopoService.ValidateItem(payload, payload.Itens[0]));
        (payload, _) = Read("""{"quantidade":2,"loja":{"codigoTerceiros":"244/4"},"fabricante":{"nome":"F"},"tipoAtivo":{"nome":"T"},"modelo":{"nome":"M"}}""");
        Assert.Empty(IntegracaoEscopoService.ValidateItem(payload, payload.Itens[0]));
        Assert.Equal("itens=1 externalId=12", IntegracaoEscopoService.RequestSummary(payload));
    }

    [Theory]
    [InlineData(null, null, 1L, 20, 0L)]
    [InlineData("x", "y", 1L, 20, 0L)]        // NaN: o padrão (antes ecoava null e listava tudo)
    [InlineData("0", "-1", 1L, 20, 0L)]       // zero e negativo: o padrão (antes pageSize negativo = 500)
    [InlineData("-3", "0", 1L, 20, 0L)]
    [InlineData("3", "1000", 3L, 100, 200L)]  // teto de 100
    [InlineData("2.9", "10.5", 2L, 10, 10L)]  // fração para baixo
    [InlineData("Infinity", "1e30", 1L, 20, 0L)] // infinito e acima de 2^53-1: o padrão
    [InlineData(" 2 ", "0x10", 2L, 16, 16L)]  // o Number() do JavaScript
    public void Paginacao_das_consultas_como_o_resolveIntegracaoPagination_do_Node(string? page, string? size, long expectedPage, int expectedSize,
        long offset) =>
        Assert.Equal((expectedPage, expectedSize, offset), IntegracaoPagination.Resolve(page, size));

    [Fact]
    public void Recusas_do_AD_na_autenticacao()
    {
        DirectoryEntry Entry(bool? enabled = true, bool locked = false, bool expired = false, bool restricted = false) =>
            new("CN=x", "X", "x@t", "x", null, enabled, locked, expired, restricted, null, null, null, null);
        Assert.Null(LdapDirectoryService.StatusFailure(Entry()));
        Assert.Null(LdapDirectoryService.StatusFailure(Entry(enabled: null))); // sem a informação: não recusa
        Assert.Equal(("status_check", "LDAP_USER_DISABLED", 403), Status(Entry(enabled: false)));
        Assert.Equal(("status_check", "LDAP_USER_LOCKED", 403), Status(Entry(locked: true)));
        Assert.Equal(("status_check", "LDAP_USER_RESTRICTED", 403), Status(Entry(expired: true)));
        Assert.Equal(("status_check", "LDAP_USER_RESTRICTED", 403), Status(Entry(restricted: true)));
        Assert.Equal(("status_check", "LDAP_USER_DISABLED", 403), Status(Entry(enabled: false, locked: true))); // a ordem do mapStatusFailure

        Assert.True(LdapDirectoryService.IsInvalidCredentials(new LdapConnectorException(LdapErrorKind.Other, "x", null, 49)));
        Assert.True(LdapDirectoryService.IsInvalidCredentials(new LdapConnectorException(LdapErrorKind.Other, "AcceptSecurityContext error, data 52e, v3839")));
        Assert.True(LdapDirectoryService.IsInvalidCredentials(new LdapConnectorException(LdapErrorKind.Other, "Invalid Credentials")));
        Assert.False(LdapDirectoryService.IsInvalidCredentials(new LdapConnectorException(LdapErrorKind.Other, "Busy", null, 51)));

        static (string, string, int) Status(DirectoryEntry entry)
        {
            var failure = LdapDirectoryService.StatusFailure(entry)!;
            return (failure.Stage, failure.Code, failure.HttpStatus);
        }
    }
}
