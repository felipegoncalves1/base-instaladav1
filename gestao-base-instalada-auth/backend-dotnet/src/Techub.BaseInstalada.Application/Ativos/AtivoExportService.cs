using Techub.BaseInstalada.Application.Exportacao;
using Techub.Core.Application.Export;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Ativos;

/// <summary>
/// GET /api/v1/ativos/export (ExportController.ativos do Node): a mesma listagem do <see cref="AtivoService"/>, com os mesmos
/// filtros e ordenação, em "ativos-AAAA-MM-DD.xlsx", aba "Ativos". "Cadastrado em" com data e hora no horário de São Paulo
/// (o horário local gravado no banco, como o <c>toExcelLocal</c> do Node).
/// </summary>
public sealed class AtivoExportService(AtivoService ativos, SpreadsheetExporter exporter)
{
    public const string FileBaseName = "ativos";
    public const string SheetName = "Ativos";

    /// <summary>Colunas e rótulos do Node (ATIVO_COLUMNS).</summary>
    public static readonly IReadOnlyList<ExportColumn<AtivoListItemDto>> Columns =
    [
        new("Descrição", r => r.Descricao, Width: 40),
        new("Modelo", r => r.ModeloNome),
        new("Fabricante", r => r.FabricanteNome),
        new("Tipo de ativo", r => r.TipoAtivoNome),
        new("Tecnologia", r => r.TecnologiaNome),
        new("Número de série", r => r.NumeroSerie),
        new("Número de série lógico", r => r.NumeroSerieLogico),
        new("Patrimônio", r => r.Patrimonio),
        new("Código de terceiros", r => r.CodigoTerceiros),
        new("Situação", r => ExportLabels.Label(ExportLabels.Ativo, r.Status)),
        new("Cadastrado em", r => r.CreatedAt, ExportCellKind.DateTime),
    ];

    /// <summary>Exporta com os filtros e a ordenação da tela (página e tamanho são do exportador).</summary>
    public Task<Result<ExportFile>> ExportAsync(AtivoListQuery filters, CancellationToken cancellationToken = default) =>
        exporter.ExportAsync(FileBaseName, SheetName, Columns,
            (page, pageSize, ct) => ativos.ListAsync(filters with { Page = page, PageSize = pageSize }, ct), cancellationToken);
}
