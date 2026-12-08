using Techub.BaseInstalada.Application.Projetos;
using Techub.BaseInstalada.Domain.Projetos;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Bloco B03 — regras puras do Projeto (situações e transições, Segmento em lista, verificação "Projeto aceita inclusão", chave de comparação) e os
/// relatórios das conversões (<see cref="ProjetoSegmentoRelatorio"/> e <see cref="ProjetoSituacoesRelatorio"/>, as mesmas regras do SQL da migration
/// <c>B03_Projetos</c>).
/// </summary>
public sealed class ProjetosB03Tests
{
    private static ProjetoConversaoRow Row(int id, string codigo, string nome, string status = ProjetoStatus.Ativo, bool excluido = false,
        bool temInicio = true, int bu = 1, string? segmento = null) =>
        new(id, bu, $"BU{bu}", codigo, nome, segmento, status, excluido, temInicio);

    [Fact]
    public void Transicoes_do_Novo_OE_com_Encerrado_e_Cancelado_finais()
    {
        Assert.Equal([ProjetoAcao.Inativar, ProjetoAcao.Bloquear, ProjetoAcao.Encerrar, ProjetoAcao.Cancelar], ProjetoAcao.Possiveis(ProjetoStatus.Ativo));
        Assert.Equal([ProjetoAcao.Reativar, ProjetoAcao.Encerrar, ProjetoAcao.Cancelar], ProjetoAcao.Possiveis(ProjetoStatus.Inativo));
        Assert.Equal([ProjetoAcao.Reativar, ProjetoAcao.Encerrar, ProjetoAcao.Cancelar], ProjetoAcao.Possiveis(ProjetoStatus.Bloqueado));
        Assert.Empty(ProjetoAcao.Possiveis(ProjetoStatus.Encerrado));
        Assert.Empty(ProjetoAcao.Possiveis(ProjetoStatus.Cancelado));

        var projeto = new Projeto { Status = ProjetoStatus.Ativo };
        Assert.False(projeto.MudarSituacao(ProjetoAcao.Reativar));
        Assert.True(projeto.MudarSituacao(ProjetoAcao.Bloquear));
        Assert.False(projeto.MudarSituacao(ProjetoAcao.Inativar)); // Bloqueado → Inativo não existe
        Assert.True(projeto.MudarSituacao(ProjetoAcao.Encerrar));
        Assert.True(projeto.SomenteLeitura);
        Assert.False(projeto.MudarSituacao(ProjetoAcao.Reativar));
        Assert.Equal(ProjetoStatus.Encerrado, projeto.Status);
    }

    [Theory]
    [InlineData("corporativo", "Corporativo")]
    [InlineData(" GOVERNO ", "Governo")]
    [InlineData("Govêrno", "Governo")]
    [InlineData("Governo Estadual", null)]
    [InlineData("Varejo", null)]
    [InlineData("", null)]
    public void Segmento_em_lista_sem_diferenciar_maiusculas_e_acentos(string valor, string? esperado) =>
        Assert.Equal(esperado, ProjetoSegmento.NaLista(valor));

    [Fact]
    public void Projeto_aceita_inclusao_so_Ativo_com_a_excecao_da_troca_de_equipamento_instalado()
    {
        Assert.Null(ProjetoInclusao.Recusa("P1", ProjetoStatus.Ativo, ProjetoInclusaoTipo.Contrato));
        Assert.Equal("O Projeto P1 está Bloqueado e não aceita Contrato novo.", ProjetoInclusao.Recusa("P1", ProjetoStatus.Bloqueado, ProjetoInclusaoTipo.Contrato));
        Assert.Equal("O Projeto P1 está Inativo e não aceita Vínculo de Cliente novo.",
            ProjetoInclusao.Recusa("P1", ProjetoStatus.Inativo, ProjetoInclusaoTipo.VinculoCliente));
        Assert.Equal("O Projeto P1 está Encerrado e não aceita ciclo novo.", ProjetoInclusao.Recusa("P1", ProjetoStatus.Encerrado, ProjetoInclusaoTipo.Ciclo));
        Assert.Null(ProjetoInclusao.Recusa("P1", ProjetoStatus.Inativo, ProjetoInclusaoTipo.Ciclo, trocaDeEquipamentoInstalado: true));
        Assert.Null(ProjetoInclusao.Recusa("P1", ProjetoStatus.Bloqueado, ProjetoInclusaoTipo.Ciclo, trocaDeEquipamentoInstalado: true));
        Assert.NotNull(ProjetoInclusao.Recusa("P1", ProjetoStatus.Cancelado, ProjetoInclusaoTipo.Ciclo, trocaDeEquipamentoInstalado: true));
        Assert.NotNull(ProjetoInclusao.Recusa("P1", ProjetoStatus.Inativo, ProjetoInclusaoTipo.Contrato, trocaDeEquipamentoInstalado: true));
    }

    [Theory]
    [InlineData("Projeto Norte", "PROJETO NORTE")]
    [InlineData("PRJ01", "prj01  ")]
    [InlineData("Expansão", "EXPANSAO")]
    public void Chave_sem_caixa_sem_acento_e_sem_espacos_a_direita(string a, string b) => Assert.Equal(Projeto.Chave(a), Projeto.Chave(b));

    // ── Segmento (PRJ-01) ──

