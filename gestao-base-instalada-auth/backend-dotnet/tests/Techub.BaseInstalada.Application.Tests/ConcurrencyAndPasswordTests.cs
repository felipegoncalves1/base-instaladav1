using System.Text.Json;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Application.Clientes;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>Conflito de edição (utils/concurrency.ts do Node) e senha provisória no login (PASSWORD_CHANGE_REQUIRED).</summary>
public sealed class ConcurrencyAndPasswordTests
{
    private static JsonElement Json(string raw) => JsonDocument.Parse(raw).RootElement.Clone();

    [Fact]
    public async Task Versao_diferente_da_atual_e_409_CONCURRENCY_CONFLICT()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente();
        cliente.Version = 3;

        var result = await f.Service.UpdateAsync(cliente.Id, new UpdateClienteInput { RazaoSocial = "Outro", Version = Json("2") },
            TestContext.Current.CancellationToken);

        Assert.Equal(ErrorType.Conflict, result.Error!.Type);
        Assert.Equal("CONCURRENCY_CONFLICT", result.Error.Code);
        Assert.Equal(ConcurrencyConflictException.DefaultMessage, result.Error.Message);
        Assert.Equal("Cliente Teste", cliente.RazaoSocial);
        Assert.Empty(f.Repository.AuditLogs);
    }

    [Theory]
    [InlineData("3")] // versão atual
    [InlineData("\"3\"")] // texto numérico também vale
    [InlineData("null")] // sem versão: grava sem conferir
    [InlineData("\"abc\"")] // inválida: grava sem conferir (parseExpected do Node)
    [InlineData("-1")]
    public async Task Versao_atual_ausente_ou_invalida_grava(string version)
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente();
        cliente.Version = 3;

        var result = await f.Service.UpdateAsync(cliente.Id, new UpdateClienteInput { RazaoSocial = "Outro", Version = Json(version) },
            TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal("Outro", cliente.RazaoSocial);
    }

    [Fact]
    public async Task Sem_campos_a_gravar_a_versao_nao_e_conferida()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente();
        cliente.Version = 3;

        var result = await f.Service.UpdateAsync(cliente.Id, new UpdateClienteInput { Version = Json("1") },
            TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Detalhe_devolve_a_versao()
    {
        var f = new ClienteFixture();
        var cliente = f.AddCliente();
        cliente.Version = 7;

        Assert.Equal(7, (await f.Service.GetAsync(cliente.Id, TestContext.Current.CancellationToken)).Value.Version);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public async Task Senha_provisoria_responde_409_com_a_politica(string? enforceStrong, bool strong)
    {
        var repository = new FakeAuthRepository();
        if (enforceStrong is not null) repository.Configs[AuthService.EnforceStrongPasswordKey] = enforceStrong;
        repository.Users.Add(new User
        {
            Name = "Ana", Email = "ana@techub.com.br", Login = "ana", Status = UserStatus.Ativo, AuthType = UserAuthType.Local,
            PasswordHash = "hash:Provisoria@1", MustChangePassword = true,
        }.WithId(5));
        var audit = new FakeAuditTrail();
        var service = AuthServices.Create(repository, new FakeTokens(), audit, new FixedClock(new DateTime(2026, 11, 26, 10, 0, 0)),
            options: new AuthOptions());

        var outcome = await service.LoginAsync("ana", "Provisoria@1", null, null, TestContext.Current.CancellationToken);

        Assert.Null(outcome.Session);
        Assert.Equal(409, outcome.Error!.Status);
        Assert.Equal("PASSWORD_CHANGE_REQUIRED", outcome.Error.Code);
        Assert.Equal(AuthService.PasswordChangeRequiredMessage, outcome.Error.Message);
        var detail = Assert.Single(outcome.Error.DetailsOrEmpty);
        Assert.Equal("PASSWORD_CHANGE_REQUIRED", detail["code"]);
        Assert.Equal(new PasswordPolicyDto(strong, 8, 64), detail["passwordPolicy"]);
        Assert.Equal("login_troca_senha_obrigatoria", Assert.Single(audit.Entries).Action);
        Assert.Empty(repository.Tokens); // nenhuma sessão aberta
    }
}
