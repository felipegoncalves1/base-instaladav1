using Techub.BaseInstalada.Domain.Ciclos;
using Techub.BaseInstalada.Domain.EstadoDiario;

namespace Techub.BaseInstalada.Application.EstadoDiario;

/// <summary>Mensagens, códigos e constantes do estado diário dos ciclos e da carga inicial (bloco B15 — ABI-15).</summary>
public static class EstadoDiarioMessages
{
    /// <summary>Módulo das permissões: <c>integracoes</c> consultar (histórico) e alterar ("Executar agora" e a carga inicial).</summary>
    public const string Module = "integracoes";

    /// <summary>Até 500 ciclos por lote (ABI-15).</summary>
    public const int TamanhoDoLote = 500;

    public const string EventoEstado = "base_instalada.estado_ciclos";
    public const string EventoCarga = "base_instalada.carga_inicial";
    public const string Agregado = "base_instalada";

    /// <summary>
    /// A execução Em andamento há mais que isso é dada como interrompida (o processo caiu no meio): passa a Falhou na próxima tentativa, para não
    /// travar a empresa para sempre ("Já há execução em andamento").
    /// </summary>
    public static readonly TimeSpan ExecucaoInterrompida = TimeSpan.FromHours(6);

    public const string EmAndamento = "Já há execução em andamento";
    public const string EmAndamentoCodigo = "EXECUCAO_EM_ANDAMENTO";
    public const string Interrompida = "Execução interrompida: ficou Em andamento por mais de 6 horas sem concluir.";
    public const string EncerradosDesdeObrigatorio = "Informe a data “Ciclos encerrados desde”.";
    public const string EncerradosDesdeInvalido = "Data “Ciclos encerrados desde” inválida.";
    public const string EncerradosDesdeFutura = "A data “Ciclos encerrados desde” não pode ser futura.";

    public const string Historico = "Histórico do estado diário.";
    public const string HistoricoErro = "Erro ao consultar o histórico do estado diário.";
    public const string Executada = "Execução do estado diário concluída.";
    public const string CargaExecutada = "Carga inicial concluída.";
    public const string ExecutarErro = "Erro ao executar o envio do estado dos ciclos.";
    public const string Verificacao = "Verificação dos dados da carga inicial.";
    public const string VerificacaoErro = "Erro ao verificar os dados da carga inicial.";

    /// <summary>Ação da trilha de cada execução (início e resultado).</summary>
    public const string AcaoTrilha = "execucao_estado_diario_oe";
}

/// <summary>Uma execução no histórico (Configurações › Integração com o OE › Estado diário).</summary>
public sealed record EstadoDiarioExecucaoDto(int Id, string Tipo, string TipoRotulo, string Situacao, string SituacaoRotulo, DateTime IniciadaEm,
    DateTime? ConcluidaEm, DateTime? BaseEm, DateTime? EncerradosDesde, int CiclosEnviados, int TotalLotes, int LotesComFalha, string? Usuario,
    string? Mensagem);

/// <summary>O histórico paginado, com a configuração que a tela mostra (habilitada e o horário) e a execução em andamento, se houver.</summary>
public sealed record EstadoDiarioHistoricoDto(IReadOnlyList<EstadoDiarioExecucaoDto> Itens, int Total, int Page, int PageSize, bool Habilitada,
    string HorarioEstadoDiario, bool EmpresaAtiva);

/// <summary>Uma verificação do painel "Conferência para o OE" com o número de ciclos da carga que a têm.</summary>
public sealed record EstadoDiarioVerificacaoItemDto(string Codigo, string Verificacao, int Ciclos);

/// <summary>A verificação dos dados antes da carga inicial: o que será enviado (ciclos e lotes) e as pendências por verificação.</summary>
public sealed record EstadoDiarioVerificacaoDto(DateTime EncerradosDesde, int CiclosAEnviar, int Lotes, int CiclosComPendencia,
    IReadOnlyList<EstadoDiarioVerificacaoItemDto> Verificacoes);

/// <summary>Corpo da verificação e da carga inicial: "Ciclos encerrados desde" (data AAAA-MM-DD).</summary>
public sealed record EstadoDiarioCargaInput
{
    public string? EncerradosDesde { get; init; }
}

