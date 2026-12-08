using Techub.BaseInstalada.Application.EstadoDiario;
using Techub.BaseInstalada.Application.PendenciasIntegracao;
using Techub.BaseInstalada.Application.SolicitacoesOe;
using Techub.BaseInstalada.Domain.EstadoDiario;
using Techub.BaseInstalada.Domain.SolicitacoesOe;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Bloco B15: as regras puras do pedido de correção (ABI-05), da entrega dos lotes e da situação da execução do estado diário (ABI-15) e da leitura do
/// registro do recebimento recusado (ABI-16).
/// </summary>
public sealed class EstadoDiarioPendenciasB15Tests
{
    [Theory]
    [InlineData(SolicitacaoOeSituacao.EmReanalise, true)]
    [InlineData(SolicitacaoOeSituacao.AguardandoAnalise, false)]
    [InlineData(SolicitacaoOeSituacao.AguardandoCorrecaoOe, false)]
    [InlineData(SolicitacaoOeSituacao.Confirmada, false)]
    [InlineData(SolicitacaoOeSituacao.ConflitoVersao, false)]
    public void Pedido_de_correcao_so_Em_reanalise(string situacao, bool pode) =>
        Assert.Equal(pode, SolicitacaoOeDecisao.PodePedirCorrecao(situacao));

    [Fact]
    public void O_pedido_de_correcao_e_resposta_ao_OE_e_tem_o_indicador_da_versao_corrigida()
    {
        Assert.True(SolicitacaoOeEventos.EhResposta(SolicitacaoOeEventos.CorrecaoSolicitada));
        Assert.Equal("Nova versão após correção", SolicitacaoOeIndicador.Label(SolicitacaoOeIndicador.NovaVersaoAposCorrecao));
        Assert.True(SolicitacaoOeIndicador.IsValid(SolicitacaoOeIndicador.NovaVersaoAposCorrecao));
    }

    [Theory]
    [InlineData(EstadoDiarioEntrega.AguardandoEntrega, true, EstadoDiarioEntrega.Entregue)]
    [InlineData(EstadoDiarioEntrega.FalhaEntrega, true, EstadoDiarioEntrega.Entregue)] // o lote com falha reenviado e entregue
    [InlineData(EstadoDiarioEntrega.Entregue, true, null)]
    [InlineData(EstadoDiarioEntrega.AguardandoEntrega, false, EstadoDiarioEntrega.FalhaEntrega)]
    [InlineData(EstadoDiarioEntrega.Entregue, false, null)] // outra assinatura já recebeu: não volta atrás
    [InlineData(EstadoDiarioEntrega.FalhaEntrega, false, null)]
    public void Entrega_do_lote(string atual, bool entregue, string? nova) => Assert.Equal(nova, EstadoDiarioEntrega.DepoisDaEntrega(atual, entregue));

    [Theory]
    [InlineData(EstadoDiarioSituacao.Concluida, 1, EstadoDiarioSituacao.ConcluidaComFalhas)]
    [InlineData(EstadoDiarioSituacao.ConcluidaComFalhas, 0, EstadoDiarioSituacao.Concluida)]
    [InlineData(EstadoDiarioSituacao.Concluida, 0, EstadoDiarioSituacao.Concluida)]
    [InlineData(EstadoDiarioSituacao.EmAndamento, 2, EstadoDiarioSituacao.EmAndamento)] // a geração ainda não terminou
    [InlineData(EstadoDiarioSituacao.Falhou, 0, EstadoDiarioSituacao.Falhou)]
    public void Situacao_da_execucao_pelos_lotes_com_falha(string atual, int lotesComFalha, string esperada) =>
        Assert.Equal(esperada, EstadoDiarioSituacao.DepoisDasEntregas(atual, lotesComFalha));

    [Fact]
    public void Rotulos_do_historico()
    {
        Assert.Equal(["Diária", "Manual", "Carga inicial"], EstadoDiarioTipo.Todos.Select(EstadoDiarioTipo.Label).ToArray());
        Assert.Equal(["Em andamento", "Concluída", "Concluída com falhas", "Falhou"], EstadoDiarioSituacao.Todas.Select(EstadoDiarioSituacao.Label).ToArray());
        Assert.Equal(500, EstadoDiarioMessages.TamanhoDoLote);
    }

    [Theory]
    [InlineData("numero=900 versao=3 tipo=MUDANCA_STATUS tenant=BU1", "900", 3, "MUDANCA_STATUS")]
    [InlineData("numero=- versao=- tipo=- tenant=-", null, null, null)]
    [InlineData(null, null, null, null)]
    public void Leitura_do_registro_do_recebimento(string? resumo, string? numero, int? versao, string? tipo) =>
        Assert.Equal((numero, versao, tipo), PendenciasIntegracaoService.LerResumo(resumo));
}
