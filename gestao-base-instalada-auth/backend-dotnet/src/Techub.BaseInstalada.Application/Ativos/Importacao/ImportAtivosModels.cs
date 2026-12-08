using System.Text.Json.Serialization;

namespace Techub.BaseInstalada.Application.Ativos.Importacao;

/// <summary>Limites da importação (IMPORT_MAX_ROWS/IMPORT_MAX_BYTES do Node).</summary>
public static class ImportAtivosLimits
{
    public const int MaxRows = 5000;
    public const int MaxBytes = 5 * 1024 * 1024;
}

/// <summary>Mensagens do ImportAtivosService/ImportAtivosController do Node.</summary>
public static class ImportAtivosMessages
{
    public const string ArquivoIlegivel = "Não foi possível ler o arquivo. Envie uma planilha .xlsx ou .csv válida.";
    public const string PlanilhaVazia = "A planilha está vazia.";
    public const string SemLinhas = "A planilha não tem linhas preenchidas abaixo do cabeçalho.";
    public const string JustificativaObrigatoria = "Informe a justificativa das substituições.";
    public const string EscolhaArquivo = "Escolha a planilha para importar.";
    public const string TipoInvalido = "Envie uma planilha .xlsx ou .csv.";
    public const string FalhaGravacao = "Falha ao gravar a linha.";
    public const string DescricaoObrigatoria = "Descrição é obrigatória.";
    public const string ModeloObrigatorio = "Modelo é obrigatório.";
    public const string IdentificacaoObrigatoria = "Informe número de série, patrimônio ou código de terceiros para identificar o ativo.";
    public const string AtivosDiferentes = "Número de série, patrimônio e código de terceiros pertencem a ativos diferentes já cadastrados.";

    public static string MuitasLinhas(int linhas) => $"A planilha tem {linhas} linhas; o limite é {ImportAtivosLimits.MaxRows}. Divida o arquivo.";

    public static string ArquivoGrande => $"Arquivo grande demais: o limite é {ImportAtivosLimits.MaxBytes / (1024 * 1024)} MB.";

    public static string ColunasAusentes(IEnumerable<string> rotulos) =>
        $"Colunas obrigatórias ausentes: {string.Join(", ", rotulos)}. Use o modelo da planilha.";
}

/// <summary>Classificação de cada linha da prévia.</summary>
public static class ImportClassificacao
{
    public const string Nova = "NOVA";
    public const string SemAlteracao = "SEM_ALTERACAO";
    public const string Substituicao = "SUBSTITUICAO";
    public const string Inconsistente = "INCONSISTENTE";
}

/// <summary>Valores da linha nos campos do cadastro (texto aparado; coluna ausente = "").</summary>
public sealed record ImportDados(string Descricao, string Modelo, string NumeroSerie, string NumeroSerieLogico, string Patrimonio,
    string CodigoTerceiros, string Status)
{
    public string Get(string campo) => campo switch
    {
        "descricao" => Descricao,
        "modelo" => Modelo,
        "numero_serie" => NumeroSerie,
        "numero_serie_logico" => NumeroSerieLogico,
        "patrimonio" => Patrimonio,
        "codigo_terceiros" => CodigoTerceiros,
        "status" => Status,
        _ => string.Empty,
    };
}

/// <summary>Campo que muda numa substituição: <c>{ campo, de, para }</c>.</summary>
public sealed record ImportMudanca(string Campo, string? De, string? Para);

/// <summary>
/// Linha da prévia, nas chaves e na ordem do objeto do Node: <c>{ linha, identificacao, dados, modeloId, classificacao,
/// ativoId, mudancas, motivos }</c>. <c>modeloId</c> é o modelo resolvido na prévia (nulo se não achado); a gravação usa
/// exatamente este.
/// </summary>
public sealed record ImportLinha(
    int Linha,
    string Identificacao,
    ImportDados Dados,
    [property: JsonPropertyName("modeloId")] int? ModeloId,
    string Classificacao,
    [property: JsonPropertyName("ativoId")] int? AtivoId,
    IReadOnlyList<ImportMudanca> Mudancas,
    IReadOnlyList<string> Motivos);

/// <summary>Contagem por classificação (as chaves em maiúsculas, como no Node).</summary>
public sealed record ImportContagem(
    [property: JsonPropertyName("NOVA")] int Nova,
    [property: JsonPropertyName("SEM_ALTERACAO")] int SemAlteracao,
    [property: JsonPropertyName("SUBSTITUICAO")] int Substituicao,
    [property: JsonPropertyName("INCONSISTENTE")] int Inconsistente);

/// <summary>Prévia da importação: <c>{ arquivo, total, contagem, linhas }</c>.</summary>
public sealed record ImportPrevia(string Arquivo, int Total, ImportContagem Contagem, IReadOnlyList<ImportLinha> Linhas);

/// <summary>Linha que falhou ao gravar: <c>{ linha, motivo }</c>.</summary>
public sealed record ImportFalha(int Linha, string Motivo);

/// <summary>Resultado da gravação: <c>{ criados, atualizados, ignorados, falhas }</c>.</summary>
public sealed record ImportResultado(int Criados, int Atualizados, int Ignorados, IReadOnlyList<ImportFalha> Falhas);

/// <summary>Modelo da BU (não excluído) para casar pelo nome ou código de terceiros.</summary>
public sealed record ImportModelo(int Id, string Nome, string? CodigoTerceiros, string Status);

/// <summary>Ativo já cadastrado que a planilha pode identificar (série, patrimônio ou código de terceiros).</summary>
public sealed record ImportAtivoExistente(int Id, string Descricao, int? ModeloId, string? NumeroSerie, string? NumeroSerieLogico,
    string? Patrimonio, string? CodigoTerceiros, string Status);

/// <summary>Uma linha lida da planilha: número e valores por título de coluna (título repetido: vale a última coluna).</summary>
public sealed record ImportRow(int Linha, IReadOnlyDictionary<string, string> Values);
