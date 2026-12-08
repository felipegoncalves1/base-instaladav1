using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Contratos;

/// <summary>Situações do contrato (<c>contratos.status</c>).</summary>
public static class ContratoStatus
{
    public const string Ativo = "ATIVO";
    public const string Inativo = "INATIVO";
    public const string Encerrado = "ENCERRADO";
    public const string Cancelado = "CANCELADO";

    public static readonly IReadOnlyList<string> All = [Ativo, Inativo, Encerrado, Cancelado];

    public static bool IsValid(string? status) => status is not null && All.Contains(status);

    /// <summary>Rótulo da situação nas mensagens (bloco B07 — CLI-04: "O Contrato {número} está {situação}...").</summary>
    public static string Label(string? status) => status switch
    {
        Ativo => "Ativo",
        Inativo => "Inativo",
        Encerrado => "Encerrado",
        Cancelado => "Cancelado",
        _ => status ?? string.Empty,
    };
}

/// <summary>Tipos de contrato (<c>contratos.tipo</c>).</summary>
public static class ContratoTipo
{
    public const string Contrato = "CONTRATO";
    public const string Aditivo = "ADITIVO";

    public static readonly IReadOnlyList<string> All = [Contrato, Aditivo];

    public static bool IsValid(string? tipo) => tipo is not null && All.Contains(tipo);
}

/// <summary>Regras do contrato (ContratosService do Node).</summary>
public partial class Contrato
{
    /// <summary>
    /// Novo contrato do projeto: número e tipo já validados (aparados; tipo em maiúsculas); descrição aparada (vazia = nula);
    /// situação inválida ou ausente vira ATIVO (o Node não recusa na inclusão).
    /// </summary>
    public static Contrato Create(int businessUnitId, int projetoId, string numero, string tipo, string? descricao,
        DateTime? dataInicio, DateTime? dataFim, string? status) => new()
    {
        BusinessUnitId = businessUnitId,
        ProjetoId = projetoId,
        NumeroContrato = numero,
        Tipo = tipo,
        Descricao = string.IsNullOrWhiteSpace(descricao) ? null : descricao.Trim(),
        DataInicio = dataInicio,
        DataFim = dataFim,
        Status = ContratoStatus.IsValid(status) ? status! : ContratoStatus.Ativo,
    };

    /// <summary>Cancelamento = exclusão lógica: situação CANCELADO e <c>deleted_at</c> (deleteContrato do Node).</summary>
    public void Cancelar(DateTime now)
    {
        Status = ContratoStatus.Cancelado;
        this.MarkAsDeleted(now);
    }
}
