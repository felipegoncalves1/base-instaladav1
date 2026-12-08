using Techub.BaseInstalada.Domain.Acesso;

namespace Techub.BaseInstalada.Domain.Tests;

/// <summary>Regras puras da Empresa (bloco B01): transições da EMP-03, "empresa disponível para o usuário" e o formato do código (EMP-01).</summary>
public sealed class EmpresaRulesTests
{
    [Theory]
    [InlineData(EmpresaAcao.Bloquear, EmpresaStatus.Ativa, EmpresaStatus.Bloqueada)]
    [InlineData(EmpresaAcao.Bloquear, EmpresaStatus.Inativa, EmpresaStatus.Bloqueada)]
    [InlineData(EmpresaAcao.Bloquear, EmpresaStatus.Bloqueada, null)]
    [InlineData(EmpresaAcao.Bloquear, EmpresaStatus.Encerrada, null)]
    [InlineData(EmpresaAcao.Inativar, EmpresaStatus.Ativa, EmpresaStatus.Inativa)]
    [InlineData(EmpresaAcao.Inativar, EmpresaStatus.Bloqueada, EmpresaStatus.Inativa)]
    [InlineData(EmpresaAcao.Inativar, EmpresaStatus.Inativa, null)]
    [InlineData(EmpresaAcao.Reativar, EmpresaStatus.Bloqueada, EmpresaStatus.Ativa)]
    [InlineData(EmpresaAcao.Reativar, EmpresaStatus.Inativa, EmpresaStatus.Ativa)]
    [InlineData(EmpresaAcao.Reativar, EmpresaStatus.Ativa, null)]
    [InlineData(EmpresaAcao.Reativar, EmpresaStatus.Encerrada, null)]
    [InlineData(EmpresaAcao.Encerrar, EmpresaStatus.Ativa, EmpresaStatus.Encerrada)]
    [InlineData(EmpresaAcao.Encerrar, EmpresaStatus.Bloqueada, EmpresaStatus.Encerrada)]
    [InlineData(EmpresaAcao.Encerrar, EmpresaStatus.Inativa, EmpresaStatus.Encerrada)]
    [InlineData(EmpresaAcao.Encerrar, EmpresaStatus.Encerrada, null)]
    public void Transicoes_da_EMP03(string acao, string de, string? para) => Assert.Equal(para, EmpresaAcao.Destino(acao, de));

    [Fact]
    public void Acoes_possiveis_e_trava()
    {
        Assert.Equal([EmpresaAcao.Bloquear, EmpresaAcao.Inativar, EmpresaAcao.Encerrar], EmpresaAcao.Possiveis(EmpresaStatus.Ativa));
        Assert.Equal([EmpresaAcao.Inativar, EmpresaAcao.Reativar, EmpresaAcao.Encerrar], EmpresaAcao.Possiveis(EmpresaStatus.Bloqueada));
        Assert.Empty(EmpresaAcao.Possiveis(EmpresaStatus.Encerrada));
        Assert.True(EmpresaAcao.TemTrava(EmpresaAcao.Inativar) && EmpresaAcao.TemTrava(EmpresaAcao.Encerrar));
        Assert.False(EmpresaAcao.TemTrava(EmpresaAcao.Bloquear) || EmpresaAcao.TemTrava(EmpresaAcao.Reativar));
        Assert.Equal(("inativada", "encerrada"), (EmpresaAcao.Participio(EmpresaAcao.Inativar), EmpresaAcao.Participio(EmpresaAcao.Encerrar)));
    }

    [Theory]
    [InlineData(EmpresaStatus.Ativa, false, true, true, false)]
    [InlineData(EmpresaStatus.Ativa, false, false, false, false)]
    [InlineData(EmpresaStatus.Ativa, true, false, true, false)]
    [InlineData(EmpresaStatus.Bloqueada, true, true, false, false)]
    [InlineData(EmpresaStatus.Bloqueada, false, true, false, false)]
    [InlineData(EmpresaStatus.Inativa, true, false, true, true)]
    [InlineData(EmpresaStatus.Inativa, false, true, false, false)]
    [InlineData(EmpresaStatus.Encerrada, true, false, true, true)]
    [InlineData(EmpresaStatus.Encerrada, false, true, false, false)]
    public void Empresa_disponivel_para_o_usuario(string status, bool adminGlobal, bool vinculo, bool disponivel, bool somenteConsulta)
    {
        var avaliacao = EmpresaDisponibilidade.Avaliar(status, adminGlobal, vinculo);
        Assert.Equal((disponivel, somenteConsulta), (avaliacao.Disponivel, avaliacao.SomenteConsulta));
    }

    [Fact]
    public void Mensagem_somente_consulta_e_codigo_alfanumerico_em_maiusculas()
    {
        Assert.Equal("Empresa Inativa: somente consulta.", EmpresaDisponibilidade.MensagemSomenteConsulta(EmpresaStatus.Inativa));
        Assert.Equal("Empresa Encerrada: somente consulta.", EmpresaDisponibilidade.MensagemSomenteConsulta(EmpresaStatus.Encerrada));
        Assert.True(BusinessUnit.CodigoAlfanumerico("emp01"));
        Assert.False(BusinessUnit.CodigoAlfanumerico("EMP-03"));
        Assert.False(BusinessUnit.CodigoAlfanumerico("EMP 03"));
        Assert.False(BusinessUnit.CodigoAlfanumerico("EMPÇ1"));
        Assert.False(BusinessUnit.CodigoAlfanumerico(""));
        Assert.Equal("EMP01", BusinessUnit.NormalizarCodigo("emp01"));
    }
}
