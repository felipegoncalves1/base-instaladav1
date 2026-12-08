using System.Text.Json;
using Microsoft.Extensions.Logging;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.Core.Application.Import;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Ativos.Importacao;

/// <summary>
/// Importação de ativos por planilha com prévia classificada (ImportAtivosService do Node). A prévia não grava; a gravação
/// reclassifica no servidor e aplica só as linhas válidas (NOVA e SUBSTITUICAO) pelo MESMO <see cref="AtivoService"/> do
/// cadastro (regras, unicidade, trilha e eventos), linha a linha: a falha de uma linha não impede as outras. Célula vazia
/// mantém o valor atual. Trilha <c>importacao_ativos</c> no fim.
/// </summary>
public sealed class ImportAtivosService(
    IAtivoRepository repository,
    AtivoService ativos,
    ISpreadsheetReader xlsxReader,
    AuditService audit,
    ILogger<ImportAtivosService> logger)
{
    /// <summary>POST /api/v1/ativos/importar/previa: lê, classifica e conta (nada é gravado).</summary>
    public async Task<Result<ImportPrevia>> PreviaAsync(byte[] content, string fileName, CancellationToken cancellationToken = default)
    {
        SpreadsheetTable? table;
        try
        {
            table = fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) ? CsvSheetReader.Read(content) : xlsxReader.ReadFirstSheet(content);
        }
        catch (SpreadsheetReadException)
        {
            return Error.Validation(ImportAtivosMessages.ArquivoIlegivel);
        }
        if (table is null) return Error.Validation(ImportAtivosMessages.PlanilhaVazia);

        var (headers, rows) = ImportAtivosClassifier.ReadRows(table);
        if (rows.Count == 0) return Error.Validation(ImportAtivosMessages.SemLinhas);
        if (rows.Count > ImportAtivosLimits.MaxRows) return Error.Validation(ImportAtivosMessages.MuitasLinhas(rows.Count));
        var (headerMap, headerError) = ImportAtivosClassifier.MapHeaders(headers);
        if (headerError is not null) return Error.Validation(headerError);

        var modelos = await repository.ListModelosForImportAsync(cancellationToken);
        var existentes = await LoadAtivosAsync(rows, headerMap!, cancellationToken);
        var linhas = ImportAtivosClassifier.Classify(rows, headerMap!, modelos, existentes);
        return new ImportPrevia(fileName, linhas.Count, ImportAtivosClassifier.Count(linhas), linhas);
    }

    /// <summary>POST /api/v1/ativos/importar: reclassifica e grava só as válidas; justificativa obrigatória se houver substituição.</summary>
    public async Task<Result<ImportResultado>> ImportarAsync(byte[] content, string fileName, string? justificativa,
        CancellationToken cancellationToken = default)
    {
        var previa = await PreviaAsync(content, fileName, cancellationToken);
        if (previa.IsFailure) return previa.Error;
        if (previa.Value.Contagem.Substituicao > 0 && string.IsNullOrWhiteSpace(justificativa))
            return Error.Validation(ImportAtivosMessages.JustificativaObrigatoria);

        // A gravação usa exatamente o modelo resolvido na prévia (linha.ModeloId), como o Node corrigido.
        int criados = 0, atualizados = 0, ignorados = 0;
        var falhas = new List<ImportFalha>();
        foreach (var linha in previa.Value.Linhas)
        {
            try
            {
                Result result;
                if (linha.Classificacao == ImportClassificacao.Nova)
                {
                    var d = linha.Dados;
                    result = await ativos.CreateAsync(new CreateAtivoInput
                    {
                        Descricao = d.Descricao,
                        ModeloId = IdElement(linha.ModeloId),
                        NumeroSerie = OrNull(d.NumeroSerie),
                        NumeroSerieLogico = OrNull(d.NumeroSerieLogico),
                        Patrimonio = OrNull(d.Patrimonio),
                        CodigoTerceiros = OrNull(d.CodigoTerceiros),
                        Status = ImportAtivosClassifier.StatusDe(d.Status) ?? Domain.Ativos.AtivoStatus.Ativo,
                    }, cancellationToken);
                    if (result.IsSuccess) criados++;
                }
                else if (linha.Classificacao == ImportClassificacao.Substituicao && linha.AtivoId is { } ativoId)
                {
                    result = await ativos.UpdateAsync(ativoId, UpdateFor(linha), cancellationToken);
                    if (result.IsSuccess) atualizados++;
                }
                else
                {
                    ignorados++;
                    continue;
                }
                // Erro de regra (status < 500) mantém a mensagem; erro técnico não vaza texto.
                if (result.IsFailure)
                    falhas.Add(new ImportFalha(linha.Linha, result.Error!.Status < 500 ? result.Error.Message : ImportAtivosMessages.FalhaGravacao));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Falha ao gravar a linha {Linha} da importação de ativos.", linha.Linha);
                repository.DiscardChanges();
                falhas.Add(new ImportFalha(linha.Linha, ImportAtivosMessages.FalhaGravacao));
            }
        }

        var resultado = new ImportResultado(criados, atualizados, ignorados, falhas);
        // { arquivo, ...result, falhas: <quantidade>, justificativa } — a chave falhas fica na posição do spread.
        await audit.LogAsync("importacao_ativos", "ativos",
            falhas.Count > 0 && criados == 0 && atualizados == 0 ? AuditResult.Error : AuditResult.Success, null,
            newValues: new AuditValues
            {
                ["arquivo"] = fileName,
                ["criados"] = criados,
                ["atualizados"] = atualizados,
                ["ignorados"] = ignorados,
                ["falhas"] = falhas.Count,
                ["justificativa"] = string.IsNullOrWhiteSpace(justificativa) ? null : justificativa.Trim(),
            }, cancellationToken: cancellationToken);
        return resultado;
    }

    /// <summary>Só os campos que mudam (modelo pelo id; situação pelo código), com o texto da planilha.</summary>
    private static UpdateAtivoInput UpdateFor(ImportLinha linha)
    {
        var input = new UpdateAtivoInput();
        foreach (var m in linha.Mudancas)
        {
            input = m.Campo switch
            {
                "modelo" => input with { ModeloId = new Optional<JsonElement?>(IdElement(linha.ModeloId)) },
                "status" => input with { Status = ImportAtivosClassifier.StatusDe(linha.Dados.Status) },
                "descricao" => input with { Descricao = linha.Dados.Descricao },
                "numero_serie" => input with { NumeroSerie = linha.Dados.NumeroSerie },
                "numero_serie_logico" => input with { NumeroSerieLogico = linha.Dados.NumeroSerieLogico },
                "patrimonio" => input with { Patrimonio = linha.Dados.Patrimonio },
                "codigo_terceiros" => input with { CodigoTerceiros = linha.Dados.CodigoTerceiros },
                _ => input,
            };
        }
        return input;
    }

    /// <summary>Ativos da BU que as séries, patrimônios ou códigos da planilha podem identificar.</summary>
    private Task<IReadOnlyList<ImportAtivoExistente>> LoadAtivosAsync(IReadOnlyList<ImportRow> rows, IReadOnlyDictionary<string, string> headerMap,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<string> Valores(string field) =>
            rows.Select(r => ImportAtivosClassifier.Get(r, headerMap, field)).Where(v => v.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        var series = Valores("numero_serie");
        var patrimonios = Valores("patrimonio");
        var codigos = Valores("codigo_terceiros");
        return series.Count == 0 && patrimonios.Count == 0 && codigos.Count == 0
            ? Task.FromResult<IReadOnlyList<ImportAtivoExistente>>([])
            : repository.FindForImportAsync(series, patrimonios, codigos, cancellationToken);
    }

    /// <summary>O id como valor JSON (<c>Number(undefined)</c> = NaN vira JSON null, que não casa com nenhum modelo).</summary>
    private static JsonElement IdElement(int? id) => id is { } value ? JsonSerializer.SerializeToElement(value) : JsonSerializer.SerializeToElement<object?>(null);

    private static string? OrNull(string value) => value.Length == 0 ? null : value;
}
