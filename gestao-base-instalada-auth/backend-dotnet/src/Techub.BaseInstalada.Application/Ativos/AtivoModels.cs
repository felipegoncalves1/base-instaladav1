using System.Text.Json;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.Domain.Ativos;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Ativos;

/// <summary>Mensagens do AtivosService do Node (e da validação do ativo no ciclo, BaseInstaladaService).</summary>
public static class AtivoMessages
{
    public const string NotFound = "Ativo não encontrado.";
    public const string DescricaoRequired = "Descrição é obrigatória.";
    public const string ModeloRequired = "Modelo é obrigatório.";
    public const string ModeloInvalido = "Modelo não encontrado, inativo ou pertencente a outra Business Unit.";
    public const string NumeroSerieDuplicado = "Número de série já cadastrado nesta Business Unit.";
    public const string PatrimonioDuplicado = "Patrimônio já cadastrado nesta Business Unit.";
    public const string HasActiveCycle = "Este ativo possui um ciclo ativo na base instalada e não pode ser excluído. Encerre o ciclo antes.";

    public static string StatusInvalido => $"Status inválido. Use: {string.Join(", ", AtivoStatus.All)}.";

    // Bloco B10 (ABI-12)
    public const string NumeroSerieMaximo = "Número de série permite no máximo 100 caracteres.";
    public const string BaixadoSoPelaReversao = "O Ativo Baixado só volta a Ativo pela operação Reverter baixa.";
    public const string JaBaixado = "O Ativo já está Baixado.";
    public const string SoBaixadoReverte = "Só o Ativo Baixado tem a baixa revertida.";
    public const string JustificativaObrigatoria = "Informe a justificativa.";
    public const int JustificativaMax = 1000;
    public const string JustificativaLonga = "A justificativa permite no máximo 1000 caracteres.";

    /// <summary>"O Ativo {série} tem o ciclo {código} não encerrado." (mais de um: "tem os ciclos {códigos} não encerrados.").</summary>
    public static string CicloNaoEncerrado(string serie, IReadOnlyList<string> codigos) => codigos.Count == 1
        ? $"O Ativo {serie} tem o ciclo {codigos[0]} não encerrado."
        : $"O Ativo {serie} tem os ciclos {string.Join(", ", codigos)} não encerrados.";

    /// <summary>"O número de série {série} já pertence ao Ativo {id}."</summary>
    public static string NumeroSerieDeOutro(string serie, int ativoId) => $"O número de série {serie} já pertence ao Ativo {ativoId}.";

    // Validação do ativo no ciclo (createCiclo do Node, etapa 5) — no campo ativo_id
    public const string CicloNaoEncontrado = "Ativo não encontrado ou não pertence à Business Unit ativa.";
    public const string CicloInativo = "O ativo informado não está ativo.";
}

/// <summary>
/// Ativo da listagem e do detalhe (ATIVO_SELECT do Node): colunas do ativo, nomes e códigos de fabricante, tecnologia, modelo
/// e tipo e a loja do ciclo ATIVO mais recente (<c>loja_atual</c>: "Código de Terceiros — Nome Fantasia" — AJ-BI-01, no lugar da Localidade). O
/// detalhe acrescenta a <c>version</c>.
/// </summary>
public sealed record AtivoListItemDto(
    int Id,
    int BusinessUnitId,
    string? CodigoTerceiros,
    string Descricao,
    string? NumeroSerie,
    string? NumeroSerieLogico,
    string? Patrimonio,
    int? FabricanteId,
    int? TecnologiaId,
    int? ModeloId,
    int? TipoAtivoId,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? FabricanteNome,
    string? FabricanteCodigoTerceiros,
    string? TecnologiaNome,
    string? TecnologiaCodigoTerceiros,
    string? ModeloNome,
    string? ModeloPartNumber,
    string? ModeloCodigoTerceiros,
    string? TipoAtivoNome,
    string? TipoAtivoCodigoTerceiros,
    string? LojaAtual);

