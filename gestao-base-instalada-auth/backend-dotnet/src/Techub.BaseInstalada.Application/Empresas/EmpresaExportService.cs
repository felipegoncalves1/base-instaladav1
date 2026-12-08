using Techub.BaseInstalada.Application.Exportacao;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Export;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Empresas;

/// <summary>
/// GET /api/v1/empresas/export (EMP-04): a mesma lista do <see cref="EmpresaService"/>, com os mesmos filtros e a mesma ordenação, em
/// "empresas-AAAA-MM-DD.xlsx", aba "Empresas".
/// </summary>
public sealed class EmpresaExportService(EmpresaService empresas, SpreadsheetExporter exporter)
{
    public const string FileBaseName = "empresas";
    public const string SheetName = "Empresas";

    public static readonly IReadOnlyList<ExportColumn<EmpresaListItemDto>> Columns =
    [
        new("Código da Empresa", r => r.Code),
        new("Nome da Empresa", r => r.Name, Width: 40),
        new("Razão Social", r => r.RazaoSocial, Width: 40),
        new("CNPJ", r => ExportLabels.CnpjText(r.Cnpj)),
        new("Início da vigência", r => r.DataInicioVigencia, ExportCellKind.Date),
        new("Fim da vigência", r => r.DataFimVigencia, ExportCellKind.Date),
        new("Situação", r => EmpresaStatus.Label(r.Status)),
    ];

    public async Task<Result<ExportFile>> ExportAsync(EmpresaListQuery filters, CancellationToken cancellationToken = default)
    {
        // Filtro inválido (situação fora da lista) responde como a lista.
        var first = await empresas.ListAsync(filters with { Page = 1, PageSize = 1 }, cancellationToken);
        if (first.IsFailure) return first.Error;
        return await exporter.ExportAsync(FileBaseName, SheetName, Columns,
            async (page, pageSize, ct) => (await empresas.ListAsync(filters with { Page = page, PageSize = pageSize }, ct)).Value, cancellationToken);
    }
}
