using Techub.Core.Api.Pdf;
using Techub.Core.Api.Storage;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>Gerador mínimo de PDF (Core.Api) e armazenamento local de arquivos (Core.Api) usados pela etapa 7.</summary>
public sealed class PdfPageTests
{
    [Fact]
    public void Larguras_das_fontes_padrao_sao_as_do_AFM_do_pdfkit()
    {
        // Conferido no Node: doc.font('Helvetica').fontSize(1000).widthOfString('A') = 667; Bold 'A' = 722; 'ç' = 500/556; '—' = 1000.
        Assert.Equal(667, StandardFonts.Measure("A", PdfFont.Helvetica, 1000));
        Assert.Equal(722, StandardFonts.Measure("A", PdfFont.HelveticaBold, 1000));
        Assert.Equal((500, 556), (StandardFonts.Measure("ç", PdfFont.Helvetica, 1000), StandardFonts.Measure("ç", PdfFont.HelveticaBold, 1000)));
        Assert.Equal(1000, StandardFonts.Measure("—", PdfFont.Helvetica, 1000));
        Assert.Equal(((byte)0x97, (byte)0xE7, (byte)0xBA, (byte?)null), (StandardFonts.WinAnsi('—')!.Value, StandardFonts.WinAnsi('ç')!.Value,
            StandardFonts.WinAnsi('º')!.Value, StandardFonts.WinAnsi('Ω')));
    }

    [Fact]
    public void Quebra_por_palavras_e_por_caractere_na_largura()
    {
        var lines = PdfPage.Wrap("Documento Auxiliar da Nota Fiscal", PdfFont.Helvetica, 10, 80);
        Assert.Equal(["Documento ", "Auxiliar da Nota ", "Fiscal"], lines.Select(l => l.Line));
        Assert.All(lines, l => Assert.True(StandardFonts.Measure(l.Line.TrimEnd(), PdfFont.Helvetica, 10) <= 80));
        var longa = PdfPage.Wrap(new string('W', 30), PdfFont.Helvetica, 10, 50); // W = 9,44 pt: 5 por linha
        Assert.Equal([5, 5, 5, 5, 5, 5], longa.Select(l => l.Line.Length));
        Assert.Equal(["a", "b"], PdfPage.Wrap("a\nb", PdfFont.Helvetica, 10, 500).Select(l => l.Line));
    }

    [Fact]
    public void Pdf_tem_estrutura_valida_texto_WinAnsi_e_alinhamentos()
    {
        var page = new PdfPage();
        page.FillRect(20, 20, 100, 60, "#f5f5f5");
        page.StrokeRect(20, 20, 100, 60, "#aaa", 0.5);
        page.Line(20, 100, 575.28, 100, "#cccccc", 0.5);
        page.Text("Nº — ação Ω", 22, 22, PdfFont.Helvetica, 8, "#111111");
        page.Text("DANFE", 20, 40, PdfFont.HelveticaBold, 9, "#333333", 100, PdfTextAlign.Center);
        page.Text("1.234,50 ", 20, 60, PdfFont.Helvetica, 8, "#111111", 100, PdfTextAlign.Right);
        page.Text("", 20, 70, PdfFont.Helvetica, 8, "#111111");
        var content = PdfInspector.ContentOf(page.ToPdf());

        Assert.Contains("0.9608 0.9608 0.9608 rg 20 761.89 100 60 re f", content);   // y invertido: 841,89 − 20 − 60
        Assert.Contains("0.6667 0.6667 0.6667 RG 0.5 w 20 761.89 100 60 re S", content);
        Assert.Contains("0.8 0.8 0.8 RG 0.5 w 20 741.89 m 575.28 741.89 l S", content);
        // Linha de base = topo + ascendente (718/1000 do corpo); "Ω" fora do WinAnsi vira "?".
        Assert.Contains($"BT /F1 8 Tf 1 0 0 1 22 814.146 Tm <4EBA20972061E7E36F203F> Tj ET", content);
        var largura = StandardFonts.Measure("DANFE", PdfFont.HelveticaBold, 9);
        Assert.Contains($"1 0 0 1 {Math.Round(20 + 50 - largura / 2, 4).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)} ", content);
        var direita = StandardFonts.Measure("1.234,50", PdfFont.Helvetica, 8); // alinhado à direita sem o espaço final
        Assert.Contains($"1 0 0 1 {Math.Round(120 - direita, 4).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)} ", content);
        Assert.Equal(3, content.Split("Tj").Length - 1); // o texto vazio não gera operador
    }

    [Fact]
    public async Task Armazenamento_local_grava_com_caminho_relativo_e_nao_sai_da_pasta()
    {
        var root = Path.Combine(Path.GetTempPath(), $"bi-storage-{Guid.NewGuid():N}");
        try
        {
            var storage = new LocalFileStorage(root);
            var stored = await storage.SaveAsync("ciclo/12", "a.pdf", [1, 2, 3], TestContext.Current.CancellationToken);
            Assert.Equal(("ciclo/12/a.pdf", "a.pdf", 3L), (stored.StoragePath, stored.FileName, stored.SizeBytes));
            Assert.Equal("039058c6f2c0cb492c533b0a4d14ef77cc0f78abccced5287d84a1a2011cfb81", stored.Checksum); // SHA-256 de 01 02 03
            using (var stream = storage.OpenRead("ciclo/12/a.pdf")) Assert.Equal(3, stream!.Length);
            Assert.Null(storage.OpenRead("ciclo/12/nada.pdf"));
            Assert.Throws<ArgumentException>(() => storage.OpenRead("../fora.txt"));
            await storage.DeleteAsync("ciclo/12/a.pdf", TestContext.Current.CancellationToken);
            await storage.DeleteAsync("ciclo/12/a.pdf", TestContext.Current.CancellationToken); // já apagado: sem erro
            Assert.False(File.Exists(Path.Combine(root, "ciclo", "12", "a.pdf")));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
