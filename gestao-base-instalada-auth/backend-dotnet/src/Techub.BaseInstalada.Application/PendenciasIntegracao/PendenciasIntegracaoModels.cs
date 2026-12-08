using Techub.BaseInstalada.Application.EstadoDiario;
using Techub.BaseInstalada.Domain.Integracoes;

namespace Techub.BaseInstalada.Application.PendenciasIntegracao;

/// <summary>Mensagens, módulos e códigos das pendências de integração (bloco B15 — ABI-16).</summary>
public static class PendenciasIntegracaoMessages
{
    public const string ModuloEntregas = "webhook_events";
    public const string ModuloEventos = "eventos_dominio";
    public const string ModuloIntegracoes = "integracoes";

    public const string Entidade = "integracao_pendencias_ciencia";
    public const string AcaoCiencia = "ciencia_pendencia_integracao";

    public const string Listadas = "Pendências de integração listadas.";
    public const string Resumo = "Resumo das pendências de integração.";
    public const string ListarErro = "Erro ao listar as pendências de integração.";
    public const string CienciaRegistrada = "Ciência registrada. O item saiu da lista padrão (filtro “Com ciência”).";
    public const string CienciaErro = "Erro ao registrar a ciência da pendência.";

    public const string ObservacaoObrigatoria = "Informe a observação da ciência.";
    public const string ObservacaoLonga = "A observação permite no máximo 1000 caracteres.";
    public const int ObservacaoMax = 1000;
    public const string NaoEncontrada = "Pendência de integração não encontrada.";
    public const string CienciaJaRegistradaCodigo = "CIENCIA_JA_REGISTRADA";
    public static string CienciaJaRegistrada(string? usuario, DateTime em) =>
        $"A ciência deste item já foi registrada por {usuario ?? "outro usuário"} em {em.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture)}.";

    public const string SemPermissao = "Você não possui permissão para consultar as pendências de integração.";
}

/// <summary>As abas da tela (a chave da rota e o rótulo).</summary>
public static class PendenciaAba
{
    public const string Entregas = "entregas";
    public const string Eventos = "eventos";
    public const string Importacoes = "importacoes";
    public const string Recebimentos = "recebimentos";
}

/// <summary>Os filtros da tela na query (snake_case): período, tipo de evento, Projeto, ciclo, Ativo e "Com ciência".</summary>
public sealed record PendenciasQuery
{
    public string? De { get; init; }
    public string? Ate { get; init; }
    public string? TipoEvento { get; init; }
    public string? ProjetoId { get; init; }
    public string? Ciclo { get; init; }
    public string? Ativo { get; init; }

    /// <summary>Busca única do cabeçalho (contém; ver <see cref="PendenciasFiltro.Busca"/>).</summary>
    public string? Busca { get; init; }

    public string? ComCiencia { get; init; }
    public string? Page { get; init; }
    public string? PageSize { get; init; }
}

/// <summary>
/// Os filtros resolvidos: a abrangência do usuário (nula = todos os Projetos da empresa — inclusive o administrador global; só esse vê o item sem
/// Projeto), o Projeto filtrado, o ciclo e o Ativo (pelos ids — o código do ciclo e o número de série resolvidos antes), o período e a ciência.
/// </summary>
public sealed record PendenciasFiltro(int EmpresaId, IReadOnlyCollection<int>? Abrangencia, DateTime? De, DateTime? Ate, string? TipoEvento, int? ProjetoId,
    IReadOnlyCollection<int>? CicloIds, IReadOnlyCollection<int>? AtivoIds, bool ComCiencia, int Skip, int Take)
{
    /// <summary>
    /// Busca única (contém), sobre as colunas que cada aba mostra — diferente de <c>ciclo</c>/<c>ativo</c>, nunca esvazia uma aba só por não se aplicar a
    /// ela. Entregas e eventos: tipo e ID do evento, o código do ciclo e o número de série do Ativo derivados do evento (e, na entrega, o Nº da Solicitação
    /// do OE); importações: ID externo e sistema de origem da importação, ID externo do item, Part Number e código do Projeto; recebimentos: o resumo do
    /// pedido (Nº, versão, tipo e Tenant) e o ID de correlação.
    /// </summary>
    public string? Busca { get; init; }
}

public sealed record PendenciaCienciaDto(string Observacao, string? Usuario, DateTime Em);

public sealed record PendenciaEntregaDto(int Id, string EventId, string EventType, int? CicloId, string? CicloCodigo, int? ProjetoId, string? ProjetoCodigo,
    string Status, int Tentativas, string? UltimoErro, DateTime CriadaEm, DateTime AtualizadaEm, DateTime? ProximaTentativaEm, string? NumeroSolicitacao,
    PendenciaCienciaDto? Ciencia);

public sealed record PendenciaEventoDto(int Id, string EventId, string EventType, string AggregateType, int? AggregateId, int? CicloId, string? CicloCodigo,
    int? ProjetoId, string? ProjetoCodigo, string Status, string? Mensagem, DateTime OcorridoEm, PendenciaCienciaDto? Ciencia);

