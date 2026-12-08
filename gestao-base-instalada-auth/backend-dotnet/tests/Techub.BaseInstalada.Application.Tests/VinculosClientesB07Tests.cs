using Techub.BaseInstalada.Application.VinculosClientes;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Bloco B07 — peças do Vínculo de Cliente na Application: a execução com a corrida da cobertura (CLI-05, operações simultâneas: quem perde a corrida
/// esquece o que leu e confere de novo, uma vez), as mensagens com a lista dos ciclos, as datas da tela e o endereço da loja numa linha.
/// </summary>
public sealed class VinculosClientesB07Tests
{
    private static FakeVinculoClienteRepository Repositorio() => new([], []);

    [Fact]
    public async Task Corrida_perdida_esquece_o_que_leu_e_executa_de_novo_uma_vez()
    {
        var repository = Repositorio();
        var tentativas = 0;

        var resultado = await CoberturaConcorrente.ExecutarAsync(repository, () =>
        {
            tentativas++;
            if (tentativas == 1) throw new ConcurrencyConflictException();
            return Task.FromResult("conferido de novo");
        });

        Assert.Equal(("conferido de novo", 2, 1), (resultado, tentativas, repository.Descartes));
    }

    [Fact]
    public async Task Segunda_corrida_perdida_vira_o_conflito_e_outra_falha_nao_e_repetida()
    {
        var repository = Repositorio();
        var tentativas = 0;
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => CoberturaConcorrente.ExecutarAsync<string>(repository, () =>
        {
            tentativas++;
            throw new ConcurrencyConflictException();
        }));
        Assert.Equal(2, tentativas);

        tentativas = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() => CoberturaConcorrente.ExecutarAsync<string>(repository, () =>
        {
            tentativas++;
            throw new InvalidOperationException("outra falha");
        }));
        Assert.Equal(1, tentativas);
    }

    [Fact]
    public void Duas_operacoes_criando_a_primeira_linha_da_cobertura_tambem_e_corrida_perdida()
    {
        Assert.True(CoberturaConcorrente.PerdeuACorrida(new UniqueConstraintViolationException(new Exception(), "PK_vinculos_clientes_cobertura")));
        Assert.False(CoberturaConcorrente.PerdeuACorrida(new UniqueConstraintViolationException(new Exception(), "ux_clientes_bu_codigo_terceiros")));
        Assert.True(CoberturaConcorrente.PerdeuACorrida(new ConcurrencyConflictException()));
    }

    [Fact]
    public void Lista_dos_ciclos_na_mensagem_ate_50_e_os_demais_como_e_mais()
    {
        Assert.Equal("BI-1, BI-2", VinculoClienteMessages.ListaDeCiclos(["BI-1", "BI-2"]));
        var muitos = Enumerable.Range(1, 52).Select(i => $"C{i}").ToList();
        Assert.EndsWith("C50 e mais 2", VinculoClienteMessages.ListaDeCiclos(muitos));
        var erro = VinculoClienteService.SemCobertura(VinculoClienteMessages.EncerramentoSemCobertura,
            muitos.Select((c, i) => new CicloDaLojaRow(i + 1, c, 1, null, "ATIVO")).ToList());
        Assert.Equal(51, erro.DetailsOrEmpty.Count); // 50 ciclos + MAIS_CICLOS
        Assert.Equal(("MAIS_CICLOS", 2), (erro.DetailsOrEmpty[50]["code"], erro.DetailsOrEmpty[50]["quantidade"]));
    }

    [Theory]
    [InlineData("2027-06-30", "2027-06-30")]
    [InlineData("2027-06-30T10:00:00.000Z", "2027-06-30")]
    [InlineData("30/06/2027", null)]
    [InlineData("2027-02-30", null)]
    [InlineData("", null)]
    public void Datas_da_tela_sem_hora(string texto, string? esperada) =>
        Assert.Equal(esperada, VinculoDatas.Texto(VinculoDatas.Ler(texto)));

    [Fact]
    public void Endereco_da_loja_numa_linha_e_o_anterior_a_CLI01_como_esta()
    {
        Assert.Equal("Rua das Flores, 100 - Sala 2 — Centro — Campinas/SP", LojaEndereco.Formatar("Rua das Flores", "100", "Sala 2", "Centro", "Campinas", "SP"));
        Assert.Equal("Rua A, 1, Campinas - SP", LojaEndereco.Formatar("Rua A, 1, Campinas - SP", null, null, null, null, null));
    }

    [Fact]
    public void Linha_da_lista_vigente_hoje_e_a_marca_Encerrado_antes_do_inicio()
    {
        var row = new VinculoClienteRow
        {
            Id = 1, ClienteId = 10, ClienteRazaoSocial = "Loja", ClienteEndereco = "Rua X", ProjetoId = 20, CodigoProjeto = "P1", NomeProjeto = "Projeto",
            VigenciaInicial = new DateTime(2027, 9, 1), VigenciaFinal = new DateTime(2027, 9, 1), Status = VinculoClienteStatus.Encerrado,
            EncerradoAntesDoInicio = true, ClienteStatus = ClienteStatus.Inativo, ProjetoStatus = "ATIVO",
        };
        var item = VinculoClienteListItemDto.From(row, new DateTime(2027, 9, 1));
        Assert.Equal(("2027-09-01", "2027-09-01", false, true), (item.VigenciaInicial, item.VigenciaFinal, item.VigenteHoje, item.EncerradoAntesDoInicio));
        Assert.True(VinculoClienteDetalheDto.From(row, new DateTime(2027, 9, 1)).SomenteLeitura);
    }
}
