using Techub.BaseInstalada.Domain.Ciclos;

namespace Techub.BaseInstalada.Domain.Tests;

/// <summary>
/// Máquina de estados do ciclo (bloco B11, ABI-07 — a tabela de transições do OE, RN-BI-04; ABI-10 — campos obrigatórios por status de destino e
/// coerência das datas). As regras de antes que continuam (troca técnica, motivos, NF de devolução, campos do destino) seguem cobertas aqui.
/// </summary>
public sealed class CicloStateMachineTests
{
    private static readonly DateTime Hoje = new(2026, 11, 15);

    private static BaseInstaladaCiclo Ciclo(string status = CicloStatus.Pendente, Action<BaseInstaladaCiclo>? configure = null)
    {
        var c = new BaseInstaladaCiclo { AtivoId = 1, Status = status, CicloCodigo = "BI-2026-000001" };
        configure?.Invoke(c);
        return c;
    }

    private static void Completo(BaseInstaladaCiclo c)
    {
        c.ClienteId = 2;
        c.ProjetoId = 3;
        c.ContratoId = 4;
    }

    private static readonly PassagemContexto ComSerie = new("SN-1", Hoje);

    private static TransitionPayload Pedido(string? motivo = "motivo", DateTime? data = null) => new(motivo, "1", "<xml/>", data ?? Hoje);

    [Theory]
    // ABI-07 — fora da tabela: a mensagem única com os rótulos (inclusive os finais, o retrocesso e o legado Inativo).
    [InlineData("ATIVO", "CANCELADO", "A passagem de Ativo para Cancelado não é permitida.")]
    [InlineData("EM_PROCESSO_DEVOLUCAO", "CANCELADO", "A passagem de Em processo de devolução para Cancelado não é permitida.")]
    [InlineData("EM_PROCESSO_DEVOLUCAO", "ATIVO", "A passagem de Em processo de devolução para Ativo não é permitida.")]
    [InlineData("ATIVO", "PENDENTE", "A passagem de Ativo para Pendente não é permitida.")]
    [InlineData("DEVOLVIDO", "EM_PROCESSO_DEVOLUCAO", "A passagem de Devolvido para Em processo de devolução não é permitida.")]
    [InlineData("DEVOLVIDO", "CANCELADO", "A passagem de Devolvido para Cancelado não é permitida.")]
    [InlineData("CANCELADO", "ATIVO", "A passagem de Cancelado para Ativo não é permitida.")]
    [InlineData("ENCERRADO", "PENDENTE", "A passagem de Encerrado para Pendente não é permitida.")]
    [InlineData("INATIVO", "ENCERRADO", "A passagem de Inativo para Encerrado não é permitida.")]
    [InlineData("PENDENTE", "INATIVO", "A passagem de Pendente para Inativo não é permitida.")]
    [InlineData("PENDENTE", "QUALQUER", "A passagem de Pendente para QUALQUER não é permitida.")]
    [InlineData("ATIVO", "ATIVO", "A passagem de Ativo para Ativo não é permitida.")]
    // De e para Em movimentação: só pela Troca de Endereço.
    [InlineData("ATIVO", "EM_MOVIMENTACAO", "Use a Troca de Endereço")]
    [InlineData("EM_MOVIMENTACAO", "ENCERRADO", "Use a Troca de Endereço")]
    [InlineData("EM_MOVIMENTACAO", "EM_PROCESSO_DEVOLUCAO", "Use a Troca de Endereço")]
    [InlineData("EM_MOVIMENTACAO", "ATIVO", "Use a Troca de Endereço")]
    [InlineData("PENDENTE", "EM_MOVIMENTACAO", "A passagem de Pendente para Em movimentação não é permitida.")]
    public void Recusa_fora_da_tabela(string from, string to, string reason)
    {
        var result = CicloStateMachine.Validate(from, to, Ciclo(from, Completo), Pedido(), ComSerie);
        Assert.Equal(TransitionValidation.Fail(reason), result);
    }

