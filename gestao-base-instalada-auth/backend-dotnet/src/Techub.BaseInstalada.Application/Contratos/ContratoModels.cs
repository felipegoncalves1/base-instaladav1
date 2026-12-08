using System.Text.Json;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Contratos;

/// <summary>Mensagens do ContratosService do Node.</summary>
public static class ContratoMessages
{
    public const string NotFound = "Contrato não encontrado.";
    public const string Forbidden = "Acesso não autorizado a este contrato.";
    public const string ProjetoRequired = "Projeto é obrigatório.";
    public const string NumeroRequired = "Número do contrato é obrigatório.";
    public const string DuplicateNumero = "Número do contrato já cadastrado neste projeto.";

    /// <summary>Bloco B10 (ABI-12): o número do Contrato vai até 50 caracteres (a coluna continua com 120; o CHECK novo recusa só as gravações novas).</summary>
    public const int NumeroMaxLength = 50;

    public const string NumeroMaximo = "Número do Contrato permite no máximo 50 caracteres.";
    public const string ProjetoNotFound = "Projeto não encontrado ou não pertence à Business Unit ativa.";
    public const string ProjetoInactive = "O projeto informado não está ativo.";
    public const string ProjetoForbidden = "Acesso não autorizado ao projeto informado.";
    public const string HasActiveCycles = "Este contrato possui ciclos ativos na base instalada e não pode ser cancelado.";

    // AJ-CTR-01 (bloco B08): justificativa dos Vínculos de Cliente encerrados com o Contrato.
    public const string JustificativaEncerramentoVinculo = "Encerramento do Contrato";
    public const string JustificativaCancelamentoVinculo = "Cancelamento do Contrato";

    public static string InvalidTipo => $"Tipo inválido. Use: {string.Join(", ", ContratoTipo.All)}.";

    // Bloco B11 (ABI-13): o Contrato pai do Aditivo.
    public const string ContratoPaiObrigatorio = "Contrato pai é obrigatório para o Aditivo.";
    public const string ContratoPaiInvalido = "O Contrato pai precisa ser um Contrato do tipo Contrato do mesmo Projeto, que não esteja Cancelado.";
    public const string ComLigacoesCode = "CONTRATO_COM_LIGACOES";

    /// <summary>O aviso do Aditivo antigo sem Contrato pai (ABI-13).</summary>
    public const string AvisoContratoPai = "Contrato pai obrigatório para a integração com o OE";

    /// <summary>"O tipo e o Contrato pai não podem mudar: {o que está ligado}." (ABI-13, a trava do tipo e do Contrato pai).</summary>
    public static string TravaTipoContratoPai(IReadOnlyList<string> ciclos, int vinculos, IReadOnlyList<string> aditivos)
    {
        var partes = new List<string>();
        if (ciclos.Count > 0) partes.Add($"{(ciclos.Count == 1 ? "o ciclo" : "os ciclos")} {Lista(ciclos)}");
        if (vinculos > 0) partes.Add(vinculos == 1 ? "1 Vínculo de Cliente" : $"{vinculos} Vínculos de Cliente");
        if (aditivos.Count > 0) partes.Add($"{(aditivos.Count == 1 ? "o Aditivo" : "os Aditivos")} {Lista(aditivos)}");
        return $"O tipo e o Contrato pai não podem mudar: o registro tem {string.Join(", ", partes)}.";
    }

    private static string Lista(IReadOnlyList<string> itens) =>
        itens.Count <= 50 ? string.Join(", ", itens) : $"{string.Join(", ", itens.Take(50))} e mais {itens.Count - 50}";

    public static string InvalidStatus => $"Status inválido. Use: {string.Join(", ", ContratoStatus.All)}.";
}

/// <summary>Linha da listagem (colunas do listContratos do Node, com o código e o nome do projeto).</summary>
public sealed record ContratoListItemDto(
    int Id,
    int BusinessUnitId,
    int ProjetoId,
    string NumeroContrato,
    string Tipo,
    string? Descricao,
    DateTime? DataInicio,
    DateTime? DataFim,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? ProjetoCodigo,
    string? ProjetoNome)
{
    /// <summary>Bloco B11 (ABI-13): o Contrato pai do Aditivo, com o número, e o aviso do Aditivo antigo sem Contrato pai.</summary>
    public int? ContratoPaiId { get; init; }

    public string? NumeroContratoPai { get; init; }

    public string? Aviso { get; init; }
}

