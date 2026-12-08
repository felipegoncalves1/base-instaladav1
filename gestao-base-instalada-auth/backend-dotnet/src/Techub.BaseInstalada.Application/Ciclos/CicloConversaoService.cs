namespace Techub.BaseInstalada.Application.Ciclos;

/// <summary>Um ciclo do relatório da conversão do bloco B11 (sem dado pessoal: id, código, empresa, status e a data que importa).</summary>
public sealed record CicloConversaoItemDto(int CicloId, string CicloCodigo, int BusinessUnitId, string? CodigoEmpresa, string Status, DateTime? Data);

/// <summary>
/// Relatório da migração do bloco B11 (ABI-07 e ABI-13), em todas as empresas: o que ficou para regularização depois das conversões.
/// <list type="bullet">
/// <item><c>InativosNaoConvertidos</c>: ciclos ainda Inativos (só os com exclusão lógica — a migration converte os demais).</item>
/// <item><c>ConvertidosSemDataEncerramento</c>: Inativos convertidos em Encerrado sem data registrada da inativação (a data não foi inventada).</item>
/// <item><c>ExcluidosForaDeCancelado</c>: ciclos com exclusão lógica em outro status (não alterados).</item>
/// <item><c>CiclosEmAditivoSemContratoPai</c>: ciclos que ainda apontam para um Aditivo sem Contrato pai (convertidos quando o Contrato pai for informado).</item>
/// </list>
/// </summary>
public sealed record CicloConversaoRelatorioDto(
    DateTime? ConvertidoEm,
    IReadOnlyList<CicloConversaoItemDto> InativosNaoConvertidos,
    IReadOnlyList<CicloConversaoItemDto> ConvertidosSemDataEncerramento,
    IReadOnlyList<CicloConversaoItemDto> ExcluidosForaDeCancelado,
    IReadOnlyList<CicloConversaoItemDto> CiclosEmAditivoSemContratoPai);

/// <summary>Leitura do relatório da conversão do bloco B11 (todas as empresas, sem filtros).</summary>
public interface ICicloConversaoRepository
{
    Task<CicloConversaoRelatorioDto> RelatorioAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// <c>GET /api/v1/base-instalada/conversao/relatorio</c> (administrador global — bloco B11): o relatório da migração da ABI-07 (status legado Inativo e
/// exclusão lógica descontinuada) e da ABI-13 (ciclos no Aditivo). A conversão não tem pendência que a impeça — roda sempre na migration —, então o
/// relatório só lista o que ficou para regularização.
/// </summary>
public sealed class CicloConversaoService(ICicloConversaoRepository repository)
{
    public Task<CicloConversaoRelatorioDto> RelatorioAsync(CancellationToken cancellationToken = default) => repository.RelatorioAsync(cancellationToken);
}