    [Theory]
    [InlineData("PENDENTE", "EM_IMPLANTACAO")]
    [InlineData("PENDENTE", "ATIVO")]
    [InlineData("PENDENTE", "EM_PROCESSO_DEVOLUCAO")]
    [InlineData("PENDENTE", "DEVOLVIDO")]
    [InlineData("PENDENTE", "ENCERRADO")]
    [InlineData("PENDENTE", "CANCELADO")]
    [InlineData("EM_IMPLANTACAO", "ATIVO")]
    [InlineData("EM_IMPLANTACAO", "EM_PROCESSO_DEVOLUCAO")]
    [InlineData("EM_IMPLANTACAO", "DEVOLVIDO")]
    [InlineData("EM_IMPLANTACAO", "ENCERRADO")]
    [InlineData("EM_IMPLANTACAO", "CANCELADO")]
    [InlineData("ATIVO", "EM_PROCESSO_DEVOLUCAO")]
    [InlineData("ATIVO", "DEVOLVIDO")]
    [InlineData("ATIVO", "ENCERRADO")]
    [InlineData("EM_PROCESSO_DEVOLUCAO", "DEVOLVIDO")]
    [InlineData("EM_PROCESSO_DEVOLUCAO", "ENCERRADO")]
    [InlineData("DEVOLVIDO", "ENCERRADO")]
    public void Aceita_as_passagens_da_tabela(string from, string to)
    {
        Assert.True(CicloStateMachine.Validate(from, to, Ciclo(from, Completo), Pedido(), ComSerie).Valid);
        Assert.True(CicloStateMachine.CanTransition(from, to));
    }

    [Fact]
    public void Modos_e_permissao_da_tabela()
    {
        Assert.Equal(PassagemModo.TrocaDeEndereco, CicloStateMachine.Modo("ATIVO", "EM_MOVIMENTACAO"));
        Assert.Equal(PassagemModo.Sistema, CicloStateMachine.Modo("EM_PROCESSO_DEVOLUCAO", "ATIVO"));
        Assert.Null(CicloStateMachine.Modo("ATIVO", "CANCELADO"));
        Assert.True(CicloStateMachine.ExigeExcluir("CANCELADO"));
        Assert.False(CicloStateMachine.ExigeExcluir("ENCERRADO"));
        Assert.Empty(CicloStateMachine.AllowedTransitions("EM_MOVIMENTACAO")); // nada pela passagem genérica
        Assert.DoesNotContain("INATIVO", CicloStatus.Todos);
        Assert.Contains("EM_MOVIMENTACAO", CicloStatus.Todos);
        Assert.Equal(["PENDENTE", "EM_IMPLANTACAO", "ATIVO"], CicloStatus.Cadastro);
    }