public sealed record PendenciaImportacaoDto(int Id, int ImportacaoId, string? ImportacaoExterna, string? ItemExterno, int? ProjetoId, string? ProjetoCodigo,
    string? PartNumber, string? Mensagem, DateTime AtualizadoEm);

public sealed record PendenciaRecebimentoDto(int Id, string? NumeroSolicitacao, int? Versao, string? TipoOperacao, int? HttpStatus, string? Motivo,
    DateTime RecebidaEm, PendenciaCienciaDto? Ciencia);

public sealed record PendenciasListaDto<T>(IReadOnlyList<T> Itens, int Total, int Page, int PageSize);

/// <summary>Os contadores por aba (só das abas que o usuário vê; nulo = a aba não aparece).</summary>
public sealed record PendenciasContadoresDto(int? Entregas, int? Eventos, int? Importacoes, int? Recebimentos)
{
    public int Total => (Entregas ?? 0) + (Eventos ?? 0) + (Importacoes ?? 0) + (Recebimentos ?? 0);
}

/// <summary>
/// O topo da tela e o item de menu: os contadores sem ciência por aba (na abrangência), a integração habilitada, a última execução do estado diário
/// (ABI-15) e as Solicitações do OE atrasadas (ABI-02, quando o usuário as vê); as permissões das ações.
/// </summary>
public sealed record PendenciasResumoDto(PendenciasContadoresDto Contadores, bool IntegracaoHabilitada, EstadoDiarioExecucaoDto? UltimaExecucaoEstadoDiario,
    int? SolicitacoesAtrasadas, int? ProjetoAtivoId, bool PodeAgirEntregas, bool PodeCienciaEventos, bool PodeCienciaRecebimentos);

/// <summary>Corpo do registro de ciência: a observação (obrigatória).</summary>
public sealed record RegistrarCienciaInput
{
    public string? Observacao { get; init; }
}

// ── Leituras (Data) ────────────────────────────────────────────────────────────────────────────────────────────────

public sealed record CienciaLida(string Observacao, string? Usuario, DateTime Em);

public sealed record EntregaPendente(int Id, string EventId, string EventType, int? CicloId, string? CicloCodigo, int? ProjetoId, string? ProjetoCodigo,
    string Status, int Tentativas, string? UltimoErro, DateTime CriadaEm, DateTime AtualizadaEm, DateTime? ProximaTentativaEm, string? NumeroSolicitacao,
    CienciaLida? Ciencia);

public sealed record EventoPendente(int Id, string EventId, string EventType, string AggregateType, int? AggregateId, int? CicloId, string? CicloCodigo,
    int? ProjetoId, string? ProjetoCodigo, string Status, string? Mensagem, DateTime OcorridoEm, CienciaLida? Ciencia);

public sealed record ImportacaoPendente(int Id, int ImportacaoId, string? ImportacaoExterna, string? ItemExterno, int? ProjetoId, string? ProjetoCodigo,
    string? PartNumber, string? Mensagem, DateTime AtualizadoEm);

public sealed record RecebimentoPendente(int Id, string? RequestSummary, int? HttpStatus, string? Motivo, DateTime RecebidaEm, CienciaLida? Ciencia);

/// <summary>Um item de uma aba com ciência, para conferir a abrangência e registrar a ciência.</summary>
public sealed record ItemDaPendencia(int Id, int? ProjetoId, CienciaLida? Ciencia);

/// <summary>Leituras e gravações das pendências de integração (bloco B15 — ABI-16), sempre na empresa do filtro.</summary>
public interface IPendenciasIntegracaoRepository
{
    Task<(IReadOnlyList<EntregaPendente> Itens, int Total)> ListEntregasAsync(PendenciasFiltro filtro, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<EventoPendente> Itens, int Total)> ListEventosAsync(PendenciasFiltro filtro, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<ImportacaoPendente> Itens, int Total)> ListImportacoesAsync(PendenciasFiltro filtro, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<RecebimentoPendente> Itens, int Total)> ListRecebimentosAsync(PendenciasFiltro filtro, CancellationToken cancellationToken = default);

    /// <summary>O item da aba na empresa (com o Projeto derivado e a ciência, se houver); nulo = não existe ou não é pendência.</summary>
    Task<ItemDaPendencia?> FindItemAsync(int empresaId, string origem, int id, CancellationToken cancellationToken = default);

    /// <summary>Os ciclos da empresa pelo id ou pelo código (o filtro "ciclo").</summary>
    Task<IReadOnlyList<int>> ResolverCiclosAsync(int empresaId, string ciclo, CancellationToken cancellationToken = default);

    /// <summary>Os Ativos da empresa pelo id ou pelo número de série (o filtro "Ativo").</summary>
    Task<IReadOnlyList<int>> ResolverAtivosAsync(int empresaId, string ativo, CancellationToken cancellationToken = default);

    void Add(IntegracaoPendenciaCiencia ciencia);
}
