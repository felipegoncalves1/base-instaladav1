namespace Techub.BaseInstalada.Domain.Clientes;

/// <summary>Situações do Vínculo de Cliente (<c>vinculos_clientes.status</c>).</summary>
public static class VinculoClienteStatus
{
    public const string Ativo = "ATIVO";
    public const string Encerrado = "ENCERRADO";

    public static readonly IReadOnlyList<string> All = [Ativo, Encerrado];

    public static bool IsValid(string? status) => status is not null && All.Contains(status);

    public static string Label(string? status) => status switch
    {
        Ativo => "Ativo",
        Encerrado => "Encerrado",
        _ => status ?? string.Empty,
    };
}

/// <summary>
/// A vigência de um vínculo para as conferências (bloco B07 — CLI-04/CLI-05): o Projeto, o Contrato (nulo = nível do Projeto), a Vigência Inicial e
/// a Final (nula = indeterminada) e a marca "Encerrado antes do início". Datas sem hora.
/// </summary>
public sealed record VinculoVigencia(int ProjetoId, int? ContratoId, DateTime Inicio, DateTime? Fim, bool EncerradoAntesDoInicio = false)
{
    /// <summary>
    /// Vale para a operação no Projeto e no Contrato informados: vínculo do mesmo Projeto, sem Contrato ou com o mesmo Contrato. Sem Contrato
    /// informado, só conta o vínculo sem Contrato.
    /// </summary>
    public bool ValePara(int projetoId, int? contratoId) => ProjetoId == projetoId && (ContratoId is null || ContratoId == contratoId);

    /// <summary>
    /// Vigente na data: Vigência Inicial igual ou anterior à data e Final vazia ou igual ou posterior. Conta o Ativo e o encerrado depois da data
    /// (o encerramento grava a data como Vigência Final); o "Encerrado antes do início" não conta em nenhuma data.
    /// </summary>
    public bool VigenteEm(DateTime data) =>
        !EncerradoAntesDoInicio && Inicio.Date <= data.Date && (Fim is null || Fim.Value.Date >= data.Date);
}

/// <summary>
/// Componentes comuns da cobertura dos ciclos (bloco B07): "vínculo vigente numa data" (CLI-04, usado pela AJ-BI-01 e pela AJ-API-01) e "ciclo sem
/// vínculo" (CLI-05, usado também na edição do vínculo e na inativação do cliente).
/// </summary>
public static class CoberturaDosCiclos
{
    /// <summary>
    /// Vínculo vigente numa data (CLI-04): a loja tem vínculo vigente para o Projeto e o Contrato na data quando há vínculo dela no Projeto, sem
    /// Contrato ou com o mesmo Contrato, cuja vigência cobre a data.
    /// </summary>
    public static bool VigenteNumaData(IEnumerable<VinculoVigencia> vinculos, int projetoId, int? contratoId, DateTime data) =>
        vinculos.Any(v => v.ValePara(projetoId, contratoId) && v.VigenteEm(data));

    /// <summary>
    /// Os vínculos cobrem o ciclo (Projeto e Contrato) de <paramref name="desde"/> em diante, sem lacuna (CLI-05): na prática, um vínculo sem Vigência
    /// Final ou uma sequência de vínculos sem intervalo. O "Encerrado antes do início" não cobre nada.
    /// </summary>
    public static bool CobreEmDiante(IEnumerable<VinculoVigencia> vinculos, int projetoId, int? contratoId, DateTime desde)
    {
        var periodos = vinculos.Where(v => v.ValePara(projetoId, contratoId) && !v.EncerradoAntesDoInicio)
            .Select(v => (Inicio: v.Inicio.Date, Fim: v.Fim?.Date))
            .ToList();
        var dia = desde.Date;
        while (true)
        {
            var cobrem = periodos.Where(p => p.Inicio <= dia && (p.Fim is null || p.Fim >= dia)).ToList();
            if (cobrem.Count == 0) return false;
            if (cobrem.Any(p => p.Fim is null)) return true;
            dia = cobrem.Max(p => p.Fim!.Value).AddDays(1);
        }
    }

    /// <summary>
    /// O ciclo é verificado no encerramento do vínculo (CLI-05): ciclo do mesmo Projeto ou, no vínculo por Contrato, do mesmo Contrato.
    /// </summary>
    public static bool VerificadoNoEncerramento(VinculoVigencia vinculo, int? cicloProjetoId, int? cicloContratoId) =>
        cicloProjetoId is { } projeto && vinculo.ValePara(projeto, cicloContratoId);