    [Fact]
    public void Campos_obrigatorios_por_status_de_destino_todos_de_uma_vez()
    {
        // ABI-10: Pendente e Em implantação exigem Ativo e Projeto (em Em implantação, a loja não é exigida).
        Assert.Equal("Projeto é obrigatório para Em implantação.",
            CicloStateMachine.Validate("PENDENTE", "EM_IMPLANTACAO", Ciclo(), Pedido(), ComSerie).Reason);
        Assert.True(CicloStateMachine.Validate("PENDENTE", "EM_IMPLANTACAO", Ciclo(configure: c => c.ProjetoId = 3), Pedido(), ComSerie).Valid);

        // Ativo: loja, Projeto, Contrato, Data de Implantação e o número de série do Ativo — todos de uma vez.
        var semNada = CicloStateMachine.Validate("EM_IMPLANTACAO", "ATIVO", Ciclo("EM_IMPLANTACAO"),
            new TransitionPayload(null, null, null, null), new PassagemContexto(null, Hoje));
        Assert.Equal(["ativo_id", "cliente_id", "projeto_id", "contrato_id", "data_evento"], semNada.Erros!.Select(e => e.Campo));
        Assert.Equal("Número de série do Ativo é obrigatório para Ativo. Cliente (loja) é obrigatório para Ativo. Projeto é obrigatório para Ativo. " +
                     "Contrato é obrigatório para Ativo. Data de Implantação é obrigatória para Ativo.", semNada.Reason);

        var semContrato = Ciclo("EM_IMPLANTACAO", c => { Completo(c); c.ContratoId = null; });
        Assert.Equal("Contrato é obrigatório para Ativo.", CicloStateMachine.Validate("EM_IMPLANTACAO", "ATIVO", semContrato, Pedido(), ComSerie).Reason);

        // Devolvido: número e XML da NF de devolução vêm do pedido (mesmo com os do ciclo preenchidos) e o motivo.
        var comNfNoCiclo = Ciclo("ATIVO", c => { c.NfDevolucaoNumero = "9"; c.NfDevolucaoXml = "<x/>"; c.MotivoDevolucao = "m"; });
        Assert.Equal("Número da NF de devolução é obrigatório para Devolvido. XML da NF de devolução é obrigatório para Devolvido.",
            CicloStateMachine.Validate("ATIVO", "DEVOLVIDO", comNfNoCiclo, new TransitionPayload("m", null, "", Hoje), ComSerie).Reason);
    }

    [Fact]
    public void Troca_tecnica_e_motivos()
    {
        var troca = Ciclo(configure: c => { Completo(c); c.TrocaTecnica = true; });
        Assert.Equal(CicloStateMachine.TrocaTecnicaSemSubstituido, CicloStateMachine.Validate("PENDENTE", "ATIVO", troca, Pedido(), ComSerie).Reason);
        troca.CicloSubstitutoId = 9;
        Assert.True(CicloStateMachine.Validate("PENDENTE", "ATIVO", troca, Pedido(), ComSerie).Valid);

        var implantacao = Ciclo("EM_IMPLANTACAO", Completo);
        Assert.Equal("Informe o motivo do cancelamento.", CicloStateMachine.Validate("EM_IMPLANTACAO", "CANCELADO", implantacao, Pedido("  ")).Reason);
        var ativo = Ciclo("ATIVO", Completo);
        Assert.Equal("Informe o motivo do encerramento.", CicloStateMachine.Validate("ATIVO", "ENCERRADO", ativo, Pedido(null)).Reason);
        Assert.Equal("Informe o motivo da solicitação de devolução.", CicloStateMachine.Validate("ATIVO", "EM_PROCESSO_DEVOLUCAO", ativo, Pedido(null)).Reason);
        Assert.Equal("Informe o motivo da devolução.", CicloStateMachine.Validate("ATIVO", "DEVOLVIDO", ativo, Pedido(null)).Reason);
        implantacao.MotivoCancelamento = "do ciclo";
        Assert.True(CicloStateMachine.Validate("EM_IMPLANTACAO", "CANCELADO", implantacao, Pedido("")).Valid); // motivo vazio cai no do ciclo
    }

