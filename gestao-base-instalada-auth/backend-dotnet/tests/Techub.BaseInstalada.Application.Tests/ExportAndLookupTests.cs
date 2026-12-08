using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Application.Exportacao;
using Techub.BaseInstalada.Application.Lookups;
using Techub.Core.Application.Export;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>Planilha guardada em memória (o conteúdo de verdade é testado na Api, com ClosedXML).</summary>
internal sealed class CapturingSpreadsheetWriter : ISpreadsheetWriter
{
    public string? SheetName { get; private set; }
    public List<string> Headers { get; } = [];
    public List<object?[]> Rows { get; } = [];

    public byte[] Write<T>(string sheetName, IReadOnlyList<ExportColumn<T>> columns, IEnumerable<T> rows)
    {
        SheetName = sheetName;
        Headers.AddRange(columns.Select(c => c.Header));
        Rows.AddRange(rows.Select(r => columns.Select(c => c.Value(r)).ToArray()));
        return [1, 2, 3];
    }
}

/// <summary>Exportação (ExportService/ExportController do Node) e parâmetros dos lookups (LookupController do Node).</summary>
public sealed class ExportAndLookupTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Func<int, int, CancellationToken, Task<PagedResult<int>>> Pages(int total, List<(int Page, int Size)>? calls = null, int? stopAfter = null) =>
        (page, size, _) =>
        {
            calls?.Add((page, size));
            var available = stopAfter is { } s ? Math.Min(total, s) : total;
            var data = Enumerable.Range((page - 1) * size, size).Where(i => i < available).ToList();
            return Task.FromResult(new PagedResult<int>(data, total, page, size));
        };

    [Fact]
    public async Task Coleta_todas_as_paginas_de_100()
    {
        var calls = new List<(int, int)>();

        var rows = await SpreadsheetExporter.CollectAllAsync(Pages(250, calls), cancellationToken: Ct);

        Assert.Equal(250, rows.Value.Count);
        Assert.Equal([(1, 100), (2, 100), (3, 100)], calls);
    }

    [Fact]
    public async Task Para_quando_a_pagina_vem_vazia()
    {
        var rows = await SpreadsheetExporter.CollectAllAsync(Pages(250, stopAfter: 120), cancellationToken: Ct);

        Assert.Equal(120, rows.Value.Count);
    }

    [Theory]
    [InlineData(10_001, "A exportação tem 10.001 linhas; o limite é 10.000. Refine os filtros e exporte de novo.")]
    [InlineData(1_234_567, "A exportação tem 1.234.567 linhas; o limite é 10.000. Refine os filtros e exporte de novo.")]
    public async Task Acima_de_10_mil_linhas_recusa_com_a_mensagem_do_Node(int total, string message)
    {
        var calls = new List<(int, int)>();

        var rows = await SpreadsheetExporter.CollectAllAsync(Pages(total, calls), cancellationToken: Ct);

        Assert.Equal((400, "EXPORT_TOO_LARGE", message), (rows.Error!.Status, rows.Error.Code, rows.Error.Message));
        Assert.Empty(rows.Error.DetailsOrEmpty);
        Assert.Single(calls); // só a primeira página
    }

    [Fact]
    public async Task Exatamente_10_mil_linhas_exporta()
    {
        var rows = await SpreadsheetExporter.CollectAllAsync(Pages(10_000), cancellationToken: Ct);

        Assert.Equal(10_000, rows.Value.Count);
    }

    [Fact]
    public void Nome_do_arquivo_com_a_data_local() =>
        Assert.Equal("clientes-2026-11-26.xlsx", SpreadsheetExporter.FileName("clientes", new DateTime(2026, 11, 26, 23, 59, 0)));

    [Fact]
    public async Task Exportacao_de_clientes_usa_a_listagem_com_os_filtros_e_as_colunas_da_lista()
    {
        var fixture = new ClienteFixture();
        fixture.AddCliente(cnpj: "12abc34501de35");
        var inativo = fixture.AddCliente(endereco: "Rua Z", codigo: "000002/01");
        inativo.Status = "INATIVO";
        inativo.Complemento = "Sala 2";
        var legado = fixture.AddClienteLegado(cnpj: "11444777000161", endereco: "Av. Brasil, 10 - Campinas");
        var writer = new CapturingSpreadsheetWriter();
        var service = new ClienteExportService(fixture.Service, new SpreadsheetExporter(writer, fixture.Clock));

        var file = (await service.ExportAsync(new ClienteListQuery(Search: "x", Status: "", Sort: "cnpj"), Ct)).Value;

        Assert.Equal(("clientes-2026-11-26.xlsx", SpreadsheetExporter.XlsxContentType), (file.FileName, file.ContentType));
        Assert.Equal("Clientes", writer.SheetName);
        Assert.Equal(["Razão Social", "Nome Fantasia", "CNPJ", "Código de Terceiros", "Endereço", "Bairro", "Cidade", "UF", "CEP", "Situação", "Origem"],
            writer.Headers);
        Assert.Equal(new object?[] { "Cliente Teste", "Fantasia", "12.ABC.345/01DE-35", "000001/01", "Rua A, 1", "Centro", "Campinas", "SP", "13010-000", "Ativo", "Interno" },
            writer.Rows[0]);
        Assert.Equal(("Rua Z, 1 - Sala 2", "Inativo"), (writer.Rows[1][4], writer.Rows[1][9]));
        Assert.Equal("Av. Brasil, 10 - Campinas", writer.Rows[2][4]); // endereço numa linha só (anterior à CLI-01)
        Assert.Equal(legado.Id, fixture.Repository.Clientes[2].Id);
        var filter = fixture.Repository.LastFilter!;
        Assert.Equal(("x", (string?)null, "cnpj", 100), (filter.Search, filter.Status, filter.Sort, filter.Limit));
    }

    [Fact]
    public void Larguras_das_colunas()
    {
        Assert.Equal(40, ClienteExportService.Columns[0].ResolvedWidth);
        Assert.Equal(17, ClienteExportService.Columns[1].ResolvedWidth); // "Nome Fantasia" (13) + 4
        Assert.Equal(12, new ExportColumn<int>("Ativo", _ => null).ResolvedWidth); // mínimo
        Assert.Equal(48, new ExportColumn<int>(new string('x', 60), _ => null).ResolvedWidth); // máximo
    }

    [Theory]
    [InlineData(ExportLabels.Ciclo, "EM_IMPLANTACAO", "Em implantação")]
    [InlineData(ExportLabels.Cadastro, "INATIVO", "Inativo")]
    [InlineData(ExportLabels.Cadastro, "EM_ANALISE_FINAL", "Em analise final")] // desconhecido: legível
    [InlineData(ExportLabels.SimNao, "NAO", "Não")]
    [InlineData(ExportLabels.Projeto, "", "")]
    [InlineData(ExportLabels.Projeto, null, "")]
    public void Rotulos_das_situacoes(string domain, string? code, string expected) =>
        Assert.Equal(expected, ExportLabels.Label(domain, code));

    [Theory]
    [InlineData("11222333000181", "11.222.333/0001-81")]
    [InlineData("12.abc.345/01de-35", "12.ABC.345/01DE-35")]
    [InlineData("123", "123")] // fora do formato: como veio
    [InlineData(null, "")]
    public void CNPJ_formatado(string? value, string expected) => Assert.Equal(expected, ExportLabels.CnpjText(value));

    [Fact]
    public void Celulas_pelo_formato_da_coluna()
    {
        var offset = TimeSpan.FromHours(-3);
        Assert.Null(ExportCells.Normalize("", ExportCellKind.Text, offset));
        Assert.Null(ExportCells.Normalize(null, ExportCellKind.Money, offset));
        Assert.Equal("true", ExportCells.Normalize(true, ExportCellKind.Text, offset));
        Assert.Equal("12", ExportCells.Normalize(12, ExportCellKind.Text, offset));
        Assert.Equal(1234.5d, ExportCells.Normalize(1234.50m, ExportCellKind.Money, offset));
        Assert.Equal(7d, ExportCells.Normalize(" 7 ", ExportCellKind.Integer, offset));
        Assert.Equal("abc", ExportCells.Normalize("abc", ExportCellKind.Money, offset));
        Assert.Equal(new DateTime(2026, 11, 26), ExportCells.Normalize(new DateTime(2026, 11, 26, 10, 30, 0), ExportCellKind.Date, offset));
        Assert.Equal(new DateTime(2026, 11, 26, 10, 30, 0), ExportCells.Normalize(new DateTime(2026, 11, 26, 10, 30, 0), ExportCellKind.DateTime, offset));
        Assert.Equal(new DateTime(2026, 11, 26), ExportCells.Normalize("2026-11-26T23:00:00.000Z", ExportCellKind.Date, offset));
        Assert.Equal(new DateTime(2026, 11, 26, 10, 30, 0), ExportCells.Normalize("2026-11-26T13:30:00.000Z", ExportCellKind.DateTime, offset));
        Assert.Equal("ontem", ExportCells.Normalize("ontem", ExportCellKind.Date, offset));
        Assert.Equal("""{"a":"ç"}""", ExportCells.Normalize(new Dictionary<string, string> { ["a"] = "ç" }, ExportCellKind.Text, offset));
        Assert.Equal("\"R$\" #,##0.00", ExportCells.NumberFormat(ExportCellKind.Money));
        Assert.Equal("dd/mm/yyyy hh:mm", ExportCells.NumberFormat(ExportCellKind.DateTime));
        Assert.Null(ExportCells.NumberFormat(ExportCellKind.Text));
    }

    [Theory]
    [InlineData(null, 20)]
    [InlineData("", 20)]
    [InlineData("abc", 20)]
    [InlineData("0", 20)]
    [InlineData("-5", 20)]
    [InlineData("5", 5)]
    [InlineData(" 7", 7)]
    [InlineData("12abc", 12)]
    [InlineData("007", 7)]
    [InlineData("0x10", 20)] // parseInt("0x10", 10) = 0
    [InlineData("1e3", 1)]
    [InlineData("100", 50)]
    [InlineData("99999999999", 50)]
    public void Tamanho_da_pagina_do_lookup(string? raw, int expected) => Assert.Equal(expected, LookupParams.ResolvePageSize(raw));

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData(" alfa ", "alfa")]
    public void Busca_do_lookup(string? raw, string? expected) => Assert.Equal(expected, LookupParams.ResolveSearch(raw));

    [Fact]
    public async Task Lookup_de_clientes_resolve_busca_e_tamanho()
    {
        var fixture = new ClienteFixture();
        fixture.AddCliente();

        var options = await fixture.Service.LookupAsync(" Cliente ", "500", Ct);

        Assert.Equal((" Cliente ".Trim(), 50), fixture.Repository.LastLookup!.Value);
        var option = Assert.Single(options);
        Assert.Equal("Cliente Teste", option.Label);
        Assert.Equal(new ClienteLookupMeta("Fantasia", "11222333000181", "000001/01"), option.Meta);
    }
}