    [Fact]
    public void Relatorio_do_Segmento_lista_so_o_valor_fora_da_lista_entre_os_nao_excluidos()
    {
        var relatorio = ProjetoSegmentoRelatorio.Gerar(
        [
            Row(1, "S1", "Um", segmento: "corporativo"),
            Row(2, "S2", "Dois", segmento: "GOVERNO"),
            Row(3, "S3", "Três", segmento: "Governo Estadual"),
            Row(4, "S4", "Quatro", segmento: "Varejo", excluido: true), // excluído: fora do relatório
            Row(5, "S5", "Cinco", segmento: "Corporativo"), // já na forma da lista
            Row(6, "S6", "Seis", segmento: ""), // vazio vira nulo
        ]);

        Assert.Equal([3], relatorio.Pendencias.Select(p => p.Id));
        Assert.Equal([ProjetoConversaoMotivo.SegmentoForaDaLista], relatorio.Pendencias[0].Motivos);
        Assert.Equal([1, 2, 6], relatorio.AConverter);
    }

    // ── Situações (PRJ-03) ──

    [Fact]
    public void Relatorio_das_situacoes_lista_as_pendencias_entre_os_nao_excluidos()
    {
        var relatorio = ProjetoSituacoesRelatorio.Gerar(
        [
            Row(1, "N1", "Projeto Norte"), Row(2, "N2", "PROJETO NORTE"),
            Row(3, "PRJNORTE001", "Longo"),
            Row(4, "prj01", "Minúsculo"), Row(5, "PRJ01", "Maiúsculo"),
            Row(6, "SI", "Sem início", temInicio: false),
            Row(7, "OK1", "Projeto Norte", bu: 2), // outra empresa: não repete
            Row(8, "X1", "Excluído sem início", ProjetoStatus.Ativo, excluido: true, temInicio: false), // excluído: fora das pendências
        ]);

        Assert.Equal([1, 2, 3, 4, 5, 6], relatorio.Pendencias.Select(p => p.Id));
        Assert.Equal(["Nome repetido na empresa, sem diferenciar maiúsculas"], relatorio.Pendencias[0].DescricaoMotivos);
        Assert.Equal([ProjetoConversaoMotivo.CodigoTamanho], relatorio.Pendencias[2].Motivos);
        Assert.Equal([ProjetoConversaoMotivo.CodigoRepetido], relatorio.Pendencias[3].Motivos);
        Assert.Equal([ProjetoConversaoMotivo.SemDataInicio], relatorio.Pendencias[5].Motivos);
    }

    [Fact]
    public void Casos_da_conversao_e_o_excluido_que_continua_excluido()
    {
        var relatorio = ProjetoSituacoesRelatorio.Gerar(
        [
            Row(1, "PAU1", "Pausado", ProjetoStatus.Pausado),
            Row(2, "CON1", "Concluído", ProjetoStatus.Concluido),
            Row(3, "CAN1", "Inativado antigo", ProjetoStatus.Cancelado, excluido: true),
            Row(4, "PRJ01", "Repete código", ProjetoStatus.Cancelado, excluido: true),
            Row(5, "prj01", "Não excluído"),
            Row(6, "MG1", "Repete outro excluído", ProjetoStatus.Cancelado, excluido: true),
            Row(7, "MG2", "REPETE OUTRO EXCLUÍDO", ProjetoStatus.Cancelado, excluido: true),
            Row(8, "LONGO123456", "Longo", ProjetoStatus.Cancelado, excluido: true),
            Row(9, "SEMINI", "Sem início", ProjetoStatus.Cancelado, excluido: true, temInicio: false),
            Row(10, "DEL1", "Excluído ativo", ProjetoStatus.Ativo, excluido: true), // excluído com outra situação: continua como está
            Row(11, "CONX", "Concluído excluído", ProjetoStatus.Concluido, excluido: true),
        ]);

        Assert.Empty(relatorio.Pendencias);
        Assert.Equal([3], relatorio.ARestaurar);
        Assert.Equal([4, 6, 7, 8, 9], relatorio.PermanecemExcluidos);
        Assert.Equal([1, 2, 3, 5, 11], relatorio.AConverter); // o 11 muda a situação e continua excluído
        var casos = relatorio.Casos.ToDictionary(c => c.Id, c => c.Motivos);
        Assert.Equal([ProjetoConversaoMotivo.PausadoBloqueado], casos[1]);
        Assert.Equal([ProjetoConversaoMotivo.ConcluidoEncerrado], casos[2]);
        Assert.Equal([ProjetoConversaoMotivo.ExcluidoInativo], casos[3]);
        Assert.Equal([ProjetoConversaoMotivo.PermaneceExcluido, ProjetoConversaoMotivo.RepeteCodigo], casos[4]);
        Assert.Equal([ProjetoConversaoMotivo.CodigoMaiusculas], casos[5]);
        Assert.Equal([ProjetoConversaoMotivo.PermaneceExcluido, ProjetoConversaoMotivo.RepeteNome], casos[6]);
        Assert.Equal([ProjetoConversaoMotivo.PermaneceExcluido, ProjetoConversaoMotivo.CodigoTamanho], casos[8]);
        Assert.Equal([ProjetoConversaoMotivo.PermaneceExcluido, ProjetoConversaoMotivo.SemDataInicio], casos[9]);
        Assert.False(casos.ContainsKey(10));
        Assert.Equal(ProjetoStatus.Inativo, ProjetoSituacoesRelatorio.NovaSituacao(ProjetoStatus.Cancelado, restaurar: true));
        Assert.Equal(ProjetoStatus.Bloqueado, ProjetoSituacoesRelatorio.NovaSituacao(ProjetoStatus.Pausado, restaurar: false));
        Assert.Equal(ProjetoStatus.Encerrado, ProjetoSituacoesRelatorio.NovaSituacao(ProjetoStatus.Concluido, restaurar: false));
    }
}