    [Fact]
    public void Datas_coerentes_e_nao_futuras()
    {
        var comEnvio = Ciclo("EM_IMPLANTACAO", c => { Completo(c); c.DataNfSaida = new DateTime(2026, 11, 10); });
        Assert.Equal(CicloDatas.ImplantacaoAntesDoEnvio,
            CicloStateMachine.Validate("EM_IMPLANTACAO", "ATIVO", comEnvio, Pedido(data: new DateTime(2026, 11, 9)), ComSerie).Reason);
        Assert.Equal("A Data de Implantação não pode ser futura.",
            CicloStateMachine.Validate("EM_IMPLANTACAO", "ATIVO", comEnvio, Pedido(data: Hoje.AddDays(1)), ComSerie).Reason);
        Assert.True(CicloStateMachine.Validate("EM_IMPLANTACAO", "ATIVO", comEnvio, Pedido(data: new DateTime(2026, 11, 10)), ComSerie).Valid);

        var implantado = Ciclo("ATIVO", c => { Completo(c); c.DataAtivacao = new DateTime(2026, 3, 1); });
        Assert.Equal(CicloDatas.SaidaAntesDaImplantacao,
            CicloStateMachine.Validate("ATIVO", "DEVOLVIDO", implantado, Pedido(data: new DateTime(2026, 2, 28)), ComSerie).Reason);
        Assert.Equal("A Data de Devolução não pode ser futura.",
            CicloStateMachine.Validate("ATIVO", "DEVOLVIDO", implantado, Pedido(data: Hoje.AddDays(2)), ComSerie).Reason);
        Assert.Equal("A data do encerramento não pode ser futura.",
            CicloStateMachine.Validate("ATIVO", "ENCERRADO", implantado, Pedido(data: Hoje.AddDays(2)), ComSerie).Reason);

        Assert.True(CicloDatas.Incoerentes(new DateTime(2026, 11, 10), new DateTime(2026, 11, 9), null, null, Hoje));
        Assert.True(CicloDatas.Incoerentes(null, new DateTime(2026, 3, 1), new DateTime(2026, 2, 1), null, Hoje));
        Assert.True(CicloDatas.Incoerentes(null, null, null, Hoje.AddDays(1), Hoje));
        Assert.False(CicloDatas.Incoerentes(new DateTime(2026, 1, 1), new DateTime(2026, 1, 2), new DateTime(2026, 2, 1), null, Hoje));
    }

    [Fact]
    public void Proximas_transicoes_da_tabela_sem_os_campos_do_pedido()
    {
        // ABI-07: do Ativo, Em processo de devolução, Devolvido e Encerrado — sem Cancelado e sem Em movimentação.
        var ativo = CicloStateMachine.NextTransitions("ATIVO", Ciclo("ATIVO", Completo), ComSerie);
        Assert.Equal(["EM_PROCESSO_DEVOLUCAO", "DEVOLVIDO", "ENCERRADO"], ativo.Select(n => n.Status));
        Assert.All(ativo, n => Assert.True(n.Enabled)); // motivo, NF e datas vêm no pedido

        var pendente = CicloStateMachine.NextTransitions("PENDENTE", Ciclo(configure: c => c.ProjetoId = 3), ComSerie);
        Assert.Equal(["EM_IMPLANTACAO", "ATIVO", "EM_PROCESSO_DEVOLUCAO", "DEVOLVIDO", "ENCERRADO", "CANCELADO"], pendente.Select(n => n.Status));
        var paraAtivo = pendente.Single(n => n.Status == "ATIVO");
        Assert.False(paraAtivo.Enabled);
        Assert.Equal("Cliente (loja) é obrigatório para Ativo. Contrato é obrigatório para Ativo.", paraAtivo.Reason);
        Assert.Equal(["Ativo", "Número de série do Ativo", "Cliente (loja)", "Projeto", "Contrato", "Data de Implantação"], paraAtivo.Requires);
        Assert.Empty(CicloStateMachine.NextTransitions("CANCELADO", Ciclo("CANCELADO")));
        Assert.Empty(CicloStateMachine.NextTransitions("EM_MOVIMENTACAO", Ciclo("EM_MOVIMENTACAO")));
    }

