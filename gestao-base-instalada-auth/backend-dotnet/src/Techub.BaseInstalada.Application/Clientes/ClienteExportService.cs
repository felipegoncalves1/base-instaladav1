using Techub.BaseInstalada.Application.Exportacao;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.Core.Application.Export;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Clientes;

/// <summary>
/// GET /api/v1/clientes/export (ExportController.clientes do Node): a mesma listagem do <see cref="ClienteService"/>, com
/// os mesmos filtros, lida página a página pelo <see cref="SpreadsheetExporter"/> e gravada em "clientes-AAAA-MM-DD.xlsx",
/// aba "Clientes". Bloco B06 (CLI-01/CLI-03): as colunas da lista de Clientes, com o endereço em campos.
/// </summary>
public sealed class ClienteExportService(ClienteService clientes, SpreadsheetExporter exporter)
{
    public const string FileBaseName = "clientes";
    public const string SheetName = "Clientes";

    /// <summary>Colunas da lista de Clientes (CLI-03) e o endereço em campos (CLI-01).</summary>
    public static readonly IReadOnlyList<ExportColumn<ClienteListItemDto>> Columns =
    [
        new("Razão Social", r => r.RazaoSocial, Width: 40),
        new("Nome Fantasia", r => r.NomeFantasia),
        new("CNPJ", r => ExportLabels.CnpjText(r.Cnpj), Width: 20),
        new("Código de Terceiros", r => r.CodigoTerceiros),
        new("Endereço", r => Logradouro(r), Width: 40),
        new("Bairro", r => r.Bairro),
        new("Cidade", r => r.Cidade),
        new("UF", r => r.Uf),
        new("CEP", r => r.Cep),
        new("Situação", r => ExportLabels.Label(ExportLabels.Cadastro, r.Status)),
        new("Origem", r => ClienteOrigem.Label(r.Origem)),
    ];

    /// <summary>Exporta com os filtros e a ordenação da tela (página e tamanho são do exportador).</summary>
    public Task<Result<ExportFile>> ExportAsync(ClienteListQuery filters, CancellationToken cancellationToken = default) =>
        exporter.ExportAsync(FileBaseName, SheetName, Columns,
            (page, pageSize, ct) => clientes.ListAsync(filters with { Page = page, PageSize = pageSize }, ct), cancellationToken);

    /// <summary>"Rua das Flores, 100 - Sala 2" (o cliente anterior à CLI-01, só o endereço numa linha só).</summary>
    public static string Logradouro(ClienteListItemDto r) =>
        r.Numero is null ? r.Endereco : $"{r.Endereco}, {r.Numero}{(string.IsNullOrEmpty(r.Complemento) ? string.Empty : $" - {r.Complemento}")}";
}
