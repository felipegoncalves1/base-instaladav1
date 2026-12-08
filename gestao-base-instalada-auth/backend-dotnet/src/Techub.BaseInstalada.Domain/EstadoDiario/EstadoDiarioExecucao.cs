using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.EstadoDiario;

/// <summary>
/// Tabela <c>oe_estado_execucoes</c> (bloco B15 — ABI-15): uma execução do envio do estado dos ciclos ao Novo OE numa empresa — a rotina diária, a
/// execução manual ("Executar agora") ou a carga inicial —, com a situação (Em andamento, Concluída, Concluída com falhas, Falhou), as contagens (ciclos
/// enviados, lotes e lotes com falha de entrega) e o usuário da execução manual. Só uma execução Em andamento por empresa (índice único filtrado).
/// </summary>
public class EstadoDiarioExecucao : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete
{
    public int BusinessUnitId { get; set; }

    /// <summary><see cref="EstadoDiarioTipo"/>: Diária, Manual ou Carga inicial.</summary>
    public string Tipo { get; set; } = EstadoDiarioTipo.Diaria;

    /// <summary><see cref="EstadoDiarioSituacao"/>.</summary>
    public string Situacao { get; set; } = EstadoDiarioSituacao.EmAndamento;

    /// <summary>Início da execução (horário de São Paulo): também a data e a hora de referência dos lotes.</summary>
    public DateTime IniciadaEm { get; set; }

    public DateTime? ConcluidaEm { get; set; }

    /// <summary>Rotina diária e manual: o início da última execução Concluída sem falhas usada como base (nulo = sem base: só os ciclos não finais).</summary>
    public DateTime? BaseEm { get; set; }

    /// <summary>Carga inicial: "Ciclos encerrados desde".</summary>
    public DateTime? EncerradosDesde { get; set; }

    public int CiclosEnviados { get; set; }

    public int TotalLotes { get; set; }

    /// <summary>Lotes com falha de entrega (atualizado pelo despachante de webhooks).</summary>
    public int LotesComFalha { get; set; }

    /// <summary>Usuário da execução manual e da carga inicial (nulo na diária).</summary>
    public int? UsuarioId { get; set; }

    /// <summary>A falha da execução (Falhou).</summary>
    public string? Mensagem { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}

/// <summary>
/// Tabela <c>oe_estado_lotes</c> (bloco B15 — ABI-15): cada lote (até 500 ciclos) de uma execução, com o evento que o leva ao OE
/// (<c>base_instalada.estado_ciclos</c> ou <c>base_instalada.carga_inicial</c>), os ciclos enviados e a situação da entrega. A execução e o número do lote
/// formam a chave de idempotência; o reenvio de um lote com falha é o reenvio da entrega do mesmo evento.
/// </summary>
public class EstadoDiarioLote : Entity<int>, IBusinessUnitScoped, IAudited, ISoftDelete
{
    public int BusinessUnitId { get; set; }

    public int ExecucaoId { get; set; }

    public int Lote { get; set; }

    public int TotalLotes { get; set; }

    /// <summary><c>domain_events.event_id</c> do evento do lote.</summary>
    public string EventId { get; set; } = string.Empty;

    public int QuantidadeCiclos { get; set; }

    /// <summary>Os ciclos do lote (lista de ids em JSON): a rotina seguinte reenvia os ciclos dos lotes com falha.</summary>
    public string CicloIdsJson { get; set; } = "[]";

    /// <summary><see cref="EstadoDiarioEntrega"/>.</summary>
    public string SituacaoEntrega { get; set; } = EstadoDiarioEntrega.AguardandoEntrega;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}

/// <summary>Tipos da execução (ABI-15, "Histórico das execuções").</summary>
public static class EstadoDiarioTipo
{
    public const string Diaria = "DIARIA";
    public const string Manual = "MANUAL";
    public const string CargaInicial = "CARGA_INICIAL";

    public static readonly IReadOnlyList<string> Todos = [Diaria, Manual, CargaInicial];

    public static string Label(string? tipo) => tipo switch
    {
        Diaria => "Diária",
        Manual => "Manual",
        CargaInicial => "Carga inicial",
        _ => tipo ?? string.Empty,
    };
}

/// <summary>Situações da execução (ABI-15).</summary>
public static class EstadoDiarioSituacao
{
    public const string EmAndamento = "EM_ANDAMENTO";
    public const string Concluida = "CONCLUIDA";
    public const string ConcluidaComFalhas = "CONCLUIDA_COM_FALHAS";
    public const string Falhou = "FALHOU";

    public static readonly IReadOnlyList<string> Todas = [EmAndamento, Concluida, ConcluidaComFalhas, Falhou];

    public static string Label(string? situacao) => situacao switch
    {
        EmAndamento => "Em andamento",
        Concluida => "Concluída",
        ConcluidaComFalhas => "Concluída com falhas",
        Falhou => "Falhou",
        _ => situacao ?? string.Empty,
    };

    /// <summary>
    /// A situação da execução terminada pelos lotes com falha de entrega: com falha = Concluída com falhas; sem = Concluída. Em andamento e Falhou não
    /// mudam pela entrega (a geração ainda não acabou, ou não acabou bem).
    /// </summary>
    public static string DepoisDasEntregas(string atual, int lotesComFalha) => atual is Concluida or ConcluidaComFalhas
        ? lotesComFalha > 0 ? ConcluidaComFalhas : Concluida
        : atual;
}

/// <summary>Situação da entrega de um lote ao middleware (o despachante de webhooks).</summary>
public static class EstadoDiarioEntrega
{
    public const string AguardandoEntrega = "AGUARDANDO_ENTREGA";
    public const string Entregue = "ENTREGUE";
    public const string FalhaEntrega = "FALHA_ENTREGA";

    public static readonly IReadOnlyList<string> Todas = [AguardandoEntrega, Entregue, FalhaEntrega];

    /// <summary>
    /// Depois de uma tentativa de entrega do evento do lote: entregue (2xx/409) = Entregue (também o lote com falha reenviado); falha definitiva ou
    /// tentativas esgotadas = Falha na entrega, só se ainda aguardando (outra assinatura que já recebeu não volta atrás). Nulo = não muda.
    /// </summary>
    public static string? DepoisDaEntrega(string atual, bool entregue) => entregue
        ? atual == Entregue ? null : Entregue
        : atual == AguardandoEntrega ? FalhaEntrega : null;
}
