using System.Globalization;
using Techub.BaseInstalada.Application.Exportacao;
using Techub.Core.Application.Export;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Ciclos;

/// <summary>
/// GET /api/v1/base-instalada/export (ExportController.ciclos do Node): a listagem de ciclos com os filtros das telas Visão geral
/// e Projeto, em "base-instalada-AAAA-MM-DD.xlsx", aba "Base instalada" (até 10.000 linhas). Datas no horário de São Paulo
/// (o horário local gravado no banco, como o <c>toExcelLocal</c> do Node); nome do arquivo com o dia de São Paulo
/// (<c>exportFileName</c>/<c>todaySaoPaulo</c>). Fabricante, Modelo, NF de envio, Parcelas e Valor da parcela vêm da própria
/// linha da listagem (o Node passou a selecioná-los no <c>listCiclos</c> em 29/11).
/// </summary>
public sealed class CicloExportService(CicloQueryService ciclos, SpreadsheetExporter exporter)
{
    public const string FileBaseName = "base-instalada";
    public const string SheetName = "Base instalada";

    /// <summary>Colunas, rótulos, formatos e larguras do Node (CICLO_COLUMNS).</summary>
    public static readonly IReadOnlyList<ExportColumn<CicloListItemDto>> Columns =
    [
        new("Ciclo", r => r.CicloCodigo, Width: 18),
        new("Status", r => ExportLabels.Label(ExportLabels.Ciclo, r.Status)),
        new("Situação", r => ExportLabels.Label(ExportLabels.Situacao, r.Situacao)),
        new("Ativo", r => r.AtivoDescricao, Width: 40),
        new("Fabricante", r => r.FabricanteNome),
        new("Modelo", r => r.ModeloNome),
        new("Número de série", r => r.NumeroSerie),
        new("Patrimônio", r => r.Patrimonio),
        new("Cliente", r => r.ClienteRazaoSocial, Width: 36),
        new("Código de Terceiros", r => r.ClienteCodigoTerceiros),
        new("Projeto", r => JoinFilled(" - ", r.CodigoProjeto, r.ProjetoNome), Width: 36),
        new("Contrato", r => r.NumeroContrato),
        new("Loja (Nome Fantasia)", r => r.ClienteNomeFantasia),
        new("Cidade/UF", r => JoinFilled("/", r.ClienteCidade, r.ClienteUf)),
        new("Início do ciclo", r => r.DataInicio, ExportCellKind.Date),
        new("Fim do ciclo", r => r.DataFim, ExportCellKind.Date),
        new("Status operacional", r => ExportLabels.Label(ExportLabels.StatusOperacional, r.StatusOperacional)),
        new("Monitoramento", r => ExportLabels.Label(ExportLabels.SimNao, r.Monitoramento)),
        new("NF de envio", r => r.NfSaida),
        new("Parcelas", r => r.ParcelaTotal is { } total
            ? $"{(r.ParcelaAtual ?? 0).ToString(CultureInfo.InvariantCulture)}/{total.ToString(CultureInfo.InvariantCulture)}"
            : string.Empty),
        new("Valor da parcela", r => r.ValorAmortizacao, ExportCellKind.Money),
        new("ID Pricing", r => r.IdPricing),
    ];

    /// <summary>Exporta com os filtros e a ordenação da tela (página e tamanho são do exportador).</summary>
    public Task<Result<ExportFile>> ExportAsync(CicloListQuery filters, CancellationToken cancellationToken = default) =>
        exporter.ExportAsync(FileBaseName, SheetName, Columns,
            (page, pageSize, ct) => ciclos.ListAsync(filters with { Page = page, PageSize = pageSize }, ct), cancellationToken);

    /// <summary><c>[a, b].filter(Boolean).join(sep)</c>.</summary>
    private static string JoinFilled(string separator, params string?[] parts) =>
        string.Join(separator, parts.Where(p => !string.IsNullOrEmpty(p)));
}