/// <summary>Detalhe: as colunas da listagem e a <c>version</c> para o conflito de edição (attachVersion do Node).</summary>
public sealed record ContratoDetailDto(
    int Id,
    int BusinessUnitId,
    int ProjetoId,
    string NumeroContrato,
    string Tipo,
    string? Descricao,
    DateTime? DataInicio,
    DateTime? DataFim,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? ProjetoCodigo,
    string? ProjetoNome,
    [property: JsonPropertyName("version")] int Version)
{
    /// <summary>Bloco B11 (ABI-13): o Contrato pai do Aditivo, com o número, e o aviso do Aditivo antigo sem Contrato pai.</summary>
    public int? ContratoPaiId { get; init; }

    public string? NumeroContratoPai { get; init; }

    public string? Aviso { get; init; }

    /// <summary>O tipo e o Contrato pai estão travados (há ciclo, Vínculo de Cliente ou Aditivo ligado) — o primeiro preenchimento do Contrato pai continua livre.</summary>
    public bool TipoBloqueado { get; init; }
}

/// <summary>Query string da listagem (page, pageSize e projeto com <c>Number</c>).</summary>
public sealed record ContratoListQuery(
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    string? Status = null,
    string? Tipo = null,
    int? ProjetoId = null,
    string? NumeroContrato = null,
    string? DataInicio = null,
    string? DataFim = null,
    string? Sort = null,
    bool SemContratoPai = false);

/// <summary>Filtros resolvidos da listagem (com os projetos permitidos do acesso restrito; nulo = sem restrição).</summary>
public sealed record ContratoListFilter(string? Search, string? Status, string? Tipo, int? ProjetoId, string? NumeroContrato,
    DateTime? DataInicio, DateTime? DataFim, IReadOnlyCollection<int>? RestrictToProjetoIds, string Sort, int Offset, int Limit)
{
    /// <summary>Bloco B11 (ABI-13): só os Aditivos sem Contrato pai (filtro "Aditivo sem Contrato pai").</summary>
    public bool SemContratoPai { get; init; }
}

/// <summary>Corpo do POST /api/v1/contratos. O projeto fica como o valor JSON (o <c>!payload.projeto_id</c> e o <c>Number()</c> do Node).</summary>
public sealed record CreateContratoInput
{
    public JsonElement? ProjetoId { get; init; }
    public string? NumeroContrato { get; init; }
    public string? Tipo { get; init; }
    public string? Descricao { get; init; }
    public string? DataInicio { get; init; }
    public string? DataFim { get; init; }
    public string? Status { get; init; }

    /// <summary>Bloco B11 (ABI-13): o Contrato pai, obrigatório no Aditivo (ignorado no Contrato).</summary>
    public JsonElement? ContratoPaiId { get; init; }
}

/// <summary>Corpo do PUT/PATCH /api/v1/contratos/:id (só os campos enviados).</summary>
public sealed record UpdateContratoInput
{
    public Optional<JsonElement?> ProjetoId { get; init; }
    public Optional<string?> NumeroContrato { get; init; }
    public Optional<string?> Tipo { get; init; }
    public Optional<string?> Descricao { get; init; }
    public Optional<string?> DataInicio { get; init; }
    public Optional<string?> DataFim { get; init; }
    public Optional<string?> Status { get; init; }

    /// <summary>Bloco B11 (ABI-13): o Contrato pai do Aditivo (de Aditivo para Contrato, é limpo).</summary>
    public Optional<JsonElement?> ContratoPaiId { get; init; }

    /// <summary>Versão lida pela tela (concorrência otimista). Ausente ou inválida = grava sem conferir, como no Node.</summary>
    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}

/// <summary>Projeto mínimo para validar o contrato.</summary>
public sealed record ContratoProjetoRef(int Id, string Status, string CodigoProjeto = "");

/// <summary><c>meta</c> do autocomplete de contratos (bloco B11: com o Contrato pai do Aditivo).</summary>
public sealed record ContratoLookupMeta(string Tipo, string? CodigoProjeto, string? NomeProjeto)
{
    public int? ContratoPaiId { get; init; }
}

/// <summary>O Contrato pai escolhido para um Aditivo (bloco B11, ABI-13).</summary>
public sealed record ContratoPaiRef(int Id, int ProjetoId, string Tipo, string Status, string NumeroContrato);

/// <summary>O que está ligado a um Contrato/Aditivo e trava o tipo e o Contrato pai (ABI-13): ciclos, Vínculos de Cliente e Aditivos.</summary>
public sealed record ContratoLigacoes(IReadOnlyList<string> Ciclos, int Vinculos, IReadOnlyList<string> Aditivos)
{
    public bool Algum => Ciclos.Count > 0 || Vinculos > 0 || Aditivos.Count > 0;
}

/// <summary>Opção de Contrato pai (Contratos do tipo Contrato do Projeto, não Cancelados).</summary>
public sealed record ContratoPaiOpcaoDto(int Id, string NumeroContrato, string Status, string? Descricao);
