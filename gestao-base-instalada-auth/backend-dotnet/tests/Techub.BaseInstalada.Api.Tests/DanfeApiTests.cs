using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Techub.Core.Api.Pdf;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>Leitura do PDF gerado nos testes: estrutura (xref) e o fluxo de conteúdo descomprimido.</summary>
public static class PdfInspector
{
    /// <summary>Confere cabeçalho, deslocamentos da tabela xref e trailer; devolve o fluxo de conteúdo da página (texto dos operadores).</summary>
    public static string ContentOf(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        Assert.StartsWith("%PDF-1.3\n", text);
        Assert.EndsWith("%%EOF\n", text);
        var startxref = int.Parse(text[(text.LastIndexOf("startxref\n", StringComparison.Ordinal) + 10)..].Split('\n')[0], System.Globalization.CultureInfo.InvariantCulture);
        Assert.StartsWith("xref\n0 8\n", text[startxref..]);
        var entries = text[(startxref + 9)..].Split('\n').Skip(1).Take(7).ToList();
        for (var i = 0; i < entries.Count; i++)
        {
            var offset = int.Parse(entries[i][..10], System.Globalization.CultureInfo.InvariantCulture);
            Assert.StartsWith($"{i + 1} 0 obj\n", text[offset..]);
        }
        Assert.Contains("/BaseFont /Helvetica /Encoding /WinAnsiEncoding", text);
        Assert.Contains("/BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding", text);
        Assert.Contains("/MediaBox [0 0 595.28 841.89]", text);

        var lengthAt = text.IndexOf("/Length ", StringComparison.Ordinal) + 8;
        var length = int.Parse(text[lengthAt..text.IndexOf(' ', lengthAt)], System.Globalization.CultureInfo.InvariantCulture);
        var start = text.IndexOf("stream\n", lengthAt, StringComparison.Ordinal) + 7;
        Assert.Equal("\nendstream", text.Substring(start + length, 10));
        using var zlib = new ZLibStream(new MemoryStream(pdf, start, length), CompressionMode.Decompress);
        using var reader = new StreamReader(zlib, Encoding.ASCII);
        return reader.ReadToEnd();
    }

    /// <summary>Texto em hexadecimal WinAnsi, como aparece no operador <c>Tj</c>.</summary>
    public static string Hex(string text) => $"<{string.Concat(text.Select(c => StandardFonts.WinAnsi(c)!.Value.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)))}>";
}