/// <summary>Uma linha do histórico lida do banco (com o nome do usuário da execução manual).</summary>
public sealed record EstadoDiarioExecucaoLinha(EstadoDiarioExecucao Execucao, string? Usuario);

/// <summary>Leituras e gravações do estado diário (bloco B15 — ABI-15). As consultas filtram pela empresa informada (o Worker roda sem empresa ativa).</summary>
public interface IEstadoDiarioRepository
{
    /// <summary>A situação da empresa (<c>EmpresaStatus</c>); nula se não existir.</summary>
    Task<string?> FindEmpresaStatusAsync(int empresaId, CancellationToken cancellationToken = default);

    /// <summary>O código da empresa (o código do Tenant nos eventos).</summary>
    Task<string?> FindCodigoEmpresaAsync(int empresaId, CancellationToken cancellationToken = default);

    /// <summary>As empresas Ativas (a rotina diária e a carga inicial rodam só nelas — D-008, Q-033).</summary>
    Task<IReadOnlyList<int>> ListEmpresasAtivasAsync(CancellationToken cancellationToken = default);

    /// <summary>A execução Em andamento da empresa (rastreada).</summary>
    Task<EstadoDiarioExecucao?> FindEmAndamentoAsync(int empresaId, CancellationToken cancellationToken = default);

    /// <summary>O início da última execução Concluída sem falhas da empresa (a base dos ciclos alterados); nulo = nenhuma.</summary>
    Task<DateTime?> FindBaseAsync(int empresaId, CancellationToken cancellationToken = default);

    /// <summary>Já houve execução diária iniciada no dia (horário de São Paulo) na empresa?</summary>
    Task<bool> ExisteDiariaNoDiaAsync(int empresaId, DateTime dia, CancellationToken cancellationToken = default);

    /// <summary>Os ciclos da empresa que não estão Encerrados nem Cancelados (não excluídos).</summary>
    Task<IReadOnlyList<int>> ListCiclosNaoFinaisAsync(int empresaId, CancellationToken cancellationToken = default);

    /// <summary>Os ciclos da empresa alterados desde o instante (em qualquer status, não excluídos).</summary>
    Task<IReadOnlyList<int>> ListCiclosAlteradosDesdeAsync(int empresaId, DateTime desde, CancellationToken cancellationToken = default);

    /// <summary>Os ciclos (JSON de cada lote) dos lotes com falha de entrega das execuções da empresa iniciadas depois do instante (nulo = todas).</summary>
    Task<IReadOnlyList<string>> ListCiclosDosLotesComFalhaAsync(int empresaId, DateTime? depoisDe, CancellationToken cancellationToken = default);

    /// <summary>Os ciclos Encerrados e Cancelados da empresa com a data do encerramento, do cancelamento ou da devolução igual ou posterior à data.</summary>
    Task<IReadOnlyList<int>> ListCiclosFinaisDesdeAsync(int empresaId, DateTime desde, CancellationToken cancellationToken = default);

    /// <summary>Os ciclos pelos ids (sem rastreamento, sem filtros).</summary>
    Task<IReadOnlyList<BaseInstaladaCiclo>> ListCiclosAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    /// <summary>A execução pelo id (rastreada).</summary>
    Task<EstadoDiarioExecucao?> GetAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Os lotes com falha de entrega da execução.</summary>
    Task<int> ContarLotesComFalhaAsync(int execucaoId, CancellationToken cancellationToken = default);

    /// <summary>O histórico da empresa (mais recente primeiro), paginado.</summary>
    Task<(IReadOnlyList<EstadoDiarioExecucaoLinha> Itens, int Total)> ListExecucoesAsync(int empresaId, int skip, int take,
        CancellationToken cancellationToken = default);

    /// <summary>A última execução da empresa (o resumo das pendências de integração — ABI-16).</summary>
    Task<EstadoDiarioExecucaoLinha?> FindUltimaAsync(int empresaId, CancellationToken cancellationToken = default);

    void Add(EstadoDiarioExecucao execucao);

    void Add(EstadoDiarioLote lote);

    void DiscardChanges();
}
