using System.Text.Json;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.Domain.Localidades;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Localidades;

/// <summary>Mensagens do LocalidadesService/LookupController do Node.</summary>
public static class LocalidadeMessages
{
    public const string NotFound = "Localidade não encontrada.";
    public const string NomeRequired = "Nome é obrigatório.";
    public const string ClienteRequired = "Cliente é obrigatório.";
    public const string ClienteInvalido = "Cliente não encontrado ou não pertence à BU ativa.";
    public const string TipoInvalido = "Tipo de localidade inválido.";
    public const string CodigoDuplicado = "Código de localidade já existe para este cliente.";
    public const string StatusInvalido = "Status inválido.";
    public const string HasActiveCycles = "Não é possível excluir esta localidade pois há ciclos ativos vinculados a ela.";
    public const string LookupClienteRequired = "cliente_id é obrigatório para o lookup de localidades.";

    // validateForCiclo (usadas pela Base Instalada, etapa 5) — todas no campo localidade_id
    public const string CicloNaoEncontrada = "Localidade não encontrada ou não pertence à BU ativa.";
    public const string CicloInativa = "Localidade não está ativa.";
    public const string CicloOutroCliente = "Localidade não pertence ao cliente informado no ciclo.";
}

/// <summary>Linha da listagem (colunas do listLocalidades do Node, com o nome do cliente).</summary>
public sealed record LocalidadeListItemDto(
    int Id,
    int ClienteId,
    string ClienteNome,
    string? CodigoLocalidade,
    string Nome,
    string TipoLocalidade,
    string? CnpjUnidade,
    string? Endereco,
    string? Numero,
    string? Complemento,
    string? Bairro,
    string? Cidade,
    string? Estado,
    string? Cep,
    string? ResponsavelNome,
    string? ResponsavelEmail,
    string? ResponsavelTelefone,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>
/// Detalhe: o Node lê <c>l.*</c> + <c>c.razao_social as cliente_nome</c>, então vêm todas as colunas na ordem da tabela —
/// inclusive <c>deleted_at</c> (sempre nulo), a coluna gerada <c>active_loc_key</c> (1 enquanto não excluída) e a
/// <c>version</c> — e o nome do cliente por último.
/// </summary>
public sealed record LocalidadeDetailDto(
    int Id,
    int BusinessUnitId,
    int ClienteId,
    string? CodigoLocalidade,
    string Nome,
    string TipoLocalidade,
    string? CnpjUnidade,
    string? Endereco,
    string? Numero,
    string? Complemento,
    string? Bairro,
    string? Cidade,
    string? Estado,
    string? Cep,
    string? ResponsavelNome,
    string? CodigoTerceiros,
    string? ResponsavelEmail,
    string? ResponsavelTelefone,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? DeletedAt,
    int? ActiveLocKey,
    int Version,
    string ClienteNome)
{
    public static LocalidadeDetailDto From(Localidade l, string clienteNome) =>
        new(l.Id, l.BusinessUnitId, l.ClienteId, l.CodigoLocalidade, l.Nome, l.TipoLocalidade, l.CnpjUnidade, l.Endereco, l.Numero,
            l.Complemento, l.Bairro, l.Cidade, l.Estado, l.Cep, l.ResponsavelNome, l.CodigoTerceiros, l.ResponsavelEmail,
            l.ResponsavelTelefone, l.Status, l.CreatedAt, l.UpdatedAt, l.DeletedAt, l.DeletedAt is null ? 1 : null, l.Version, clienteNome);
}

/// <summary>Query string da listagem (page, pageSize e cliente_id com <c>Number(...)</c>; inválido = sem valor).</summary>
public sealed record LocalidadeListQuery(
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    int? ClienteId = null,
    string? Status = null,
    string? Cidade = null,
    string? Estado = null,
    string? CodigoLocalidade = null,
    string? Sort = null);

/// <summary>Filtros resolvidos da listagem (<paramref name="RestrictToProjetoIds"/>: escopo PROJECT_RESTRICTED).</summary>
public sealed record LocalidadeListFilter(string? Search, int? ClienteId, string? Status, string? Cidade, string? Estado,
    string? CodigoLocalidade, IReadOnlyCollection<int>? RestrictToProjetoIds, string Sort, int Offset, int Limit);

/// <summary>Corpo do POST /api/v1/localidades (<c>cliente_id</c> como o valor JSON: o Node usa <c>!payload.cliente_id</c>).</summary>
public sealed record CreateLocalidadeInput
{
    public JsonElement? ClienteId { get; init; }
    public Optional<string?> CodigoLocalidade { get; init; }
    public string? Nome { get; init; }
    public string? TipoLocalidade { get; init; }
    public string? CnpjUnidade { get; init; }
    public string? Endereco { get; init; }
    public string? Numero { get; init; }
    public string? Complemento { get; init; }
    public string? Bairro { get; init; }
    public string? Cidade { get; init; }
    public string? Estado { get; init; }
    public string? Cep { get; init; }
    public string? ResponsavelNome { get; init; }
    public string? ResponsavelEmail { get; init; }
    public string? ResponsavelTelefone { get; init; }
    public string? Status { get; init; }
}

/// <summary>Corpo do PUT/PATCH /api/v1/localidades/:id (só os campos enviados; o cliente não muda).</summary>
public sealed record UpdateLocalidadeInput
{
    public Optional<string?> Nome { get; init; }
    public Optional<string?> TipoLocalidade { get; init; }
    public Optional<string?> CodigoLocalidade { get; init; }
    public Optional<string?> CnpjUnidade { get; init; }
    public Optional<string?> Endereco { get; init; }
    public Optional<string?> Numero { get; init; }
    public Optional<string?> Complemento { get; init; }
    public Optional<string?> Bairro { get; init; }
    public Optional<string?> Cidade { get; init; }
    public Optional<string?> Estado { get; init; }
    public Optional<string?> Cep { get; init; }
    public Optional<string?> ResponsavelNome { get; init; }
    public Optional<string?> ResponsavelEmail { get; init; }
    public Optional<string?> ResponsavelTelefone { get; init; }
    public Optional<string?> Status { get; init; }

    /// <summary>Versão lida pela tela (concorrência otimista; ausente ou inválida = grava sem conferir).</summary>
    [JsonPropertyName("version")]
    public JsonElement? Version { get; init; }
}

/// <summary><c>meta</c> do lookup de localidades.</summary>
public sealed record LocalidadeLookupMeta(string? Cidade, string? Estado, string Tipo);