/// <summary>DANFE / NF-e (parse, prévia e o PDF do XML gravado no ciclo), comparados ao DanfeController/DanfeService do Node.</summary>
public sealed class DanfeApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private CicloSeed _s = null!;
    private int _comXml, _semXml, _outroProjeto;

    public async ValueTask InitializeAsync()
    {
        _s = await CicloTestData.SeedAsync(factory);
        _comXml = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000001", _s.Ativo1, c =>
        {
            c.XmlNf = NfeSamples.Xml; c.ProjetoId = _s.Base.ProjetoAtivo;
        });
        _semXml = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000002", _s.Ativo2, c => c.XmlNf = "");
        _outroProjeto = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000003", _s.Ativo3, c =>
        {
            c.XmlNf = NfeSamples.Xml; c.ProjetoId = _s.Base.ProjetoInativo;
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin() => factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu1);

    private static string Body(object value) => JsonSerializer.Serialize(value);

    private async Task<(HttpStatusCode Status, string Body)> RawAsync(HttpResponseMessage response) =>
        (response.StatusCode, await response.Content.ReadAsStringAsync(Ct));

    [Fact]
    public async Task Parse_devolve_os_campos_como_o_Node_fora_do_envelope()
    {
        var response = await Admin().PostAsync("/api/v1/danfe/parse", Http.Body(Body(new { xml = NfeSamples.Xml })), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.JsonAsync();
        Assert.Equal(["success", "data"], json.Keys());
        Assert.True(json.GetProperty("success").GetBoolean());
        Assert.Equal(NfeSamples.NodeParse, json.GetProperty("data").GetRawText());
    }

    [Fact]
    public async Task Parse_e_previa_validam_o_corpo_como_o_Node()
    {
        foreach (var url in new[] { "/api/v1/danfe/parse", "/api/v1/danfe/preview" })
        {
            // xml ausente, vazio, só espaços ou que não é texto (no Node, número/objeto derrubava o processo: aqui é 400 — ADR-021).
            foreach (var body in new[] { "{}", """{"xml":""}""", """{"xml":"   "}""", """{"xml":null}""", """{"xml":5}""", """{"xml":{"a":1}}""", "[]" })
                Assert.Equal((HttpStatusCode.BadRequest, """{"success":false,"message":"XML da NF-e é obrigatório."}"""),
                    await RawAsync(await Admin().PostAsync(url, Http.Body(body), Ct)));
            Assert.Equal((HttpStatusCode.BadRequest, """{"success":false,"message":"XML não é uma NF-e válida (infNFe não encontrado)."}"""),
                await RawAsync(await Admin().PostAsync(url, Http.Body(Body(new { xml = "<infNFe/>" })), Ct)));
            Assert.Equal((HttpStatusCode.BadRequest, """{"success":false,"message":"XML inválido ou mal-formado."}"""),
                await RawAsync(await Admin().PostAsync(url, Http.Body(Body(new { xml = "<!DOCTYPE a [<!ENTITY e SYSTEM \"file:///etc/passwd\">]><NFe><infNFe>&e;</infNFe></NFe>" })), Ct)));

            // Corpo que o express.json estrito recusa e recusas dos middlewares: no envelope.
            var texto = await Admin().PostAsync(url, Http.Body("5"), Ct);
            Assert.Equal(HttpStatusCode.BadRequest, texto.StatusCode);
            (await texto.JsonAsync()).AssertError("INVALID_JSON", "Payload JSON inválido.");
            var semBu = await factory.ClientFor(_s.Base.Admin, "admin").PostAsync(url, Http.Body(Body(new { xml = NfeSamples.Xml })), Ct);
            Assert.Equal(HttpStatusCode.Forbidden, semBu.StatusCode);
            (await semBu.JsonAsync()).AssertError("FORBIDDEN", "Você não possui permissão para executar esta ação neste módulo.");
        }
        // Sem permissão de módulo: o Operador (sem base_instalada) também usa parse e prévia.
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        Assert.Equal(HttpStatusCode.OK, (await ana.PostAsync("/api/v1/danfe/parse", Http.Body(Body(new { xml = NfeSamples.Xml })), Ct)).StatusCode);
    }

    [Fact]
    public async Task Previa_gera_o_PDF_com_o_layout_do_Node()
    {
        var response = await Admin().PostAsync("/api/v1/danfe/preview", Http.Body(Body(new { xml = NfeSamples.Xml })), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType!.ToString());
        Assert.Equal("inline; filename=\"DANFE-preview.pdf\"", string.Join(",", response.Content.Headers.GetValues("Content-Disposition")));
        var pdf = await response.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal(pdf.Length, response.Content.Headers.ContentLength);

        var content = PdfInspector.ContentOf(pdf);
        foreach (var text in new[]
                 {
                     "DANFE", "Documento Auxiliar da", "Nota Fiscal Eletrônica", "Nº 1234", "Série: 1", "Tecnoset Informática & Serviços LTDA",
                     "Rua das Flores, nº 100, Centro, São Paulo, SP, 01001-000", "Fone: (11) 3333-4444", "CHAVE DE ACESSO",
                     "3526 0611 2223 3300 0181 5500 1000 0012 3410 0001 2345", "NATUREZA DA OPERAÇÃO", "Remessa em comodato", "10/06/2026",
                     "11.222.333/0001-81", "DESTINATÁRIO / REMETENTE", "Cliente &#65; Final", "123.456.789-09", "Av. Brasil, nº S/N, Jardim",
                     "SP — 13000-000", "DADOS DOS PRODUTOS / SERVIÇOS", "VL. UNIT.", "Notebook Dell Latitude", "4.500,01", "9.000,01",
                     "Monitor 24\" <LED>", "CÁLCULO DO IMPOSTO", "VL. TOTAL NF", "1.243.567,90", "-0,00", "PROTOCOLO DE AUTORIZAÇÃO DE USO",
                     "Protocolo: 135260000012345   |   Autorizado em: 10/06/2026   |   Autorizado o uso da NF-e",
                     "Documento gerado pelo sistema de Gestão de Base Instalada — TecHub. Validade sujeita à autorização da SEFAZ.",
                 })
            Assert.Contains(PdfInspector.Hex(text), content);
        Assert.Contains("/F2 10 Tf", content);                  // Helvetica-Bold 10 (nome do emitente e número)
        Assert.Contains("0.9608 0.9608 0.9608 rg", content);    // #f5f5f5 do quadro do DANFE
        Assert.Contains("0.1765 0.4157 0.1765 rg", content);    // #2d6a2d do protocolo

        // Quadro do cálculo do imposto (Node de 30/11): 5 colunas de floor(cw/6) = 92 pt e a última com o resto da linha (totRem =
        // 95,28 pt), de x = 480 até a margem direita (575,28). Antes a última tinha totRem + totW (187,28) e ia até x ≈ 667, fora da folha.
        var retangulos = System.Text.RegularExpressions.Regex.Matches(content, @"(-?\d+(?:\.\d+)?) (-?\d+(?:\.\d+)?) (\d+(?:\.\d+)?) (\d+(?:\.\d+)?) re [Sf]")
            .Select(m => (X: double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
                W: double.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture)))
            .ToList();
        Assert.NotEmpty(retangulos);
        Assert.All(retangulos, r => Assert.True(r.X + r.W <= PdfPage.A4Width - 20 + 0.01, $"retângulo além da margem direita: x={r.X}, largura={r.W}"));
        Assert.Contains("0.6667 0.6667 0.6667 RG 0.5 w 480 ", content);
        Assert.Contains(retangulos, r => r.X == 480 && r.W == 95.28);
        Assert.DoesNotContain(retangulos, r => r.W == 187.28);

        // Sem chave, sem protocolo e com mais de 20 itens.
        var itens = string.Concat(Enumerable.Range(1, 23).Select(i => $"<det nItem=\"{i}\"><prod><xProd>Item {i}</xProd></prod></det>"));
        var semChave = await Admin().PostAsync("/api/v1/danfe/preview", Http.Body(Body(new { xml = $"<NFe><infNFe>{itens}</infNFe></NFe>" })), Ct);
        var conteudo = PdfInspector.ContentOf(await semChave.Content.ReadAsByteArrayAsync(Ct));
        Assert.Contains(PdfInspector.Hex("Chave de acesso não disponível"), conteudo);
        Assert.Contains(PdfInspector.Hex("EMITENTE"), conteudo);
        Assert.Contains(PdfInspector.Hex("Item 20"), conteudo);
        Assert.DoesNotContain(PdfInspector.Hex("Item 21"), conteudo);
        Assert.Contains(PdfInspector.Hex("... e mais 3 itens (ver XML completo)"), conteudo);
        Assert.DoesNotContain(PdfInspector.Hex("PROTOCOLO DE AUTORIZAÇÃO DE USO"), conteudo);
    }

    [Fact]
    public async Task Danfe_do_ciclo_valida_como_o_Node()
    {
        var response = await Admin().GetAsync($"/api/v1/base-instalada/{_comXml}/danfe", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType!.ToString());
        Assert.Equal("inline; filename=\"DANFE-BI-2026-000001.pdf\"", string.Join(",", response.Content.Headers.GetValues("Content-Disposition")));
        Assert.Contains(PdfInspector.Hex("Nº 1234"), PdfInspector.ContentOf(await response.Content.ReadAsByteArrayAsync(Ct)));

        foreach (var (id, status, message) in new[]
                 {
                     ("abc", HttpStatusCode.BadRequest, "ID do ciclo inválido."),
                     ("0", HttpStatusCode.BadRequest, "ID do ciclo inválido."),
                     ("1.5", HttpStatusCode.NotFound, "Ciclo não encontrado."),
                     ("999999", HttpStatusCode.NotFound, "Ciclo não encontrado."),
                     (_semXml.ToString(System.Globalization.CultureInfo.InvariantCulture), HttpStatusCode.NotFound, "Este ciclo não possui XML da NF-e armazenado."),
                 })
            Assert.Equal((status, $$"""{"success":false,"message":"{{message}}"}"""),
                await RawAsync(await Admin().GetAsync($"/api/v1/base-instalada/{id}/danfe", Ct)));

        // Outra BU: não encontrado. Acesso restrito: 403 fora do projeto; ciclo sem projeto passa da conferência.
        Assert.Equal(HttpStatusCode.NotFound, (await factory.ClientFor(_s.Base.Admin, "admin", _s.Base.Bu2).GetAsync($"/api/v1/base-instalada/{_comXml}/danfe", Ct)).StatusCode);
        await factory.GrantAsync("Operador", false, true, false, false, "base_instalada");
        await factory.RestrictProjectsAsync(_s.Base.Ana, _s.Base.Bu1, _s.Base.ProjetoAtivo);
        var ana = factory.ClientFor(_s.Base.Ana, "ana", _s.Base.Bu1);
        Assert.Equal(HttpStatusCode.OK, (await ana.GetAsync($"/api/v1/base-instalada/{_comXml}/danfe", Ct)).StatusCode);
        Assert.Equal((HttpStatusCode.Forbidden, """{"success":false,"message":"Acesso não autorizado a este ciclo."}"""),
            await RawAsync(await ana.GetAsync($"/api/v1/base-instalada/{_outroProjeto}/danfe", Ct)));
        Assert.Equal(HttpStatusCode.NotFound, (await ana.GetAsync($"/api/v1/base-instalada/{_semXml}/danfe", Ct)).StatusCode);

        // XML gravado que não é NF-e: 400 com a mensagem do parser.
        var invalido = await CicloTestData.AddCicloAsync(factory, _s.Base.Bu1, "BI-2026-000004", _s.AtivoInativo, c => c.XmlNf = "<x/>");
        Assert.Equal((HttpStatusCode.BadRequest, """{"success":false,"message":"XML não é uma NF-e válida (infNFe não encontrado)."}"""),
            await RawAsync(await Admin().GetAsync($"/api/v1/base-instalada/{invalido}/danfe", Ct)));

        // Sem base_instalada:read: 403 no envelope do middleware.
        await factory.GrantAsync("Operador", false, false, false, false, "base_instalada");
        var semPermissao = await ana.GetAsync($"/api/v1/base-instalada/{_comXml}/danfe", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, semPermissao.StatusCode);
        var detalhe = (await semPermissao.JsonAsync()).AssertError("BAD_REQUEST", "Você não possui permissão para executar esta ação neste módulo.")
            .GetProperty("details")[0];
        Assert.Equal(("OPERATIONAL_PERMISSION_DENIED", "base_instalada", "read"), (detalhe.GetProperty("code").GetString(),
            detalhe.GetProperty("moduleName").GetString(), detalhe.GetProperty("action").GetString()));
    }
}
