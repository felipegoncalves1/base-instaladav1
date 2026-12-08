using System.Text.Json.Nodes;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Application.Integracoes;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Results;
using Techub.Core.Application.Security;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Regras puras do alinhamento da etapa 10a às correções do Node de 30/11 (itens 81 a 92 da seção 6; os testes de referência eram os
/// <c>etapa9a-correcoes.test.ts</c> do antigo backend Node, desligado na B15 parte 2): status do log da integração, <c>result_json</c> com os identificadores sem máscara e a
/// recuperação no reenvio, e a resolução da conta no login AD.
/// </summary>
public sealed class Etapa10aTests
{
    private static JsonObject Original() => new()
    {
        ["importId"] = 50, ["flowType"] = "ESCOPO_CONTRATADO", ["sourceSystem"] = "TECNOSET", ["externalId"] = "1234567890", ["status"] = "PROCESSADO",
        ["totalItems"] = 2, ["processedItems"] = 2, ["failedItems"] = 0,
        ["items"] = new JsonArray(
            new JsonObject
            {
                ["externalItemId"] = "12345678901", ["status"] = "VALIDADO", ["action"] = "CREATED", ["clienteId"] = 1, ["projetoId"] = 2,
                ["ativosCreated"] = 1, ["ciclosCreated"] = 1,
            },
            new JsonObject
            {
                ["externalItemId"] = "IT-2", ["status"] = "VALIDADO", ["action"] = "CREATED", ["clienteId"] = 1, ["projetoId"] = 2, ["ativosCreated"] = 1,
                ["ciclosCreated"] = 1,
            }),
    };

    [Fact]
    public void Item_84_status_do_log_igual_ao_da_resposta()
    {
        Assert.Equal(201, Integracao.HttpStatusFor("PROCESSADO"));
        Assert.Equal(207, Integracao.HttpStatusFor("PROCESSADO_COM_ERROS"));
        Assert.Equal(422, Integracao.HttpStatusFor("ERRO"));
        Assert.Equal(200, Integracao.HttpStatusFor("IGNORADO_POR_IDEMPOTENCIA"));
    }

    [Fact]
    public void Item_86_o_sanitizePayload_estragava_ids_numericos_e_o_result_json_agora_os_guarda_sem_mascara()
    {
        var masked = (JsonObject)SensitiveDataMasker.Mask(Original())!;
        Assert.Equal("********90", masked["externalId"]!.GetValue<string>());       // 10 dígitos = telefone
        Assert.Equal("*********01", masked["items"]![0]!["externalItemId"]!.GetValue<string>()); // 11 dígitos = CPF

        var withEmail = Original();
        withEmail["items"]![0]!.AsObject()["errors"] = new JsonArray("contato joao.silva@empresa.com");
        var stored = IntegracaoStoredResult.Build(withEmail);
        Assert.Equal(("1234567890", "TECNOSET", "12345678901"), (stored["externalId"]!.GetValue<string>(), stored["sourceSystem"]!.GetValue<string>(),
            stored["items"]![0]!["externalItemId"]!.GetValue<string>()));
        Assert.DoesNotContain("joao.silva@empresa.com", stored["items"]![0]!["errors"]![0]!.GetValue<string>()); // o resto continua mascarado
        Assert.Equal(withEmail.Select(p => p.Key), stored.Select(p => p.Key));                                   // mesmas chaves, mesma ordem
        Assert.Equal(withEmail["items"]![0]!.AsObject().Select(p => p.Key), stored["items"]![0]!.AsObject().Select(p => p.Key));
    }

    [Fact]
    public void Item_86_restaura_os_ids_pelas_colunas_e_mantem_o_ambiguo()
    {
        var maskedJson = SensitiveDataMasker.MaskToJson(Original())!;
        var restored = IntegracaoStoredResult.Restore(JsonNode.Parse(maskedJson)!.AsObject(), "TECNOSET", "1234567890", ["12345678901", "IT-2"]);
        Assert.True(JsonNode.DeepEquals(Original(), restored));
        Assert.True(IntegracaoStoredResult.NeedsItemIds(JsonNode.Parse(maskedJson)!.AsObject()));
        Assert.False(IntegracaoStoredResult.NeedsItemIds(Original()));

        // Dois valores gravados geram a mesma máscara: o item fica como está.
        var ambiguous = IntegracaoStoredResult.Restore(JsonNode.Parse(maskedJson)!.AsObject(), "TECNOSET", "1234567890", ["12345678901", "99999999901"]);
        Assert.Equal("*********01", ambiguous["items"]![0]!["externalItemId"]!.GetValue<string>());

        // externalId nulo no resultado continua nulo; sistema de origem sempre o da coluna.
        var semLote = Original();
        semLote["externalId"] = null;
        var semLoteRestaurado = IntegracaoStoredResult.Restore(semLote, "OUTRO", "X-1", []);
        Assert.Null(semLoteRestaurado["externalId"]);
        Assert.Equal("OUTRO", semLoteRestaurado["sourceSystem"]!.GetValue<string>());
        Assert.Equal("*********01", IntegracaoStoredResult.MaskedIdentifier("12345678901"));
        Assert.Equal("IT-2", IntegracaoStoredResult.MaskedIdentifier("IT-2"));
    }

    [Fact]
    public void Item_91_resolveAdAccount_login_do_AD_depois_e_mail_depois_a_conta_do_login_e_outra_conta_ambigua()
    {
        static (string Kind, int? Id, string? By, string Candidates) R(int[] byLogin, int[] byEmail, int? local)
        {
            var r = AuthService.ResolveAdAccount(byLogin, byEmail, local);
            return (r.Kind, r.UserId, r.MatchedBy, string.Join(',', r.CandidateUserIds));
        }

        Assert.Equal(("existing", 7, "login", ""), R([7], [], 7));
        Assert.Equal(("existing", 7, "email", ""), R([], [7], 7));
        Assert.Equal(("existing", 7, "local", ""), R([], [], 7));
        Assert.Equal(("ambiguous", (int?)null, (string?)null, "7,8"), R([8], [], 7));
        Assert.Equal(("ambiguous", (int?)null, (string?)null, "7,8"), R([], [8], 7));
        Assert.Equal(("ambiguous", (int?)null, (string?)null, "8,9"), R([8, 9], [], null));
        Assert.Equal(("existing", 7, "login", ""), R([7], [8], 7)); // achou pelo login: o e-mail nem é considerado
        Assert.Equal(("create", (int?)null, (string?)null, ""), R([], [], null));
    }

    [Fact]
    public async Task Item_91_login_AD_sincroniza_a_propria_conta_sem_criar_pendente_e_recusa_cadastro_ambiguo()
    {
        var repository = new FakeAuthRepository();
        var local = new User { Name = "J Silva", Login = "jsilva", Email = "jsilva@empresa.com", AuthType = UserAuthType.ActiveDirectory, Status = UserStatus.Ativo }
            .WithId(7);
        repository.Users.Add(local);
        var audit = new FakeAuditTrail();
        var directory = new StubDirectory(new DirectoryUser("joao.silva", "João Silva", "joao.silva@empresa.com", "TI", "Analista"));
        var service = Create(repository, audit, directory);

        // "jsilva" × sAMAccountName "joao.silva": sincroniza a mesma conta (achada pelo que a pessoa digitou), sem trocar login nem e-mail.
        var outcome = await service.LoginAsync("jsilva", "Senha@123", "10.0.0.1", "xunit", TestContext.Current.CancellationToken);
        Assert.NotNull(outcome.Session);
        Assert.Single(repository.Users);
        Assert.Equal(("João Silva", "jsilva", "jsilva@empresa.com", "TI", "Analista"), (local.Name, local.Login, local.Email, local.Department, local.Position));
        var sync = Assert.Single(repository.AuditLogs, a => a.Action == "atualizacao_usuario_ad_sync");
        Assert.Equal("""{"name":"João Silva","auth_type":"ad","position":"Analista","department":"TI","ad_login":"joao.silva","ad_email":"jo***@e***.com","matched_by":"local"}""",
            sync.NewValues);
        Assert.Equal("""{"name":"J Silva","email":"js***@e***.com","login":"jsilva","position":null,"department":null}""", sync.OldValues);

        // O login do AD aponta para OUTRA conta (ex.: PENDENTE duplicada antiga): 409 com a mensagem do Node, nada gravado, trilha com os candidatos.
        repository.Users.Add(new User { Name = "Dup", Login = "joao.silva", Email = "x@empresa.com", Status = UserStatus.Pendente }.WithId(8));
        repository.AuditLogs.Clear();
        outcome = await service.LoginAsync("jsilva", "Senha@123", "10.0.0.1", "xunit", TestContext.Current.CancellationToken);
        Assert.Null(outcome.Session);
        Assert.Equal((ErrorType.Conflict, "AD_ACCOUNT_AMBIGUOUS", AuthService.AdAccountAmbiguousMessage), (outcome.Error!.Type, outcome.Error.Code, outcome.Error.Message));
        Assert.Empty(repository.AuditLogs);
        var falha = Assert.Single(audit.Entries, e => e.Action == "falha_login_ad");
        Assert.Equal(7, falha.ActorUserId);
        Assert.Equal("""{"attemptedLogin":"jsilva","code":"AD_ACCOUNT_AMBIGUOUS","reason":"Login e e-mail do AD apontam para cadastros diferentes.","adLogin":"joao.silva","adEmail":"joao.silva@empresa.com","candidateUserIds":[7,8]}""",
            System.Text.Json.JsonSerializer.Serialize(falha.OldValues, SensitiveDataMasker.RawJsonOptions));
    }

    [Fact]
    public async Task Item_91_achada_pelo_login_do_AD_alinha_o_e_mail_so_se_livre_inclusive_de_conta_excluida()
    {
        var repository = new FakeAuthRepository();
        var local = new User { Name = "J", Login = "jsilva", Email = "jsilva@empresa.com", AuthType = UserAuthType.ActiveDirectory, Status = UserStatus.Ativo }.WithId(7);
        repository.Users.Add(local);
        repository.Users.Add(new User { Name = "Excluída", Login = "old", Email = "j.silva@empresa.com", DeletedAt = new DateTime(2026, 1, 1) }.WithId(3));
        var service = Create(repository, new FakeAuditTrail(), new StubDirectory(new DirectoryUser("jsilva", "João Silva", "j.silva@empresa.com", null, null)));

        Assert.NotNull((await service.LoginAsync("jsilva", "x", null, null, TestContext.Current.CancellationToken)).Session);
        Assert.Equal("jsilva@empresa.com", local.Email); // o e-mail do AD é de uma conta excluída: conta como ocupado
        Assert.Contains("\"matched_by\":\"login\"", Assert.Single(repository.AuditLogs).NewValues);

        // Achada pelo e-mail do AD: alinha o login com o AD quando livre.
        var porEmail = new FakeAuthRepository();
        var conta = new User { Name = "J", Login = "jsilva", Email = "jsilva@empresa.com", AuthType = UserAuthType.ActiveDirectory, Status = UserStatus.Ativo }.WithId(7);
        porEmail.Users.Add(conta);
        service = Create(porEmail, new FakeAuditTrail(), new StubDirectory(new DirectoryUser("joao.silva", "João Silva", "jsilva@empresa.com", "TI", "Analista")));
        Assert.NotNull((await service.LoginAsync("jsilva", "x", null, null, TestContext.Current.CancellationToken)).Session);
        Assert.Equal("joao.silva", conta.Login);
        Assert.StartsWith("""{"name":"João Silva","auth_type":"ad","position":"Analista","department":"TI","login":"joao.silva",""", Assert.Single(porEmail.AuditLogs).NewValues);
    }

    private static AuthService Create(FakeAuthRepository repository, FakeAuditTrail audit, IDirectoryAuthenticator directory)
    {
        var hasher = new FakeHasher();
        var clock = new FixedClock(new DateTime(2026, 11, 30, 12, 0, 0));
        var uow = new FakeUnitOfWork(() => { });
        return new AuthService(repository, new FakeTokens(), hasher, directory, new PasswordChangeService(repository, hasher, uow, audit), uow, audit,
            new Auditoria.DirectAuditLog(new FakeCurrentUser(null, null), new Techub.Core.Application.Abstractions.BusinessUnitContext(), new FakeRequestContext(), clock),
            clock, new AccessTokenLifetimeCache(), Microsoft.Extensions.Options.Options.Create(new AuthOptions()));
    }

    private sealed class StubDirectory(DirectoryUser user) : IDirectoryAuthenticator
    {
        public Task<(DirectoryUser? User, DirectoryAuthenticationFailure? Failure)> AuthenticateAsync(string login, string password,
            CancellationToken cancellationToken = default) => Task.FromResult<(DirectoryUser?, DirectoryAuthenticationFailure?)>((user, null));
    }
}
