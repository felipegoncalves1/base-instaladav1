using Techub.BaseInstalada.Application.Ciclos;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Bloco B11 — ABI-10 (e ABI-13): as verificações do painel "Conferência para o OE" (regra pura; a contagem em SQL da consulta é conferida contra
/// ela na Api e na suíte SQL Server).
/// </summary>
public sealed class ConferenciaOeB11Tests
{
    private static readonly DateTime Hoje = new(2026, 11, 15);

    /// <summary>Um ciclo Ativo sem nenhuma pendência; cada teste muda só o que confere.</summary>
    private static CicloConferenciaDados Ok(string status = "ATIVO") => new(
        CicloId: 10, CicloCodigo: "BI-2026-000010", Status: status, AtivoId: 1, ClienteId: 2, ProjetoId: 3, ContratoId: 4,
        DataNfSaida: new DateTime(2026, 2, 20), DataAtivacao: new DateTime(2026, 3, 1), DataDevolucao: null, DataEncerramento: null,
        AtivoNumeroSerie: "SN-1", AtivoStatus: "ATIVO", AtivoDescricao: "Notebook", LojaNome: "Loja Centro", LojaCodigoTerceiros: "000100/01",
        LojaStatus: "ATIVO", ProjetoCodigo: "PRJ-1", ContratoNumero: "CT-001", ContratoTipo: "CONTRATO", ContratoStatus: "ATIVO", ContratoDataFim: null,
        ContratoExcluido: false, ContratoPaiId: null, AditivoId: null, AditivoNumero: null, AditivoContratoPaiId: null, VinculoVigenteHoje: true,
        OutrosCiclosVigentes: []);

    private static string[] Codigos(CicloConferenciaDados dados) => CicloConferenciaOe.Avaliar(dados, Hoje).Select(p => p.Codigo).ToArray();

    [Fact]
    public void Ciclo_completo_nao_tem_pendencia_e_o_ciclo_final_nunca_tem()
    {
        Assert.Empty(Codigos(Ok()));
        var tudoErrado = Ok() with { ContratoId = null, ClienteId = null, DataAtivacao = null, AtivoNumeroSerie = null, AtivoStatus = "BAIXADO" };
        Assert.NotEmpty(Codigos(tudoErrado));
        Assert.Empty(Codigos(tudoErrado with { Status = "ENCERRADO" }));
        Assert.Empty(Codigos(tudoErrado with { Status = "CANCELADO" }));
    }

    [Fact]
    public void Verificacoes_de_Ativo_em_diante()
    {
        Assert.Equal([CicloConferenciaOe.ContratoAusente], Codigos(Ok() with { ContratoId = null, ContratoNumero = null, ContratoStatus = null, ContratoTipo = null }));
        Assert.Equal([CicloConferenciaOe.LojaAusente], Codigos(Ok() with { ClienteId = null }));
        Assert.Equal([CicloConferenciaOe.LojaSemCodigoTerceiros], Codigos(Ok() with { LojaCodigoTerceiros = "  " }));
        Assert.Equal([CicloConferenciaOe.NumeroSerieAusente], Codigos(Ok() with { AtivoNumeroSerie = null }));
        Assert.Equal([CicloConferenciaOe.DataImplantacaoAusente], Codigos(Ok() with { DataAtivacao = null }));
        // Em movimentação, Em processo de devolução e Devolvido também são "de Ativo em diante"; Pendente e Em implantação não.
        foreach (var status in new[] { "EM_MOVIMENTACAO", "EM_PROCESSO_DEVOLUCAO", "DEVOLVIDO" })
            Assert.Equal([CicloConferenciaOe.DataImplantacaoAusente], Codigos(Ok(status) with { DataAtivacao = null }));
        foreach (var status in new[] { "PENDENTE", "EM_IMPLANTACAO" })
            Assert.Empty(Codigos(Ok(status) with { DataAtivacao = null, ContratoId = null, ClienteId = null, AtivoNumeroSerie = null }));
    }

    [Fact]
    public void Verificacoes_de_todo_ciclo_nao_final()
    {
        var semVinculo = CicloConferenciaOe.Avaliar(Ok("PENDENTE") with { VinculoVigenteHoje = false }, Hoje).Single();
        Assert.Equal((CicloConferenciaOe.VinculoClienteAusente, "Vínculo de Cliente ausente",
            "A loja não tem hoje Vínculo de Cliente vigente com o Projeto PRJ-1 e o Contrato CT-001."), (semVinculo.Codigo, semVinculo.Verificacao, semVinculo.Mensagem));
        Assert.Equal(new CicloPendenciaLinkDto("vinculos_clientes", 2, 3), semVinculo.Link);

        var incoerente = CicloConferenciaOe.Avaliar(Ok() with { DataNfSaida = new DateTime(2026, 3, 5) }, Hoje).Single();
        Assert.Equal((CicloConferenciaOe.DatasIncoerentes, "A Data de Implantação não pode ser anterior à Data de Envio."), (incoerente.Codigo, incoerente.Mensagem));
        Assert.Equal([CicloConferenciaOe.DatasIncoerentes], Codigos(Ok("DEVOLVIDO") with { DataDevolucao = new DateTime(2026, 2, 1) }));
        Assert.Equal([CicloConferenciaOe.DatasIncoerentes], Codigos(Ok("PENDENTE") with { DataAtivacao = null, DataNfSaida = Hoje.AddDays(1) }));

        var vencido = CicloConferenciaOe.Avaliar(Ok() with { ContratoDataFim = new DateTime(2026, 10, 31) }, Hoje).Single();
        Assert.Equal(("Contrato não Ativo ou vencido", "O Contrato CT-001 venceu em 31/10/2026."), (vencido.Verificacao, vencido.Mensagem));
        Assert.Empty(Codigos(Ok() with { ContratoDataFim = Hoje })); // vence no dia seguinte ao fim
        Assert.Equal("O Contrato CT-001 está Encerrado.",
            CicloConferenciaOe.Avaliar(Ok() with { ContratoStatus = "ENCERRADO" }, Hoje).Single().Mensagem);
        Assert.Equal("O Contrato CT-001 está Cancelado.", CicloConferenciaOe.Avaliar(Ok() with { ContratoExcluido = true }, Hoje).Single().Mensagem);

        Assert.Equal([CicloConferenciaOe.LojaInativa], Codigos(Ok("PENDENTE") with { LojaStatus = "INATIVO" }));
        var baixado = CicloConferenciaOe.Avaliar(Ok("PENDENTE") with { AtivoStatus = "BAIXADO" }, Hoje).Single();
        Assert.Equal(("Ativo fora de uso com ciclo não final", "O Ativo SN-1 está Baixado e o ciclo não está Encerrado nem Cancelado."),
            (baixado.Verificacao, baixado.Mensagem));
        var dois = CicloConferenciaOe.Avaliar(Ok("PENDENTE") with { OutrosCiclosVigentes = ["BI-2026-000011"] }, Hoje).Single();
        Assert.Equal(("Mais de um ciclo vigente", "O Ativo SN-1 tem outro ciclo vigente: BI-2026-000011."), (dois.Verificacao, dois.Mensagem));
        Assert.Empty(Codigos(Ok("DEVOLVIDO") with { OutrosCiclosVigentes = ["BI-2026-000011"] })); // Devolvido não é vigente
    }

    [Fact]
    public void Aditivo_sem_contrato_pai_no_ciclo_ligado_a_ele()
    {
        // O ciclo antigo que aponta para o Aditivo sem Contrato pai (ainda não convertido) e o ciclo com o Aditivo no campo novo.
        var legado = CicloConferenciaOe.Avaliar(Ok() with { ContratoTipo = "ADITIVO", ContratoNumero = "AD-OLD" }, Hoje).Single();
        Assert.Equal(("Aditivo sem Contrato pai", "O Aditivo AD-OLD não tem Contrato pai (Contrato pai obrigatório para a integração com o OE)."),
            (legado.Verificacao, legado.Mensagem));
        Assert.Equal(new CicloPendenciaLinkDto("contrato", 4), legado.Link);
        Assert.Empty(Codigos(Ok() with { ContratoTipo = "ADITIVO", ContratoPaiId = 9 }));
        Assert.Equal([CicloConferenciaOe.AditivoSemContratoPai], Codigos(Ok() with { AditivoId = 7, AditivoNumero = "AD1" }));
        Assert.Empty(Codigos(Ok() with { AditivoId = 7, AditivoNumero = "AD1", AditivoContratoPaiId = 4 }));
    }
}
