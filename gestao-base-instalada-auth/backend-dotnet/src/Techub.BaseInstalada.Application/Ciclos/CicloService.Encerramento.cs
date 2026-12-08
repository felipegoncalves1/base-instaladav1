using System.Globalization;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Ciclos;

public sealed partial class CicloService
{
    /// <summary>
    /// POST /api/v1/base-instalada/:id/encerrar. Bloco B11 (ABI-07): a rota faz a <b>passagem para Encerrado</b> pela máquina de estados (a mesma da
    /// transição genérica: tabela, histórico de status, evento <c>ciclo.encerrado</c> com o estado operacional e a versão nova, e a trilha
    /// <c>encerramento_ciclo</c> com as chaves de antes). O status final, se vier, precisa ser ENCERRADO — Inativo (legado), Devolvido e Cancelado
    /// são recusados ("Status de encerramento inválido. Use: ENCERRADO."): a devolução é a passagem a Devolvido; o cancelamento, a exclusão. Motivo
    /// obrigatório, aparado e com até 500 caracteres; data do encerramento = hoje (São Paulo). Bloco B10 (ABI-14): confere a versão carregada.
    /// </summary>
    public async Task<Result> EncerrarAsync(int id, EncerrarCicloInput input, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrEmpty(input.StatusFinal) && !CicloStatus.FinaisEncerramento.Contains(input.StatusFinal))
            return Error.Validation(CicloMessages.StatusEncerramentoInvalido);

        var ciclo = await repository.GetAsync(id, cancellationToken);
        if (ciclo is null) return Error.NotFound(CicloMessages.NotFound);
        if (ciclo.Situacao == CicloSituacao.Encerrado) return Error.Validation(CicloMessages.JaEncerrado);
        if (await ForaDoContextoAsync(ciclo.ProjetoId, cancellationToken) is { } negado) return negado;
        if (await ConferirVersaoAsync(ciclo, input.Version, cancellationToken) is { } alterado) return alterado;
        // Bloco B12 (ABI-08): o encerramento da origem Em movimentação é a conclusão da Troca de Endereço — exige o destino Ativo e grava o motivo "Troca de
        // Endereço" (o motivo digitado não substitui o da operação), com o evento ciclo.troca_endereco_concluida.
        if (ciclo.Status == CicloStatus.EmMovimentacao)
        {
            var concluida = await ConcluirTrocaEnderecoAsync(id, new EtapaTrocaEnderecoInput { Observacao = input.Observacao.Value, Version = input.Version },
                cancellationToken);
            return concluida.IsFailure ? concluida.Error! : Result.Success();
        }
        var motivo = NodeCompat.JsTrim(input.MotivoEncerramento ?? string.Empty);
        if (motivo.Length == 0) return Error.Validation(CicloMessages.MotivoEncerramentoObrigatorio);
        if (motivo.Length > CicloMessages.MotivoEncerramentoMax)
            return Error.Validation(CicloMessages.MotivoEncerramentoLongo, "motivoEncerramento");

        var antes = new AuditValues
        {
            ["status"] = ciclo.Status,
            ["situacao"] = ciclo.Situacao,
            ["data_fim"] = ciclo.DataFim is { } fim ? NodeCompat.ToIsoUtc(fim, clock.UtcOffset) : null,
        };
        var observacao = input.Observacao.Value;
        var passou = await PassarAsync(ciclo, new PedidoDePassagem(CicloStatus.Encerrado, new Optional<string?>(motivo), null, default, null,
            RotaDaPassagem.Encerramento)
        {
            AoGravar = c =>
            {
                if (!string.IsNullOrEmpty(observacao)) c.Observacao = observacao;
            },
        }, input.Version, cancellationToken);
        if (passou.IsFailure) return passou.Error!;

        var depois = new AuditValues
        {
            ["status"] = CicloStatus.Encerrado,
            ["situacao"] = CicloSituacao.Encerrado,
            ["data_fim"] = passou.Value.DataFim?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["motivo_encerramento"] = motivo,
        };
        // `observacao: payload.observacao`: ausente = chave omitida (undefined).
        if (input.Observacao.HasValue) depois["observacao"] = observacao;
        await audit.SuccessAsync("encerramento_ciclo", Entity, id, antes, depois, cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// DELETE /api/v1/base-instalada/:id. Bloco B11 (ABI-07): o cancelamento é a <b>passagem para Cancelado</b> pela máquina de estados — só de Pendente
    /// e Em implantação (de Ativo em diante, "A passagem de {status} para Cancelado não é permitida."; depois de Ativo, o ciclo é encerrado), com o
    /// motivo obrigatório (até 500), o histórico de status, o evento <c>ciclo.cancelado</c> e a trilha <c>cancelamento_ciclo</c>. <b>Não há mais
    /// exclusão lógica de ciclo</b>: o ciclo cancelado continua na consulta. Bloco B10 (ABI-14): confere a versão carregada.
    /// </summary>
    public async Task<Result> CancelarAsync(int id, CancelarCicloInput input, CancellationToken cancellationToken = default)
    {
        var ciclo = await repository.GetAsync(id, cancellationToken);
        if (ciclo is null) return Error.NotFound(CicloMessages.NotFound);
        if (ciclo.Situacao == CicloSituacao.Encerrado) return Error.Validation(CicloMessages.EncerradoNaoCancela);
        if (await ForaDoContextoAsync(ciclo.ProjetoId, cancellationToken) is { } negado) return negado;
        if (await ConferirVersaoAsync(ciclo, input.Version, cancellationToken) is { } alterado) return alterado;
        var motivo = NodeCompat.JsTrim(input.Motivo ?? string.Empty);
        if (motivo.Length == 0 && CicloStateMachine.CanTransition(ciclo.Status, CicloStatus.Cancelado))
            return Error.Validation(CicloStateMachine.MotivoCancelamento, "motivo");
        if (motivo.Length > CicloMessages.MotivoCancelamentoMax) return Error.Validation(CicloMessages.MotivoCancelamentoLongo, "motivo");

        var passou = await PassarAsync(ciclo, new PedidoDePassagem(CicloStatus.Cancelado, new Optional<string?>(motivo), null, default, null,
            RotaDaPassagem.Cancelamento), input.Version, cancellationToken);
        return passou.IsFailure ? passou.Error! : Result.Success();
    }
}
