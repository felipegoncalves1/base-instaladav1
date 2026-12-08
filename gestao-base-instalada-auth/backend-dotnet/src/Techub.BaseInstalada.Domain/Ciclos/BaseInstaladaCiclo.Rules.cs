namespace Techub.BaseInstalada.Domain.Ciclos;

/// <summary>
/// Status do ciclo (<c>base_instalada_ciclos.status</c>) e os rótulos.
/// <para>
/// Bloco B11 (ABI-07): os status são os do OE — Pendente, Em implantação, Ativo, Em movimentação (novo), Em processo de devolução, Devolvido,
/// Encerrado e Cancelado; Encerrado e Cancelado são finais. O status legado Inativo deixou de existir: a migration do bloco converteu os ciclos
/// Inativos em Encerrados. <see cref="Inativo"/> fica só para ler o histórico (status anterior da conversão) e para recusar quem ainda o mande.
/// </para>
/// </summary>
public static class CicloStatus
{
    public const string Pendente = "PENDENTE";
    public const string EmImplantacao = "EM_IMPLANTACAO";
    public const string Ativo = "ATIVO";
    /// <summary>Em movimentação (ABI-07, D-BI-1): só pela Troca de Endereço (ABI-08); a passagem genérica não a aceita.</summary>
    public const string EmMovimentacao = "EM_MOVIMENTACAO";
    public const string EmProcessoDevolucao = "EM_PROCESSO_DEVOLUCAO";
    public const string Devolvido = "DEVOLVIDO";
    public const string Cancelado = "CANCELADO";
    public const string Encerrado = "ENCERRADO";
    /// <summary>Status legado (convertido em Encerrado pela ABI-07): fora da máquina de estados e das opções de status.</summary>
    public const string Inativo = "INATIVO";

    /// <summary>Os status do ciclo, na ordem do ciclo de vida (sem o legado Inativo).</summary>
    public static readonly IReadOnlyList<string> Todos = [Pendente, EmImplantacao, Ativo, EmMovimentacao, EmProcessoDevolucao, Devolvido, Encerrado, Cancelado];

    /// <summary>Status aceitos na inclusão (ABI-07: "(inclusão) → Pendente, Em implantação ou Ativo").</summary>
    public static readonly IReadOnlyList<string> Cadastro = [Pendente, EmImplantacao, Ativo];

    /// <summary>Ciclo vigente (RN-BI-02 do OE): o Ativo tem no máximo um ciclo nestes status.</summary>
    public static readonly IReadOnlyList<string> Vigentes = [Pendente, EmImplantacao, Ativo];

    /// <summary>"Ciclo de Ativo em diante" do painel Conferência para o OE (ABI-10): os status não finais a partir de Ativo.</summary>
    public static readonly IReadOnlyList<string> DeAtivoEmDiante = [Ativo, EmMovimentacao, EmProcessoDevolucao, Devolvido];

    /// <summary>
    /// A passagem confere o Vínculo de Cliente vigente da loja (AJ-BI-01): Em implantação (com loja) e Ativo. As saídas (Em processo de devolução,
    /// Devolvido, Encerrado e Cancelado) não são recusadas por falta ou vencimento do vínculo.
    /// </summary>
    public static bool ConfereVinculoNaPassagem(string destino) => destino is EmImplantacao or Ativo;

    /// <summary>Status finais (Encerrado e Cancelado).</summary>
    public static readonly IReadOnlyList<string> Terminal = [Cancelado, Encerrado];

    /// <summary>
    /// Status "terminais" das telas de base (projetos-ativos e lookup de substituíveis). Bloco B11: o legado Inativo saiu e entrou o Encerrado — os
    /// ciclos que eram Inativos (agora Encerrados) continuam fora das contagens.
    /// </summary>
    public static readonly IReadOnlyList<string> Encerrados = [Devolvido, Encerrado, Cancelado];

    /// <summary>Status de onde a passagem a Encerrado é permitida pela rota de encerramento (individual e em lote) — a tabela da ABI-07.</summary>
    public static readonly IReadOnlyList<string> Encerraveis = [Pendente, EmImplantacao, Ativo, EmProcessoDevolucao, Devolvido];

    /// <summary>Status final da rota de encerramento (ABI-07: a rota faz a passagem para Encerrado; Inativo, Devolvido e Cancelado são recusados).</summary>
    public static readonly IReadOnlyList<string> FinaisEncerramento = [Encerrado];

    private static readonly Dictionary<string, string> Labels = new(StringComparer.Ordinal)
    {
        [Pendente] = "Pendente",
        [EmImplantacao] = "Em implantação",
        [Ativo] = "Ativo",
        [EmMovimentacao] = "Em movimentação",
        [EmProcessoDevolucao] = "Em processo de devolução",
        [Devolvido] = "Devolvido",
        [Cancelado] = "Cancelado",
        [Encerrado] = "Encerrado",
        [Inativo] = "Inativo",
    };

    /// <summary><c>CICLO_STATUS_LABELS[status]</c> (nulo se desconhecido).</summary>
    public static string? LabelOf(string? status) => status is not null && Labels.TryGetValue(status, out var label) ? label : null;

    /// <summary><c>CICLO_STATUS_LABELS[status] ?? status</c>.</summary>
    public static string LabelOrSelf(string status) => LabelOf(status) ?? status;

    /// <summary>Encerrado ou Cancelado.</summary>
    public static bool Final(string? status) => status is Encerrado or Cancelado;
}

