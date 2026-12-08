using Techub.BaseInstalada.Application.Abstractions;

namespace Techub.BaseInstalada.Application.Auditoria;

/// <summary>
/// Trilha adiada até o fim de uma transação externa (bloco B14 — ABI-04): a confirmação de uma Solicitação de Conciliação chama as operações da
/// aplicação (inclusão de ciclo, passagem de status, troca técnica, cadastros…) dentro de uma transação só; cada operação grava a sua trilha
/// (<see cref="IAuditTrail"/>, contexto próprio, fora da transação) logo depois de gravar. Com o adiamento ligado, a trilha guarda os registros
/// (montados na hora: autor, IP, ids da requisição e a hora) e grava só no fim — todos, quando a transação é confirmada; só os de erro (tentativas e
/// negações), quando ela é desfeita. Assim a trilha não registra uma operação que não aconteceu. Escopo da requisição.
/// </summary>
public sealed class TrilhaAdiada
{
    private List<(string Resultado, Func<CancellationToken, Task> Gravar)>? _pendentes;

    /// <summary>A trilha está sendo adiada (dentro da transação externa)?</summary>
    public bool Adiando => _pendentes is not null;

    /// <summary>Liga o adiamento (no começo da transação externa).</summary>
    public void Iniciar() => _pendentes = [];

    /// <summary>Guarda a gravação de um registro (o resultado decide se ele fica quando a transação é desfeita).</summary>
    public void Adiar(string resultado, Func<CancellationToken, Task> gravar) => (_pendentes ?? throw new InvalidOperationException(
        "Adiamento da trilha não iniciado.")).Add((resultado, gravar));

    /// <summary>Desliga o adiamento e grava: todos os registros (<paramref name="confirmada"/>) ou só os de erro (transação desfeita).</summary>
    public async Task ConcluirAsync(bool confirmada, CancellationToken cancellationToken = default)
    {
        var pendentes = _pendentes ?? [];
        _pendentes = null;
        foreach (var (resultado, gravar) in pendentes)
            if (confirmada || resultado == AuditResult.Error) await gravar(cancellationToken);
    }
}
