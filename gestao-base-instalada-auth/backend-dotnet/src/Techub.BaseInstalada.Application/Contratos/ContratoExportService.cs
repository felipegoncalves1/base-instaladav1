using Techub.BaseInstalada.Application.Exportacao;
using Techub.Core.Application.Export;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Contratos;

/// <summary>
/// GET /api/v1/contratos/export (ExportController.contratos do Node): a mesma listagem do <see cref="ContratoService"/>
/// (mesmos filtros e escopo por projeto), em "contratos-AAAA-MM-DD.xlsx", aba "Contratos". Datas no horário local.
/// </summary>
public sealed class ContratoExportService(ContratoService contratos, SpreadsheetExporter exporter)
{
    public const string FileBaseName = "contratos";
    public const string SheetName = "Contratos";

    /// <summary>Colunas e rótulos do Node (CONTRATO_COLUMNS); o tipo usa os rótulos de "cadastro" (desconhecido = legível).</summary>
    public static readonly IReadOnlyList<ExportColumn<ContratoListItemDto>> Columns =
    [
        new("Número do contrato", r => r.NumeroContrato, Width: 22),
        new("Tipo", r => ExportLabels.Label(ExportLabels.Cadastro, r.Tipo)),
        new("Projeto", r => string.Join(" - ", new[] { r.ProjetoCodigo, r.ProjetoNome }.Where(v => !string.IsNullOrEmpty(v))), Width: 36),
        new("Descrição", r => r.Descricao, Width: 36),
        new("Início", r => r.DataInicio, ExportCellKind.Date),
        new("Fim", r => r.DataFim, ExportCellKind.Date),
        new("Situação", r => ExportLabels.Label(ExportLabels.Contrato, r.Status)),
    ];

    /// <summary>Exporta com os filtros e a ordenação da tela (página e tamanho são do exportador).</summary>
    public Task<Result<ExportFile>> ExportAsync(ContratoListQuery filters, CancellationToken cancellationToken = default) =>
        exporter.ExportAsync(FileBaseName, SheetName, Columns,
            (page, pageSize, ct) => contratos.ListAsync(filters with { Page = page, PageSize = pageSize }, ct), cancellationToken);
}