    /// <summary>
    /// Edição do vínculo (CLI-04, com a verificação da CLI-05): o primeiro dia de que a edição tira a cobertura do ciclo (Projeto e Contrato) — nulo
    /// quando a edição não tira nenhum dia (o vínculo continua cobrindo pelo menos o mesmo período). A troca do Contrato que deixa de valer para o
    /// ciclo tira toda a vigência anterior; a Vigência Inicial adiada tira desde a antiga; a Vigência Final antecipada tira do dia seguinte à nova.
    /// </summary>
    public static DateTime? PrimeiroDiaPerdido(VinculoVigencia antes, VinculoVigencia depois, int projetoId, int? contratoId)
    {
        if (!antes.ValePara(projetoId, contratoId) || antes.EncerradoAntesDoInicio) return null;
        if (!depois.ValePara(projetoId, contratoId) || depois.EncerradoAntesDoInicio) return antes.Inicio.Date;
        if (depois.Inicio.Date > antes.Inicio.Date) return antes.Inicio.Date;
        if (depois.Fim is { } novoFim && (antes.Fim is null || novoFim.Date < antes.Fim.Value.Date)) return novoFim.Date.AddDays(1);
        return null;
    }

    /// <summary>Os dois períodos se cruzam (Vigência Final vazia = indeterminada).</summary>
    public static bool PeriodosSeCruzam(DateTime inicioA, DateTime? fimA, DateTime inicioB, DateTime? fimB) =>
        (fimB is null || inicioA.Date <= fimB.Value.Date) && (fimA is null || inicioB.Date <= fimA.Value.Date);
}

/// <summary>Regras do Vínculo de Cliente (bloco B07 — CLI-04, CLI-05 e CLI-06).</summary>
public partial class VinculoCliente
{
    /// <summary>Justificativa: até 500 caracteres (obrigatória no encerramento).</summary>
    public const int JustificativaMaxLength = 500;

    /// <summary>Novo vínculo Ativo (campos já conferidos; datas sem hora; justificativa aparada, vazia = nula).</summary>
    public static VinculoCliente Create(int businessUnitId, int clienteId, int projetoId, int? contratoId, DateTime vigenciaInicial,
        DateTime? vigenciaFinal, string? justificativa = null) => new()
    {
        BusinessUnitId = businessUnitId,
        ClienteId = clienteId,
        ProjetoId = projetoId,
        ContratoId = contratoId,
        VigenciaInicial = vigenciaInicial.Date,
        VigenciaFinal = vigenciaFinal?.Date,
        Status = VinculoClienteStatus.Ativo,
        Justificativa = string.IsNullOrWhiteSpace(justificativa) ? null : justificativa.Trim(),
    };

    public bool IsAtivo => Status == VinculoClienteStatus.Ativo;

    /// <summary>A vigência atual (para as conferências da cobertura).</summary>
    public VinculoVigencia Vigencia => new(ProjetoId, ContratoId, VigenciaInicial, VigenciaFinal, EncerradoAntesDoInicio);

    /// <summary>Vigente na data (ver <see cref="VinculoVigencia.VigenteEm"/>).</summary>
    public bool VigenteEm(DateTime data) => Vigencia.VigenteEm(data);

    /// <summary>
    /// Duplicidade (CLI-04): outro vínculo do mesmo cliente com o mesmo Projeto e o mesmo Contrato (a ausência de Contrato conta como valor próprio)
    /// com vigência que se cruza, inclusive Encerrado. O "Encerrado antes do início" nunca entrou em vigor e não cruza nenhuma vigência.
    /// </summary>
    public bool CruzaCom(int clienteId, int projetoId, int? contratoId, DateTime inicio, DateTime? fim) =>
        !EncerradoAntesDoInicio && ClienteId == clienteId && ProjetoId == projetoId && ContratoId == contratoId
        && CoberturaDosCiclos.PeriodosSeCruzam(VigenciaInicial, VigenciaFinal, inicio, fim);

    /// <summary>Encerramento pela ação "Encerrar" (CLI-05): Encerrado, com a data de encerramento como Vigência Final.</summary>
    public void Encerrar(DateTime dataEncerramento, string justificativa)
    {
        Status = VinculoClienteStatus.Encerrado;
        VigenciaFinal = dataEncerramento.Date;
        Justificativa = justificativa;
    }

    /// <summary>
    /// Encerramento por efeito de outra operação — a inativação do cliente (CLI-06) e o encerramento ou cancelamento do Projeto (PRJ-03, pela regra da
    /// AJ-PRJ-01): o vínculo vigente fica com a Vigência Final na <paramref name="data"/>; o que ainda não começou, com a Final igual à Inicial e a marca
    /// "Encerrado antes do início"; o Ativo com a Final anterior à data fica com ela. O já Encerrado não muda (devolve falso).
    /// </summary>
    public bool EncerrarPorEfeito(DateTime data, string justificativa)
    {
        if (!IsAtivo) return false;
        var dia = data.Date;
        if (VigenciaInicial.Date > dia)
        {
            VigenciaFinal = VigenciaInicial.Date;
            EncerradoAntesDoInicio = true;
        }
        else if (VigenciaFinal is null || VigenciaFinal.Value.Date > dia)
        {
            VigenciaFinal = dia;
        }
        Status = VinculoClienteStatus.Encerrado;
        Justificativa = justificativa;
        return true;
    }
}
