namespace Techub.BaseInstalada.Application.Ciclos;

/// <summary>
/// Número do código do ciclo (<c>BI-AAAA-NNNNNN</c>). Decisão do usuário (ADR-014): uma regra só para o cadastro manual e a
/// integração, sem reiniciar por ano e sem travar a tabela — no SQL Server, a SEQUENCE <c>dbo.seq_base_instalada_ciclo_codigo</c>
/// (<c>NEXT VALUE FOR</c>), no lugar do "maior sufixo + 1" com <c>FOR UPDATE</c> do Node. Os testes (EF InMemory, sem SEQUENCE)
/// usam uma implementação própria.
/// </summary>
public interface ICicloCodigoGenerator
{
    /// <summary>Próximo número (nunca repete; um número pode ficar sem uso se a gravação desfizer).</summary>
    Task<long> NextNumberAsync(CancellationToken cancellationToken = default);
}
