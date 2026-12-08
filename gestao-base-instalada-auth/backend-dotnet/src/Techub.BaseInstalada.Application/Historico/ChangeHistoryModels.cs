using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Techub.BaseInstalada.Application.Historico;

/// <summary>
/// Recurso com histórico de alterações (<c>HISTORY_RESOURCES</c> do HistoryService do Node): rota
/// <c>/api/v1/&lt;Route&gt;/:id/alteracoes</c>, tabela lida em <c>audit_logs.entity</c> e módulo da permissão de leitura.
/// </summary>
/// <para><paramref name="Actions"/>: só estas ações da trilha entram (nulo = todas) — a tabela <c>business_units</c> também recebe na trilha a
/// escolha da empresa ativa pelos usuários, que não é alteração do cadastro.</para>
public sealed record HistoryResource(string Route, string Table, string Module, IReadOnlyList<string>? Actions = null);

/// <summary>
/// Os 8 recursos do Node. Estar aqui não publica a rota: cada módulo declara a ação no seu controller (ver o guia em
/// docs/arquitetura.md). Publicados: Clientes (fase 2), Projetos, Contratos e Modelos de ativo (fase 3).
/// </summary>
public static class HistoryResources
{
    public static readonly HistoryResource Ativos = new("ativos", "ativos", "ativos");
    public static readonly HistoryResource Clientes = new("clientes", "clientes", "clientes");
    public static readonly HistoryResource Contratos = new("contratos", "contratos", "contratos");
    public static readonly HistoryResource Projetos = new("projetos", "projetos", "projetos");
    public static readonly HistoryResource Localidades = new("localidades", "localidades", "localidades");
    public static readonly HistoryResource Filiais = new("filiais", "filiais", "filiais");
    public static readonly HistoryResource BaseInstalada = new("base-instalada", "base_instalada_ciclos", "base_instalada");
    public static readonly HistoryResource ModelosAtivo = new("cadastros/modelos-ativo", "modelos_ativo", "modelos_ativo");

    /// <summary>Catálogo de equipamentos (bloco B05, CAT-01): inclusão (também a criada pela réplica), alteração, inativação e reativação.</summary>
    public static readonly HistoryResource Fabricantes = new("cadastros/fabricantes", "fabricantes", "fabricantes");
    public static readonly HistoryResource Tecnologias = new("cadastros/tecnologias", "tecnologias", "tecnologias");
    public static readonly HistoryResource TiposAtivo = new("cadastros/tipos-ativo", "tipos_ativo", "tipos_ativo");

    /// <summary>Vínculo de Cliente (bloco B07, CLI-04/CLI-05): inclusão, edição e encerramento (também pela inativação do cliente e pelo Projeto).</summary>
    public static readonly HistoryResource VinculosClientes = new("vinculos-clientes", "vinculos_clientes", "vinculos_clientes");

    /// <summary>Empresas (bloco B01, só do administrador global): cadastro, edição, situação e conversão.</summary>
    public static readonly HistoryResource Empresas = new("empresas", "business_units", "admin_global",
        ["criacao_empresa", "edicao_empresa", "alteracao_situacao_empresa", "conversao_business_unit"]);

    public static IReadOnlyList<HistoryResource> All { get; } =
        [Ativos, Clientes, Contratos, Projetos, Localidades, Filiais, BaseInstalada, ModelosAtivo, Fabricantes, Tecnologias, TiposAtivo, VinculosClientes];
}

/// <summary>Quem fez a alteração (<c>{ id, name }</c>); usuário apagado do banco = "Usuário removido".</summary>
public sealed record HistoryActorDto(int Id, string Name);

/// <summary>
/// Uma mudança: campo, valor anterior e novo (<c>oldValue</c>/<c>newValue</c> em camelCase, como o Node). Os valores são o
/// JSON gravado na trilha; chaves estrangeiras viram o texto do registro ("CÓDIGO - Nome").
/// </summary>
public sealed record HistoryChangeDto(
    string Field,
    [property: JsonPropertyName("oldValue")] JsonNode? OldValue,
    [property: JsonPropertyName("newValue")] JsonNode? NewValue);

/// <summary>Um evento do histórico: <c>{ id, at, actor, action, type, changes }</c> (HistoryEntry do Node).</summary>
public sealed record HistoryEntryDto(int Id, string At, HistoryActorDto? Actor, string Action, string Type, IReadOnlyList<HistoryChangeDto> Changes);

/// <summary>Linha de <c>audit_logs</c> com o nome de quem fez (left join com <c>users</c>, sem filtrar excluídos).</summary>
public sealed record HistoryAuditRow(int Id, string Action, string? OldValues, string? NewValues, DateTime? CreatedAt, int? ActorUserId, string? ActorName);

/// <summary>Leituras do histórico (Data).</summary>
public interface IChangeHistoryRepository
{
    /// <summary>
    /// O registro existe na BU ativa? Inclui os excluídos logicamente (o Node lê a tabela sem filtrar <c>deleted_at</c>);
    /// registro de outra BU = não existe.
    /// </summary>
    Task<bool> RecordExistsAsync(string table, int recordId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Eventos de sucesso do registro (<c>entity = table</c>, <c>record_id</c>, <c>result = 'SUCCESS'</c>), mais recentes
    /// primeiro (<c>created_at</c> e <c>id</c> decrescentes), no máximo <paramref name="limit"/>.
    /// </summary>
    Task<IReadOnlyList<HistoryAuditRow>> ListAuditAsync(string table, int recordId, int limit, CancellationToken cancellationToken = default,
        IReadOnlyCollection<string>? actions = null);

    /// <summary>
    /// Texto de cada registro referenciado (por id), no formato do Node para a tabela (ex.: projetos "CÓDIGO - Nome").
    /// Como no Node, sem filtro de BU nem de excluídos.
    /// </summary>
    Task<IReadOnlyDictionary<int, string>> LoadLabelsAsync(string table, IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);
}
