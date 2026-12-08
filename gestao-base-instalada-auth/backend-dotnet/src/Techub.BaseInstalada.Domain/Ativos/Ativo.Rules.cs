using System.Text.RegularExpressions;

namespace Techub.BaseInstalada.Domain.Ativos;

/// <summary>
/// Situações do ativo (<c>ativos.status</c>). Bloco B10 (ABI-12, D-004 Q-006): só <see cref="Ativo"/> e <see cref="Baixado"/>. As antigas (INATIVO,
/// EM_MANUTENCAO, DESCARTADO) existem só nos dados ainda não convertidos (<see cref="Legados"/>): a conversão leva INATIVO e DESCARTADO a Baixado e
/// EM_MANUTENCAO a Ativo, com a manutenção no status operacional do ciclo vigente.
/// </summary>
public static class AtivoStatus
{
    public const string Ativo = "ATIVO";
    public const string Baixado = "BAIXADO";
    public const string Inativo = "INATIVO";
    public const string EmManutencao = "EM_MANUTENCAO";
    public const string Descartado = "DESCARTADO";

    /// <summary>As situações aceitas (formulário, rota, importação), na ordem da mensagem.</summary>
    public static readonly IReadOnlyList<string> All = [Ativo, Baixado];

    /// <summary>As situações antigas, convertidas pela ABI-12.</summary>
    public static readonly IReadOnlyList<string> Legados = [Inativo, EmManutencao, Descartado];

    public static bool IsValid(string? status) => status is not null && All.Contains(status);
}

/// <summary>Regras do ativo (AtivosService do Node; bloco B10 — ABI-12).</summary>
public partial class Ativo
{
    /// <summary>Número de série: até 100 caracteres (ABI-12; a coluna continua com 120 — a regra é da aplicação e do CHECK sem verificação dos antigos).</summary>
    public const int NumeroSerieMaxLength = 100;

    /// <summary>
    /// Fabricante, tecnologia e tipo vêm do modelo (fonte da verdade): os ids do corpo são ignorados, como no Node.
    /// </summary>
    public void AplicarModelo(int modeloId, int fabricanteId, int? tecnologiaId, int tipoAtivoId)
    {
        ModeloId = modeloId;
        FabricanteId = fabricanteId;
        TecnologiaId = tecnologiaId;
        TipoAtivoId = tipoAtivoId;
    }

    /// <summary>Baixa por situação (ABI-12): só a situação muda — o ativo continua na lista (antes, a baixa era exclusão lógica).</summary>
    public void Baixar() => Status = AtivoStatus.Baixado;

    /// <summary>Reversão da baixa (ABI-12 [proposta]): o Ativo Baixado volta a Ativo.</summary>
    public void ReverterBaixa() => Status = AtivoStatus.Ativo;

    /// <summary>O <c>(x || '').trim() || null</c> do Node.</summary>
    public static string? TextoOuNulo(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>
    /// Número de série normalizado (ABI-12): sem espaços nas pontas, em maiúsculas e com espaços simples ("  abc   123 " → "ABC 123"); vazio = nulo. A
    /// unicidade na empresa é conferida nesta forma. Só o caractere espaço (como o <c>LTRIM</c>/<c>RTRIM</c>/<c>REPLACE</c> da conversão em SQL, a
    /// mesma decisão do nome normalizado do catálogo no B05).
    /// </summary>
    public static string? NormalizarNumeroSerie(string? value)
    {
        var aparado = value?.Trim(' ');
        if (string.IsNullOrEmpty(aparado)) return null;
        return EspacosRepetidos().Replace(aparado, " ").ToUpperInvariant();
    }

    [GeneratedRegex(" {2,}")]
    private static partial Regex EspacosRepetidos();
}