/// <summary>Valores da conversão do status legado Inativo (bloco B11, ABI-07 — D-005, Q-018 e).</summary>
public static class CicloConversaoInativo
{
    /// <summary>Motivo do encerramento gravado nos ciclos Inativos convertidos.</summary>
    public const string Motivo = "Inativo na Base Instalada";

    /// <summary>Trilha dos ciclos Cancelados com exclusão lógica que voltaram a aparecer.</summary>
    public const string ExclusaoLogicaDescontinuada = "Exclusão lógica descontinuada: ciclo mantido como Cancelado";
}

/// <summary>
/// Motivo da movimentação do ciclo novo (bloco B12, ABI-08 e ABI-09 — <c>MovementReason</c> do OE): Troca de Endereço, devolução com ciclo novo,
/// mudança de Contrato e mudança de Projeto.
/// </summary>
public static class CicloMotivoMovimentacao
{
    public const string TrocaEndereco = "TROCA_ENDERECO";
    public const string DevolucaoCicloNovo = "DEVOLUCAO_CICLO_NOVO";
    public const string MudancaContrato = "MUDANCA_CONTRATO";
    public const string MudancaProjeto = "MUDANCA_PROJETO";

    public static readonly IReadOnlyList<string> Todos = [TrocaEndereco, DevolucaoCicloNovo, MudancaContrato, MudancaProjeto];

    /// <summary>"Troca de Endereço", "Devolução com ciclo novo", "Mudança de Contrato" e "Mudança de Projeto" (também o motivo do encerramento).</summary>
    public static string Label(string? motivo) => motivo switch
    {
        TrocaEndereco => "Troca de Endereço",
        DevolucaoCicloNovo => "Devolução com ciclo novo",
        MudancaContrato => "Mudança de Contrato",
        MudancaProjeto => "Mudança de Projeto",
        _ => motivo ?? string.Empty,
    };
}

/// <summary>Valores fixos das movimentações do ciclo (bloco B12, ABI-08 e ABI-17).</summary>
public static class CicloMovimentacao
{
    /// <summary>Motivo do cancelamento do destino na desistência da Troca de Endereço.</summary>
    public const string MotivoDesistencia = "Movimentação desistida";

    /// <summary>Motivo do encerramento da origem na conclusão da Troca de Endereço.</summary>
    public const string MotivoConclusao = "Troca de Endereço";

    /// <summary>Motivo da devolução do ciclo substituído na troca técnica.</summary>
    public const string MotivoTrocaTecnica = "Troca técnica";

    /// <summary>Status do destino da Troca de Endereço (ABI-08): Pendente (o padrão) ou Ativo, com a Data de Implantação.</summary>
    public static readonly IReadOnlyList<string> StatusDoDestino = [CicloStatus.Pendente, CicloStatus.Ativo];

    /// <summary>
    /// O destino da Troca de Endereço ainda não efetivada (D-005, Q-021 c) só passa de Pendente a Em implantação e a Ativo; as demais passagens (e a
    /// troca da loja, do Projeto ou do Contrato) são recusadas até a conclusão ou a desistência.
    /// </summary>
    public static bool PassagemDoDestinoPermitida(string destino) => destino is CicloStatus.EmImplantacao or CicloStatus.Ativo;
}

/// <summary>Situação do ciclo (<c>situacao</c>).</summary>
public static class CicloSituacao
{
    public const string Ativo = "ATIVO";
    public const string Encerrado = "ENCERRADO";
}

/// <summary>Status operacional do ciclo (<c>status_operacional</c>): o valor da manutenção (bloco B10, ABI-12 — a manutenção do Ativo passa ao ciclo).</summary>
public static class CicloStatusOperacional
{
    public const string EmManutencao = "EM_MANUTENCAO";
}

/// <summary>Valores aceitos nos campos de escolha do ciclo (constantes do BaseInstaladaService do Node).</summary>
public static class CicloValores
{
    /// <summary>VALID_STATUS_OPERACIONAL, na ordem da mensagem.</summary>
    public static readonly IReadOnlyList<string> StatusOperacional = ["BACKUP", "EM_MANUTENCAO", "ALOCADO"];

    /// <summary>VALID_MOTIVO_MONITORAMENTO (D-14: "USB", antes gravado como "UBS").</summary>
    public static readonly IReadOnlyList<string> MotivoMonitoramento = ["USB", "REDE", "NAO_COMUNICAVEL", "OUTRO"];

    /// <summary><c>fromBool</c> do Node: tinyint 1/true → "SIM"; o resto → "NAO".</summary>
    public static string SimNao(bool value) => value ? "SIM" : "NAO";
}

/// <summary>Regras do ciclo (BaseInstaladaService do Node).</summary>
public partial class BaseInstaladaCiclo
{
    /// <summary>Código do ciclo: <c>BI-AAAA-NNNNNN</c> (ano da inclusão; número sem reiniciar por ano, 6 dígitos no mínimo).</summary>
    public static string FormatCodigo(int ano, long numero) =>
        $"BI-{ano.ToString("D4", System.Globalization.CultureInfo.InvariantCulture)}-{numero.ToString("D6", System.Globalization.CultureInfo.InvariantCulture)}";

    /// <summary><c>(v || '').trim() || null</c>: texto aparado ou nulo.</summary>
    public static string? TextoOuNulo(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary><c>v || null</c>: o texto como veio, vazio = nulo.</summary>
    public static string? OuNulo(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