    [Fact]
    public void Situacao_e_campos_do_destino()
    {
        Assert.Equal(["ENCERRADO", "ENCERRADO", "ENCERRADO", "ATIVO", "ATIVO", "ATIVO"],
            new[] { "ENCERRADO", "CANCELADO", "INATIVO", "DEVOLVIDO", "PENDENTE", "EM_MOVIMENTACAO" }.Select(CicloStateMachine.SituacaoOf));

        var c = Ciclo("DEVOLVIDO", cc => cc.DataInicio = new DateTime(2026, 1, 1));
        var dia = new DateTime(2026, 6, 10);
        var agora = new DateTime(2026, 6, 10, 14, 30, 0);
        CicloStateMachine.Apply(c, "ENCERRADO", "fim", "", dia, agora, 7);
        Assert.Equal(("ENCERRADO", "ENCERRADO", dia, dia, "fim"), (c.Status, c.Situacao, c.DataEncerramento!.Value, c.DataFim!.Value, c.MotivoEncerramento));
        Assert.Equal((agora, 7, (string?)null), (c.UltimoStatusEm!.Value, c.UltimoStatusPor!.Value, c.JustificativaTransicao));

        // ABI-07: o cancelamento é passagem de status (com a data de fim), sem exclusão lógica.
        var pendente = Ciclo();
        CicloStateMachine.Apply(pendente, "CANCELADO", "desistência", null, dia, agora, 7);
        Assert.Equal(("CANCELADO", "ENCERRADO", dia, dia, "desistência", (DateTime?)null),
            (pendente.Status, pendente.Situacao, pendente.DataCancelamento!.Value, pendente.DataFim!.Value, pendente.MotivoCancelamento, pendente.DeletedAt));

        // ABI-10: no Ativo, a data é a Data de Implantação informada.
        var implantando = Ciclo("EM_IMPLANTACAO");
        CicloStateMachine.Apply(implantando, "ATIVO", null, null, new DateTime(2026, 6, 3), agora, 7);
        Assert.Equal(new DateTime(2026, 6, 3), implantando.DataAtivacao);

        var devolvido = Ciclo("EM_PROCESSO_DEVOLUCAO");
        var nfAplicada = false;
        CicloStateMachine.Apply(devolvido, "DEVOLVIDO", null, "j", dia, agora, 7, _ => nfAplicada = true);
        Assert.Equal((dia, (string?)null, "j", true), (devolvido.DataDevolucao!.Value, devolvido.MotivoDevolucao, devolvido.JustificativaTransicao, nfAplicada));
    }

    [Fact]
    public void Codigo_do_ciclo_no_formato_do_Node()
    {
        Assert.Equal("BI-2026-000042", BaseInstaladaCiclo.FormatCodigo(2026, 42));
        Assert.Equal("BI-2027-1234567", BaseInstaladaCiclo.FormatCodigo(2027, 1234567)); // padStart não corta
    }

    // ── Bloco B12: o modo de cada passagem (ABI-08 e ABI-17) ─────────────────────────────────────────────────────────────

    [Theory]
    // A passagem só é aceita no modo dela: a Troca de Endereço faz as de e para Em movimentação; o sistema, a volta do substituído na desistência.
    [InlineData("ATIVO", "EM_MOVIMENTACAO", PassagemModo.TrocaDeEndereco, true)]
    [InlineData("EM_MOVIMENTACAO", "ENCERRADO", PassagemModo.TrocaDeEndereco, true)]
    [InlineData("EM_MOVIMENTACAO", "EM_PROCESSO_DEVOLUCAO", PassagemModo.TrocaDeEndereco, true)]
    [InlineData("EM_MOVIMENTACAO", "ATIVO", PassagemModo.TrocaDeEndereco, true)]
    [InlineData("EM_PROCESSO_DEVOLUCAO", "ATIVO", PassagemModo.Sistema, true)]
    [InlineData("EM_PROCESSO_DEVOLUCAO", "ATIVO", PassagemModo.TrocaDeEndereco, false)]
    [InlineData("EM_MOVIMENTACAO", "ATIVO", PassagemModo.Sistema, false)]
    [InlineData("ATIVO", "EM_PROCESSO_DEVOLUCAO", PassagemModo.TrocaDeEndereco, false)]
    [InlineData("ATIVO", "CANCELADO", PassagemModo.Sistema, false)]
    public void B12_passagem_aceita_so_no_modo_dela(string from, string to, PassagemModo modo, bool aceita)
    {
        var result = CicloStateMachine.Validate(from, to, Ciclo(from, Completo), Pedido(), ComSerie, modo);
        Assert.Equal(aceita, result.Valid);
        if (!aceita) Assert.Equal(CicloStateMachine.NaoPermitida(from, to), result.Reason);
    }

