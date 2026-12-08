using Techub.BaseInstalada.Application.Exportacao;
using Techub.Core.Application.Export;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Projetos;

/// <summary>
/// GET /api/v1/projetos/export: a mesma listagem do <see cref="ProjetoService"/> (filtros, ordenação e abrangência da PRJ-05), em
/// "projetos-AAAA-MM-DD.xlsx", aba "Projetos". Datas no horário local (São Paulo), como gravadas.
/// </summary>
public sealed class ProjetoExportService(ProjetoService projetos, SpreadsheetExporter exporter)
{
    public const string FileBaseName = "projetos";
    public const string SheetName = "Projetos";

    /// <summary>As colunas da lista da PRJ-05: código, nome, Segmento, Data de Início, Data de Fim, situação e origem.</summary>
    public static readonly IReadOnlyList<ExportColumn<ProjetoListItemDto>> Columns =
    [
        new("Código do Projeto", r => r.CodigoProjeto),
        new("Nome do Projeto", r => r.NomeProjeto, Width: 40),
        new("Segmento", r => r.Segmento),
        new("Data de Início", r => r.DataInicio, ExportCellKind.Date),
        new("Data de Fim", r => r.DataFim, ExportCellKind.Date),
        new("Situação", r => ExportLabels.Label(ExportLabels.Projeto, r.Status)),
        new("Origem", r => ExportLabels.Label(ExportLabels.ProjetoOrigem, r.Origem)),
    ];

    /// <summary>Exporta com os filtros e a ordenação da tela (página e tamanho são do exportador).</summary>
    public Task<Result<ExportFile>> ExportAsync(ProjetoListQuery filters, CancellationToken cancellationToken = default) =>
        exporter.ExportAsync(FileBaseName, SheetName, Columns,
            (page, pageSize, ct) => projetos.ListAsync(filters with { Page = page, PageSize = pageSize }, ct), cancellationToken);
}
