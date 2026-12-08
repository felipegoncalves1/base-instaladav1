namespace Techub.BaseInstalada.Api.Tests;

/// <summary>NF-e de exemplo e o que o <c>DanfeService.parseNfeXml</c> do Node devolve para ela (gerado com o próprio Node).</summary>
public static class NfeSamples
{
    public const string Chave = "35260611222333000181550010000012341000012345";

    public const string Xml = """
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
        """;

    /// <summary><c>JSON.stringify(DanfeService.parseNfeXml(Xml))</c>.</summary>
    public const string NodeParse = """
        {"chave_acesso":"35260611222333000181550010000012341000012345","numero":"1234","serie":"1","data_emissao":"2026-06-10","data_emissao_formatted":"10/06/2026","natureza_operacao":"Remessa em comodato","emitente":{"cnpj":"11.222.333/0001-81","nome":"Tecnoset Informática & Serviços LTDA","fantasia":"Tecnoset","ie":"123456789","logradouro":"Rua das Flores","numero":"100","bairro":"Centro","municipio":"São Paulo","uf":"SP","cep":"01001-000","fone":"(11) 3333-4444"},"destinatario":{"cnpj_cpf":"123.456.789-09","nome":"Cliente &#65; Final","ie":"ISENTO","logradouro":"Av. Brasil","numero":"S/N","bairro":"Jardim","municipio":"Campinas","uf":"SP","cep":"13000-000"},"itens":[{"numero":"1","codigo":"NB-01","descricao":"Notebook Dell Latitude","ncm":"84713012","cfop":"5908","unidade":"UN","quantidade":"2,00","valor_unitario":"4.500,01","valor_total":"9.000,01"},{"numero":"2","codigo":"MN-02","descricao":"Monitor 24\" <LED>","ncm":"85285200","cfop":"5908","unidade":"PC","quantidade":"1,00","valor_unitario":"1.234.567,89","valor_total":"0,00"}],"totais":{"base_calculo_icms":"0,00","valor_icms":"0,00","valor_ipi":"-0,00","valor_pis":"1,01","valor_cofins":"2,68","valor_produtos":"1.243.567,90","valor_frete":"0,00","valor_seguro":"15,50","desconto":"1,00","outras_despesas":"1.000,00","valor_total_nf":"1.243.567,90"},"protocolo":"135260000012345","data_autorizacao":"2026-06-10","data_autorizacao_formatted":"10/06/2026","xMotivo":"Autorizado o uso da NF-e"}
        """;
}