/// <summary>Detalhe: as colunas da listagem + <c>version</c> (attachVersion do Node).</summary>
public sealed record AtivoDetailDto(
    int Id,
    int BusinessUnitId,
    string? CodigoTerceiros,
    string Descricao,
    string? NumeroSerie,
    string? NumeroSerieLogico,
    string? Patrimonio,
    int? FabricanteId,
    int? TecnologiaId,
    int? ModeloId,
    int? TipoAtivoId,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? FabricanteNome,
    string? FabricanteCodigoTerceiros,
    string? TecnologiaNome,
    string? TecnologiaCodigoTerceiros,
    string? ModeloNome,
    string? ModeloPartNumber,
    string? ModeloCodigoTerceiros,
    string? TipoAtivoNome,
    string? TipoAtivoCodigoTerceiros,
    string? LojaAtual,
    int Version)
{
    public static AtivoDetailDto From(AtivoListItemDto a, int version) =>
        new(a.Id, a.BusinessUnitId, a.CodigoTerceiros, a.Descricao, a.NumeroSerie, a.NumeroSerieLogico, a.Patrimonio, a.FabricanteId,
            a.TecnologiaId, a.ModeloId, a.TipoAtivoId, a.Status, a.CreatedAt, a.UpdatedAt, a.FabricanteNome, a.FabricanteCodigoTerceiros,
            a.TecnologiaNome, a.TecnologiaCodigoTerceiros, a.ModeloNome, a.ModeloPartNumber, a.ModeloCodigoTerceiros, a.TipoAtivoNome,
            a.TipoAtivoCodigoTerceiros, a.LojaAtual, version);
}

/// <summary>Query string da listagem (ids já lidos pelo controller: <c>parseInt</c> na tela, <c>Number</c> na exportação).</summary>
public sealed record AtivoListQuery(
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    string? Status = null,
    string? Sort = null,
    int? FabricanteId = null,
    int? TecnologiaId = null,
    int? ModeloId = null,
    int? TipoAtivoId = null,
    string? NumeroSerie = null,
    string? Patrimonio = null,
    string? CodigoTerceiros = null);

/// <summary>Filtros resolvidos da listagem.</summary>
public sealed record AtivoListFilter(string? Search, string? Status, int? FabricanteId, int? TecnologiaId, int? ModeloId, int? TipoAtivoId,
    string? NumeroSerie, string? Patrimonio, string? CodigoTerceiros, string Sort, int Offset, int Limit);

/// <summary>
/// Corpo do POST /api/v1/ativos. <c>modelo_id</c> como o valor JSON (<c>parseInt</c> do controller do Node); fabricante,
/// tecnologia e tipo do corpo são ignorados (derivados do modelo).
/// </summary>
public sealed record CreateAtivoInput
{
    public string? Descricao { get; init; }
    public string? CodigoTerceiros { get; init; }
    public string? NumeroSerie { get; init; }
    public string? NumeroSerieLogico { get; init; }
    public string? Patrimonio { get; init; }
    public JsonElement? ModeloId { get; init; }
    public string? Status { get; init; }
}

/// <summary>Corpo do PUT/PATCH /api/v1/ativos/:id (só os campos enviados).</summary>
public sealed record UpdateAtivoInput
{
    public Optional<string?> Descricao { get; init; }
    public Optional<string?> CodigoTerceiros { get; init; }
    public Optional<string?> NumeroSerie { get; init; }
    public Optional<string?> NumeroSerieLogico { get; init; }
    public Optional<string?> Patrimonio { get; init; }
    public Optional<JsonElement?> ModeloId { get; init; }
    public Optional<string?> Status { get; init; }

    /// <summary>Versão lida pela tela (concorrência otimista; ausente ou inválida = grava sem conferir).</summary>
    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}

/// <summary>Corpo do POST /api/v1/ativos/:id/reverter-baixa (bloco B10, ABI-12): justificativa obrigatória e a versão carregada (opcional).</summary>
public sealed record AtivoReversaoBaixaInput
{
    public string? Justificativa { get; init; }

    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}

/// <summary>Ciclo não encerrado do ativo (recusa da baixa e da reversão, ABI-12).</summary>
public sealed record AtivoCicloAbertoRow(int Id, string CicloCodigo, string Status);

/// <summary>Modelo ATIVO da BU com os ids que o ativo herda (resolveModelo do Node).</summary>
public sealed record AtivoModeloRef(int Id, int FabricanteId, int? TecnologiaId, int TipoAtivoId);

/// <summary><c>meta</c> do lookup de ativos.</summary>
public sealed record AtivoLookupMeta(string? NumeroSerie, string? NumeroSerieLogico, string? Patrimonio, string? CodigoTerceiros,
    string? Fabricante, string? Modelo, string? PartNumber);

/// <summary>Filtros do lookup de ativos (situação padrão ATIVO).</summary>
public sealed record AtivoLookupFilter(string? Search, int Limit, string Status);
