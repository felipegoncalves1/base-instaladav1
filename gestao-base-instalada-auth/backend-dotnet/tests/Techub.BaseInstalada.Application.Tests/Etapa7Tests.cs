using System.Text.Encodings.Web;
using System.Text.Json;
using Techub.BaseInstalada.Application.Anexos;
using Techub.BaseInstalada.Application.Danfe;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Favoritos;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Regras puras da etapa 7: leitura do XML da NF-e (vetores gerados com o próprio <c>DanfeService.parseNfeXml</c> do Node, fast-xml-parser
/// 5.8), <c>parseFloat</c>/<c>toLocaleString('pt-BR')</c> do JavaScript, <c>path.extname</c>, a validação dos favoritos de 30/11 e os filtros
/// da consulta de eventos de domínio.
/// </summary>
public sealed class Etapa7Tests
{
    private static readonly JsonSerializerOptions Contract = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    // ── XML da NF-e ──────────────────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(NodeVectors))]
    public void Nfe_le_o_XML_como_o_parseNfeXml_do_Node(string xml, string expected)
    {
        var result = NfeXmlParser.Parse(xml);
        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(expected, JsonSerializer.Serialize(result.Value, Contract));
    }

    [Theory]
    [InlineData("<infNFe/>")]                                   // elemento vazio = "" (falso)
    [InlineData("não é xml")]                                   // texto solto: o fast-xml-parser devolve {}
    [InlineData("")]
    [InlineData("<outro><infNFe/></outro>")]
    [InlineData("<nfe:NFe xmlns:nfe=\"x\"><nfe:infNFe Id=\"NFe1\"/></nfe:NFe>")] // prefixo: o nome fica "nfe:NFe", como no Node
    [InlineData("<<")]                                          // o fast-xml-parser lança aqui; o .NET lê nada (mesmo 400)
    public void Nfe_sem_infNFe_responde_o_erro_do_Node(string xml)
    {
        var error = NfeXmlParser.Parse(xml).Error!;
        Assert.Equal((400, "XML não é uma NF-e válida (infNFe não encontrado)."), (error.Status, error.Message));
    }

    [Fact]
    public void Nfe_com_DTD_e_recusada_sem_resolver_entidades_XXE()
    {
        const string xxe = """
            <?xml version="1.0"?>
            <!DOCTYPE NFe [<!ENTITY xxe SYSTEM "file:///c:/windows/win.ini"><!ENTITY bomba "aaaaaaaaaa">]>
            <NFe><infNFe><ide><nNF>&xxe;&bomba;</nNF></ide></infNFe></NFe>
            """;
        var error = NfeXmlParser.Parse(xxe).Error!;
        Assert.Equal((400, "XML inválido ou mal-formado."), (error.Status, error.Message));
        Assert.Equal("XML inválido ou mal-formado.", NfeXmlParser.Parse("<!doctype x><NFe><infNFe/></NFe>").Error!.Message);
    }

    [Fact]
    public void Nfe_entidades_como_o_fast_xml_parser()
    {
        // Só as 5 do XML são traduzidas; referência numérica, &nbsp; e "&" solto ficam como texto. CDATA não é aparado (o str() apara o todo).
        var nfe = NfeXmlParser.Parse("""<NFe><infNFe><ide><nNF>&lt;1&gt; &amp; &apos;&quot; &#65; &nbsp; A & B</nNF><serie><![CDATA[ x ]]>y</serie></ide></infNFe></NFe>""").Value;
        Assert.Equal(("<1> & '\" &#65; &nbsp; A & B", "x y"), (nfe.Numero, nfe.Serie));
        // O fast-xml-parser também apara os atributos: Id com espaços em volta ainda dá a chave.
        Assert.Equal(new string('1', 44), NfeXmlParser.Parse($"""<NFe><infNFe Id=" NFe{new string('1', 44)} "/></NFe>""").Value.ChaveAcesso);
    }

    [Theory]
    [InlineData("2.0000", "2,00")]
    [InlineData("4500.005", "4.500,01")]
    [InlineData("-0.004", "-0,00")]
    [InlineData("-0", "-0,00")]
    [InlineData("1e-7", "0,00")]
    [InlineData("  12.5abc", "12,50")]
    [InlineData(".5", "0,50")]
    [InlineData("-.5e2", "-50,00")]
    [InlineData("+3", "3,00")]
    [InlineData("1,5", "1,00")]
    [InlineData("5e", "5,00")]
    [InlineData("5e+", "5,00")]
    [InlineData("1.", "1,00")]
    [InlineData("0x10", "0,00")]
    [InlineData("Infinity", "∞")]
    [InlineData("-Infinity", "-∞")]
    [InlineData("0.005", "0,01")]
    [InlineData("1.115", "1,12")]
    [InlineData("2.675", "2,68")]
    [InlineData("999999999999999.995", "1.000.000.000.000.000,00")]
    [InlineData("123456789012345678901234567890", "123.456.789.012.345.680.000.000.000.000,00")]
    [InlineData("1234567.891", "1.234.567,89")]
    public void ParseFloat_e_toLocaleString_ptBR_como_o_JavaScript(string text, string expected)
    {
        // Vetores conferidos no Node 24: (parseFloat(v)).toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 }).
        Assert.Equal(expected, NodeCompat.ToLocalePtBr(NodeCompat.ParseFloat(text)));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("-")]
    [InlineData(".")]
    [InlineData("e5")]
    public void ParseFloat_sem_numero_e_NaN(string text) => Assert.True(double.IsNaN(NodeCompat.ParseFloat(text)));

    // ── Anexos ───────────────────────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("nota.PDF", ".PDF")]
    [InlineData("nota.fiscal.xml", ".xml")]
    [InlineData("sem-extensao", "")]
    [InlineData(".pdf", "")]
    [InlineData("..pdf", ".pdf")]
    [InlineData("a.", ".")]
    [InlineData("..", "")]
    [InlineData("...", ".")]
    [InlineData("", "")]
    public void Extname_como_o_path_extname_do_Node(string name, string expected) => Assert.Equal(expected, AttachmentRules.Extname(name));

    // ── Favoritos (validateFavoritePayload, Node 30/11) ──────────────────────────────────────────────────────────────

    [Fact]
    public void Favorito_valido_passa_e_cada_campo_invalido_responde_400_no_campo()
    {
        JsonElement? S(string value) => Json(JsonSerializer.Serialize(value));
        Assert.Null(FavoritesService.ValidatePayload(S("MENU"), S("ativos"), S("Ativos"), S("/ativos"), S("hard-drive"), S("ativos"), Json("0")));
        Assert.Null(FavoritesService.ValidatePayload(null, S("k"), S("l"), S("/r"), null, null, null));

        var tipo = FavoritesService.ValidatePayload(S("OUTRO"), S("k"), S("l"), S("/r"), null, null, null)!;
        Assert.Equal((400, "Tipo de favorito inválido. Use: MENU, ACTION, FILTER.", (object?)"type"), (tipo.Status, tipo.Message, tipo.Details![0]["field"]));
        Assert.Equal("label", FavoritesService.ValidatePayload(null, S("k"), S(new string('x', 201)), S("/r"), null, null, null)!.Details![0]["field"]);
        Assert.Equal("route", FavoritesService.ValidatePayload(null, S("k"), S("l"), S(new string('x', 501)), null, null, null)!.Details![0]["field"]);
        Assert.Null(FavoritesService.ValidatePayload(null, S(new string('x', 100)), S(new string('x', 200)), S(new string('x', 500)), S(new string('x', 100)),
            S(new string('x', 100)), Json("-3")));
        var ordem = FavoritesService.ValidatePayload(null, S("k"), S("l"), S("/r"), null, null, Json("1.5"))!;
        Assert.Equal(("sortOrder deve ser um número inteiro.", (object?)"sortOrder"), (ordem.Message, ordem.Details![0]["field"]));
        Assert.Null(FavoritesService.ValidatePayload(null, S("k"), S("l"), S("/r"), null, null, Json("2.0"))); // Number.isInteger(2.0)
        Assert.Equal("sortOrder", FavoritesService.ValidatePayload(null, S("k"), S("l"), S("/r"), null, null, Json("true"))!.Details![0]["field"]);
        Assert.Equal("key deve ser texto.", FavoritesService.ValidatePayload(null, Json("1"), S("l"), S("/r"), null, null, null)!.Message);
    }

    // ── Eventos de domínio ───────────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(null, false, null)]
    [InlineData("", false, null)]
    [InlineData("0", false, null)]
    [InlineData("abc", false, null)]
    [InlineData("12", true, 12)]
    [InlineData(" 12 ", true, 12)]
    [InlineData("0x10", true, 16)]
    [InlineData("1.5", true, null)]          // filtro que nunca casa
    [InlineData("99999999999", true, null)]
    public void Filtro_numerico_dos_eventos_como_o_Number_do_Node(string? raw, bool applies, int? value)
    {
        var filter = NumberFilter.Parse(raw);
        Assert.Equal(applies, filter is not null);
        Assert.Equal(value, filter?.Value);
    }

    [Theory]
    [InlineData("2026-11-30", "2026-11-30T00:00:00")]
    [InlineData("2026-11-30T10:15", "2026-11-30T10:15:00")]
    [InlineData("2026-11-30 10:15:30", "2026-11-30T10:15:30")]
    [InlineData("2026-11-30T10:15:30.250", "2026-11-30T10:15:30.2500000")]
    public void Data_hora_dos_eventos_como_o_MySQL_converte_o_texto(string raw, string expected) =>
        Assert.Equal(DateTime.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), DomainEventQueryService.ParseDateTime(raw));

    [Theory]
    [InlineData("ontem")]
    [InlineData("30/11/2026")]
    public void Data_hora_invalida_ignora_o_filtro(string raw) => Assert.Null(DomainEventQueryService.ParseDateTime(raw));

    public static TheoryData<string, string> NodeVectors() => new()
    {
        {
            """
            <?xml version="1.0" encoding="UTF-8"?>
            <nfeProc xmlns="http://www.portalfiscal.inf.br/nfe" versao="4.00">
              <NFe xmlns="http://www.portalfiscal.inf.br/nfe">
                <infNFe Id="NFe35260611222333000181550010000012341000012345" versao="4.00">
                  <ide><natOp>Remessa em comodato</natOp><serie>1</serie><nNF>1234</nNF><dhEmi>2026-06-10T09:15:00-03:00</dhEmi></ide>
                  <emit><CNPJ>11222333000181</CNPJ><xNome>Tecnoset Informática &amp; Serviços LTDA</xNome><xFant>Tecnoset</xFant>
                    <enderEmit><xLgr>Rua das Flores</xLgr><nro>100</nro><xBairro>Centro</xBairro><xMun>São Paulo</xMun><UF>SP</UF><CEP>01001000</CEP><fone>1133334444</fone></enderEmit>
                    <IE>123456789</IE></emit>
                  <dest><CPF>12345678909</CPF><xNome>Cliente &#65; Final</xNome><enderDest><xLgr>Av. Brasil</xLgr><nro>S/N</nro><xBairro>Jardim</xBairro><xMun>Campinas</xMun><UF>SP</UF><CEP>13000-000</CEP></enderDest><IE>ISENTO</IE></dest>
                  <det nItem="1"><prod><cProd>NB-01</cProd><xProd>Notebook Dell Latitude</xProd><NCM>84713012</NCM><CFOP>5908</CFOP><uCom>UN</uCom><qCom>2.0000</qCom><vUnCom>4500.005</vUnCom><vProd>9000.01</vProd></prod><imposto><IPI><IPITrib><vIPI>0</vIPI></IPITrib></IPI></imposto></det>
                  <det nItem="2"><prod><cProd>MN-02</cProd><xProd><![CDATA[ Monitor 24" <LED> ]]></xProd><NCM>85285200</NCM><CFOP>5908</CFOP><uCom>PC</uCom><qCom>1</qCom><vUnCom>1234567.891</vUnCom><vProd>abc</vProd></prod></det>
                  <total><ICMSTot><vBC>0.00</vBC><vICMS>0</vICMS><vIPI>-0.004</vIPI><vPIS>1.005</vPIS><vCOFINS>2.675</vCOFINS><vProd>1243567.90</vProd><vFrete/><vSeg>  15.5  </vSeg><vDesc>1,50</vDesc><vOutro>1e3</vOutro><vNF>1243567.9</vNF></ICMSTot></total>
                </infNFe>
              </NFe>
              <protNFe versao="4.00"><infProt><tpAmb>1</tpAmb><chNFe>35260611222333000181550010000012341000012345</chNFe><dhRecbto>2026-06-10T09:16:01-03:00</dhRecbto><nProt>135260000012345</nProt><xMotivo>Autorizado o uso da NF-e</xMotivo></infProt></protNFe>
            </nfeProc>
            """,
            """
            {"chave_acesso":"35260611222333000181550010000012341000012345","numero":"1234","serie":"1","data_emissao":"2026-06-10","data_emissao_formatted":"10/06/2026","natureza_operacao":"Remessa em comodato","emitente":{"cnpj":"11.222.333/0001-81","nome":"Tecnoset Informática & Serviços LTDA","fantasia":"Tecnoset","ie":"123456789","logradouro":"Rua das Flores","numero":"100","bairro":"Centro","municipio":"São Paulo","uf":"SP","cep":"01001-000","fone":"(11) 3333-4444"},"destinatario":{"cnpj_cpf":"123.456.789-09","nome":"Cliente &#65; Final","ie":"ISENTO","logradouro":"Av. Brasil","numero":"S/N","bairro":"Jardim","municipio":"Campinas","uf":"SP","cep":"13000-000"},"itens":[{"numero":"1","codigo":"NB-01","descricao":"Notebook Dell Latitude","ncm":"84713012","cfop":"5908","unidade":"UN","quantidade":"2,00","valor_unitario":"4.500,01","valor_total":"9.000,01"},{"numero":"2","codigo":"MN-02","descricao":"Monitor 24\" <LED>","ncm":"85285200","cfop":"5908","unidade":"PC","quantidade":"1,00","valor_unitario":"1.234.567,89","valor_total":"0,00"}],"totais":{"base_calculo_icms":"0,00","valor_icms":"0,00","valor_ipi":"-0,00","valor_pis":"1,01","valor_cofins":"2,68","valor_produtos":"1.243.567,90","valor_frete":"0,00","valor_seguro":"15,50","desconto":"1,00","outras_despesas":"1.000,00","valor_total_nf":"1.243.567,90"},"protocolo":"135260000012345","data_autorizacao":"2026-06-10","data_autorizacao_formatted":"10/06/2026","xMotivo":"Autorizado o uso da NF-e"}
            """
        },
        {
            """
            <NFe><infNFe versao="4.00"><ide><nNF>7</nNF><serie> </serie><dEmi>2025-12-01</dEmi></ide><emit><CNPJ>12.ABC.345/01DE-35</CNPJ><enderEmit><fone>(11) 98765-4321</fone><CEP>123</CEP></enderEmit></emit><dest><CNPJ>123</CNPJ></dest><det><prod/></det><det/></infNFe><protNFe><infProt><chNFe> 35260611222333000181550010000012341000012345 </chNFe></infProt></protNFe></NFe>
            """,
            """
            {"chave_acesso":"35260611222333000181550010000012341000012345","numero":"7","serie":null,"data_emissao":"2025-12-01","data_emissao_formatted":"01/12/2025","natureza_operacao":null,"emitente":{"cnpj":"12.ABC.345/01DE-35","nome":null,"fantasia":null,"ie":null,"logradouro":null,"numero":null,"bairro":null,"municipio":null,"uf":null,"cep":"123","fone":"(11) 98765-4321"},"destinatario":{"cnpj_cpf":"123","nome":null,"ie":null,"logradouro":null,"numero":null,"bairro":null,"municipio":null,"uf":null,"cep":null},"itens":[{"numero":"","codigo":"","descricao":"","ncm":"","cfop":"","unidade":"","quantidade":"0,00","valor_unitario":"0,00","valor_total":"0,00"},{"numero":"","codigo":"","descricao":"","ncm":"","cfop":"","unidade":"","quantidade":"0,00","valor_unitario":"0,00","valor_total":"0,00"}],"totais":{"base_calculo_icms":"0,00","valor_icms":"0,00","valor_ipi":"0,00","valor_pis":"0,00","valor_cofins":"0,00","valor_produtos":"0,00","valor_frete":"0,00","valor_seguro":"0,00","desconto":"0,00","outras_despesas":"0,00","valor_total_nf":"0,00"},"protocolo":null,"data_autorizacao":null,"data_autorizacao_formatted":null,"xMotivo":null}
            """
        },
        {
            """
            <nfeProc><NFe><infNFe Id="NFe123"><ide><nNF>1</nNF><nNF>2</nNF><serie a="x">3</serie></ide><det nItem="9">texto</det></infNFe></NFe><protNFe><infProt><chNFe>35260611222333000181550010000012341000012345</chNFe></infProt></protNFe></nfeProc>
            """,
            """
            {"chave_acesso":"35260611222333000181550010000012341000012345","numero":"1,2","serie":"[object Object]","data_emissao":null,"data_emissao_formatted":null,"natureza_operacao":null,"emitente":{"cnpj":null,"nome":null,"fantasia":null,"ie":null,"logradouro":null,"numero":null,"bairro":null,"municipio":null,"uf":null,"cep":null,"fone":null},"destinatario":{"cnpj_cpf":null,"nome":null,"ie":null,"logradouro":null,"numero":null,"bairro":null,"municipio":null,"uf":null,"cep":null},"itens":[{"numero":"9","codigo":"","descricao":"","ncm":"","cfop":"","unidade":"","quantidade":"0,00","valor_unitario":"0,00","valor_total":"0,00"}],"totais":{"base_calculo_icms":"0,00","valor_icms":"0,00","valor_ipi":"0,00","valor_pis":"0,00","valor_cofins":"0,00","valor_produtos":"0,00","valor_frete":"0,00","valor_seguro":"0,00","desconto":"0,00","outras_despesas":"0,00","valor_total_nf":"0,00"},"protocolo":null,"data_autorizacao":null,"data_autorizacao_formatted":null,"xMotivo":null}
            """
        },
        {
            """
            <nfeProc><NFe><infNFe Id="NFe35260611222333000181550010000012341000012345"><ide><nNF>55</nNF><serie>2</serie></ide><emit><xNome>Empresa &nbsp; X</xNome>
            """,
            """
            {"chave_acesso":"35260611222333000181550010000012341000012345","numero":"55","serie":"2","data_emissao":null,"data_emissao_formatted":null,"natureza_operacao":null,"emitente":{"cnpj":null,"nome":"Empresa &nbsp; X","fantasia":null,"ie":null,"logradouro":null,"numero":null,"bairro":null,"municipio":null,"uf":null,"cep":null,"fone":null},"destinatario":{"cnpj_cpf":null,"nome":null,"ie":null,"logradouro":null,"numero":null,"bairro":null,"municipio":null,"uf":null,"cep":null},"itens":[],"totais":{"base_calculo_icms":"0,00","valor_icms":"0,00","valor_ipi":"0,00","valor_pis":"0,00","valor_cofins":"0,00","valor_produtos":"0,00","valor_frete":"0,00","valor_seguro":"0,00","desconto":"0,00","outras_despesas":"0,00","valor_total_nf":"0,00"},"protocolo":null,"data_autorizacao":null,"data_autorizacao_formatted":null,"xMotivo":null}
            """
        },
        {
            """
            <infNFe><ide><nNF>8</nNF></ide></infNFe>
            """,
            """
            {"chave_acesso":null,"numero":"8","serie":null,"data_emissao":null,"data_emissao_formatted":null,"natureza_operacao":null,"emitente":{"cnpj":null,"nome":null,"fantasia":null,"ie":null,"logradouro":null,"numero":null,"bairro":null,"municipio":null,"uf":null,"cep":null,"fone":null},"destinatario":{"cnpj_cpf":null,"nome":null,"ie":null,"logradouro":null,"numero":null,"bairro":null,"municipio":null,"uf":null,"cep":null},"itens":[],"totais":{"base_calculo_icms":"0,00","valor_icms":"0,00","valor_ipi":"0,00","valor_pis":"0,00","valor_cofins":"0,00","valor_produtos":"0,00","valor_frete":"0,00","valor_seguro":"0,00","desconto":"0,00","outras_despesas":"0,00","valor_total_nf":"0,00"},"protocolo":null,"data_autorizacao":null,"data_autorizacao_formatted":null,"xMotivo":null}
            """
        },
    };
}