    [Fact]
    public void B12_volta_a_Ativo_das_desistencias_nao_confere_os_campos_do_Ativo_e_as_demais_conferem()
    {
        // O ciclo volta ao status que já tinha: sem a Data de Implantação no pedido, sem loja e sem número de série, a volta é aceita.
        var semNada = Ciclo(CicloStatus.EmMovimentacao);
        Assert.True(CicloStateMachine.Validate(CicloStatus.EmMovimentacao, CicloStatus.Ativo, semNada, new TransitionPayload(null, null, null),
            new PassagemContexto(null, Hoje), PassagemModo.TrocaDeEndereco).Valid);
        Assert.True(CicloStateMachine.Validate(CicloStatus.EmProcessoDevolucao, CicloStatus.Ativo, Ciclo(CicloStatus.EmProcessoDevolucao),
            new TransitionPayload(null, null, null), null, PassagemModo.Sistema).Valid);
        // A conversão em devolução e a conclusão continuam exigindo o motivo e conferindo a data.
        var semMotivo = CicloStateMachine.Validate(CicloStatus.EmMovimentacao, CicloStatus.EmProcessoDevolucao, semNada, Pedido(motivo: null), ComSerie,
            PassagemModo.TrocaDeEndereco);
        Assert.Equal(CicloStateMachine.MotivoSolicitacaoDevolucao, semMotivo.Reason);
        var implantada = Ciclo(CicloStatus.EmMovimentacao, c => c.DataAtivacao = new DateTime(2026, 6, 1));
        var antes = CicloStateMachine.Validate(CicloStatus.EmMovimentacao, CicloStatus.Encerrado, implantada, Pedido(data: new DateTime(2026, 5, 1)), ComSerie,
            PassagemModo.TrocaDeEndereco);
        Assert.Equal(CicloDatas.SaidaAntesDaImplantacao, antes.Reason);
    }

    [Fact]
    public void B12_datas_e_valores_das_movimentacoes()
    {
        var implantacao = new DateTime(2026, 3, 1);
        Assert.Empty(CicloDatas.Movimentacao(new DateTime(2026, 11, 10), "Data de Saída da Localidade de Origem", implantacao, Hoje));
        Assert.Equal(["A Data de Saída da Localidade de Origem não pode ser anterior à Data de Implantação."],
            CicloDatas.Movimentacao(new DateTime(2026, 2, 28), "Data de Saída da Localidade de Origem", implantacao, Hoje));
        Assert.Equal(["A data efetiva da mudança não pode ser futura."], CicloDatas.Movimentacao(Hoje.AddDays(1), "data efetiva da mudança", null, Hoje));
        Assert.Equal(["Troca de Endereço", "Devolução com ciclo novo", "Mudança de Contrato", "Mudança de Projeto"],
            CicloMotivoMovimentacao.Todos.Select(CicloMotivoMovimentacao.Label));
        Assert.True(CicloMovimentacao.PassagemDoDestinoPermitida(CicloStatus.EmImplantacao));
        Assert.True(CicloMovimentacao.PassagemDoDestinoPermitida(CicloStatus.Ativo));
        Assert.False(CicloMovimentacao.PassagemDoDestinoPermitida(CicloStatus.Cancelado));
        Assert.False(CicloMovimentacao.PassagemDoDestinoPermitida(CicloStatus.Encerrado));
        // A passagem genérica continua recusando as da Troca de Endereço e a do sistema.
        Assert.Equal(CicloStateMachine.UseTrocaDeEndereco,
            CicloStateMachine.Validate(CicloStatus.EmMovimentacao, CicloStatus.Ativo, Ciclo(CicloStatus.EmMovimentacao, Completo), Pedido(), ComSerie).Reason);
    }
}
