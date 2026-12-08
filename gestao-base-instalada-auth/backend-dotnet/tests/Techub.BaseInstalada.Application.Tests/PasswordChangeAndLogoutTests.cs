using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>
/// Política de senha (checkPasswordPolicy), hash do refresh token (hashRefreshToken), troca de senha voluntária e
/// obrigatória (PasswordChangeService/AuthService) e logout, comparados ao Node.
/// </summary>
public sealed class PasswordChangeAndLogoutTests
{
    private static readonly PasswordPolicyDto Strong = new(true, 8, 64);
    private static readonly PasswordPolicyDto Basic = new(false, 8, 64);

    private readonly FakeAuthRepository _repository = new();
    private readonly FakeTokens _tokens = new();
    private readonly FakeAuditTrail _audit = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 11, 26, 10, 30, 0));
    private readonly AuthService _service;

    public PasswordChangeAndLogoutTests() => _service = AuthServices.Create(_repository, _tokens, _audit, _clock);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private User AddUser(string login = "ana", string authType = UserAuthType.Local, bool mustChange = false, string status = UserStatus.Ativo,
        int id = 5)
    {
        var user = new User
        {
            Name = "Ana", Email = $"{login}@techub.com.br", Login = login, Status = status, AuthType = authType,
            PasswordHash = "hash:Senha@Atual1", MustChangePassword = mustChange,
        }.WithId(id);
        _repository.Users.Add(user);
        return user;
    }

    private void AddSessions(int userId, int count)
    {
        for (var i = 0; i < count; i++)
            _repository.Tokens.Add(new RefreshToken { UserId = userId, TokenHash = $"sha256:{i}", ExpiresAt = _clock.Now.AddDays(1) });
    }

    // ── Política e hash ──────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Saídas geradas no Node com as funções puras de PasswordChangeService.ts (mesmas expressões /u).</summary>
    [Theory]
    [InlineData("Senha@Forte123", true, null)]
    [InlineData("abc", true, "A nova senha precisa ter pelo menos 8 caracteres, uma letra maiúscula, um número e um caractere especial (ex.: ! @ # $ %).")]
    [InlineData("abcdefgh", true, "A nova senha precisa ter uma letra maiúscula, um número e um caractere especial (ex.: ! @ # $ %).")]
    [InlineData("ABCDEFGH1!", true, "A nova senha precisa ter uma letra minúscula.")]
    [InlineData("Abcdefgh1", true, "A nova senha precisa ter um caractere especial (ex.: ! @ # $ %).")]
    [InlineData("Senha Forte 1A", true, "A nova senha precisa ter um caractere especial (ex.: ! @ # $ %).")] // espaço não é especial
    [InlineData("𝐀bcdefg1", true, "A nova senha precisa ter um caractere especial (ex.: ! @ # $ %).")] // 𝐀 (fora do BMP) é maiúscula
    [InlineData("Á1b﻿cdefg", true, "A nova senha precisa ter um caractere especial (ex.: ! @ # $ %).")] // U+FEFF é \s no JS
    [InlineData("Ab1\u0085cdefg", true, null)] // U+0085 não é \s no JS: conta como especial
    [InlineData("", true, "A nova senha precisa ter pelo menos 8 caracteres, uma letra maiúscula, uma letra minúscula, um número e um caractere especial (ex.: ! @ # $ %).")]
    [InlineData("ação1234", false, null)]
    [InlineData("12345678", false, "A nova senha precisa ter uma letra.")]
    [InlineData("abcdefgh", false, "A nova senha precisa ter um número.")]
    [InlineData("😀😀😀😀😀😀😀a", false, "A nova senha precisa ter um número.")] // 8 pontos de código, 29 bytes
    public void Politica_de_senha_como_o_Node(string password, bool strong, string? expected) =>
        Assert.Equal(expected, PasswordRules.Check(password, strong ? Strong : Basic));

    [Fact]
    public void Politica_limita_64_caracteres_e_72_bytes()
    {
        Assert.Equal("A nova senha pode ter no máximo 64 caracteres.", PasswordRules.Check(new string('a', 65), Strong));
        Assert.Equal("A nova senha pode ter no máximo 64 caracteres.", PasswordRules.Check(new string('ç', 37), Strong)); // 74 bytes
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("true", true)]
    [InlineData("FALSE", true)] // só o texto exato 'false' desliga
    [InlineData("false", false)]
    public void Politica_vem_da_configuracao(string? configured, bool strong) =>
        Assert.Equal(new PasswordPolicyDto(strong, 8, 64), PasswordPolicyDto.FromConfig(configured));

    /// <summary>Vetores calculados no Node: <c>'sha256:' + crypto.createHash('sha256').update(token, 'utf8').digest('hex')</c>.</summary>
    [Theory]
    [InlineData("abc.def.ghi", "sha256:6559e90b5dd57405bdf180f29b509053a3d36c4abf3de535ab249b54d4327234")]
    [InlineData("ação", "sha256:0664077f33cc3ebbaa4bbdacac0eb70e740983080f01dce29929e73b7785a7ad")]
    public void Hash_do_refresh_token_e_o_SHA256_do_token_inteiro(string token, string expected) =>
        Assert.Equal(expected, RefreshTokenHash.Compute(token));

    [Fact]
    public void Hash_cobre_o_token_inteiro_e_nao_so_os_72_primeiros_bytes()
    {
        var prefix = new string('x', 100);
        Assert.NotEqual(RefreshTokenHash.Compute(prefix + "a"), RefreshTokenHash.Compute(prefix + "b"));
    }

    // ── Troca voluntária (PUT /auth/me/password) ─────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Troca_voluntaria_grava_encerra_as_sessoes_e_devolve_par_novo()
    {
        var user = AddUser();
        AddSessions(user.Id, 3);

        var result = await _service.ChangeOwnPasswordAsync(user.Id, new PasswordChangeInput("Senha@Atual1", "Nova@Senha22"), "10.0.0.1", "ua", Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal("hash:Nova@Senha22", user.PasswordHash);
        Assert.False(user.MustChangePassword);
        var session = Assert.Single(_repository.Tokens); // as 3 antigas saíram; só a nova
        Assert.Equal(RefreshTokenHash.Compute(result.Value.RefreshToken), session.TokenHash);
        Assert.Equal(900, result.Value.ExpiresIn);
        var audit = Assert.Single(_audit.Entries); // sem login_sucesso
        Assert.Equal("troca_senha", audit.Action);
        Assert.Equal(AuditResult.Success, audit.Result);
        Assert.Equal((user.Id, user.Id, user.Id), (audit.ActorUserId!.Value, audit.TargetUserId!.Value, audit.RecordId!.Value));
        var values = Assert.IsType<Dictionary<string, object?>>(audit.NewValues);
        Assert.Equal(["origem", "troca_obrigatoria", "sessoes_encerradas"], values.Keys);
        Assert.Equal("voluntaria", values["origem"]);
        Assert.Equal(false, values["troca_obrigatoria"]);
        Assert.Equal(3, values["sessoes_encerradas"]);
        Assert.Null(audit.OldValues);
    }

    [Fact]
    public async Task Senha_atual_errada_e_400_no_campo_nunca_401()
    {
        var user = AddUser();
        AddSessions(user.Id, 1);

        var result = await _service.ChangeOwnPasswordAsync(user.Id, new PasswordChangeInput("errada", "Nova@Senha22"), null, null, Ct);

        Assert.Equal(400, result.Error!.Status);
        Assert.Equal("CURRENT_PASSWORD_INVALID", result.Error.Code);
        Assert.Equal("A senha atual está incorreta.", result.Error.Message);
        var detail = Assert.Single(result.Error.DetailsOrEmpty);
        Assert.Equal(("currentPassword", "A senha atual está incorreta."), ((string)detail["field"]!, (string)detail["message"]!));
        var audit = Assert.Single(_audit.Entries);
        Assert.Equal("troca_senha_falha", audit.Action);
        Assert.Equal(["origem", "reason"], Assert.IsType<Dictionary<string, object?>>(audit.OldValues).Keys);
        Assert.Equal("hash:Senha@Atual1", user.PasswordHash);
        Assert.Single(_repository.Tokens); // nada encerrado
    }

    [Fact]
    public async Task Senha_atual_errada_e_politica_juntas_sao_VALIDATION_ERROR_com_os_dois_campos()
    {
        var user = AddUser();

        var result = await _service.ChangeOwnPasswordAsync(user.Id, new PasswordChangeInput("errada", "curta"), null, null, Ct);

        Assert.Equal("VALIDATION_ERROR", result.Error!.Code);
        Assert.Equal("A senha atual está incorreta.", result.Error.Message);
        Assert.Equal(["currentPassword", "newPassword"], result.Error.DetailsOrEmpty.Select(d => (string)d["field"]!));
    }

    [Fact]
    public async Task Nova_senha_igual_a_atual_e_PASSWORD_REUSED()
    {
        var user = AddUser();

        var result = await _service.ChangeOwnPasswordAsync(user.Id, new PasswordChangeInput("Senha@Atual1", "Senha@Atual1"), null, null, Ct);

        Assert.Equal("PASSWORD_REUSED", result.Error!.Code);
        Assert.Equal("A nova senha deve ser diferente da atual.", result.Error.Message);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Politica_basica_pela_configuracao()
    {
        var user = AddUser();
        _repository.Configs[AuthService.EnforceStrongPasswordKey] = "false";

        var result = await _service.ChangeOwnPasswordAsync(user.Id, new PasswordChangeInput("Senha@Atual1", "simples123"), null, null, Ct);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Senhas_ausentes_sao_VALIDATION_ERROR_sem_conferir_nada()
    {
        var user = AddUser();

        var result = await _service.ChangeOwnPasswordAsync(user.Id, new PasswordChangeInput(null, ""), null, null, Ct);

        Assert.Equal("VALIDATION_ERROR", result.Error!.Code);
        Assert.Equal("Informe a senha atual.", result.Error.Message);
        Assert.Equal(["Informe a senha atual.", "Informe a nova senha."], result.Error.DetailsOrEmpty.Select(d => (string)d["message"]!));
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Conta_de_rede_nao_troca_senha_403()
    {
        var user = AddUser(authType: UserAuthType.ActiveDirectory);

        var result = await _service.ChangeOwnPasswordAsync(user.Id, new PasswordChangeInput("x", "Nova@Senha22"), null, null, Ct);

        Assert.Equal(403, result.Error!.Status);
        Assert.Equal("PASSWORD_CHANGE_NOT_ALLOWED", result.Error.Code);
        Assert.Equal("A senha da conta de rede é trocada no Windows/AD.", result.Error.Message);
        Assert.Equal("troca_senha_recusada", Assert.Single(_audit.Entries).Action);
    }

    [Fact]
    public async Task Nenhum_registro_da_trilha_leva_senha_ou_hash()
    {
        var user = AddUser();
        await _service.ChangeOwnPasswordAsync(user.Id, new PasswordChangeInput("Errada#77x", "Nova@Senha22"), null, null, Ct);
        await _service.ChangeOwnPasswordAsync(user.Id, new PasswordChangeInput("Senha@Atual1", "Nova@Senha22"), null, null, Ct);

        var text = string.Join("|", _audit.Entries.SelectMany(e => new[] { e.OldValues, e.NewValues })
            .OfType<Dictionary<string, object?>>().SelectMany(d => d.Select(kv => $"{kv.Key}={kv.Value}")));
        Assert.DoesNotContain("Senha@Atual1", text);
        Assert.DoesNotContain("Nova@Senha22", text);
        Assert.DoesNotContain("hash:", text);
        Assert.DoesNotContain("Errada#77x", text);
    }

    // ── Troca obrigatória (POST /auth/login/change-password) ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Troca_obrigatoria_grava_e_abre_a_sessao()
    {
        var user = AddUser(mustChange: true);
        AddSessions(user.Id, 2);

        var result = await _service.CompleteRequiredPasswordChangeAsync(" ana ", new PasswordChangeInput("Senha@Atual1", "Nova@Senha22"), null, null, Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(("ana", 900), (result.Value.User.Login, result.Value.ExpiresIn));
        Assert.False(user.MustChangePassword);
        Assert.Equal("hash:Nova@Senha22", user.PasswordHash);
        Assert.Single(_repository.Tokens);
        Assert.Equal(["troca_senha", "login_sucesso"], _audit.Actions);
        var values = Assert.IsType<Dictionary<string, object?>>(_audit.Entries[0].NewValues);
        Assert.Equal("primeiro_acesso", values["origem"]);
        Assert.Equal(true, values["troca_obrigatoria"]);
        Assert.Equal(2, values["sessoes_encerradas"]);
    }

    [Fact]
    public async Task Troca_obrigatoria_sem_login_usuario_inexistente_e_inativo()
    {
        AddUser("bloqueado", status: UserStatus.Bloqueado, mustChange: true, id: 6);
        var input = new PasswordChangeInput("Senha@Atual1", "Nova@Senha22");

        var noLogin = await _service.CompleteRequiredPasswordChangeAsync("   ", input, null, null, Ct);
        Assert.Equal(("VALIDATION_ERROR", "Informe o login."), (noLogin.Error!.Code, noLogin.Error.Message));
        Assert.Equal("login", Assert.Single(noLogin.Error.DetailsOrEmpty)["field"]);

        var unknown = await _service.CompleteRequiredPasswordChangeAsync("ninguem", input, null, null, Ct);
        Assert.Equal((400, "INVALID_CREDENTIALS", "Credenciais inválidas."), (unknown.Error!.Status, unknown.Error.Code, unknown.Error.Message));

        var inactive = await _service.CompleteRequiredPasswordChangeAsync("bloqueado", input, null, null, Ct);
        Assert.Equal((403, "USER_INACTIVE", "Acesso negado. Usuário com status: BLOQUEADO"),
            (inactive.Error!.Status, inactive.Error.Code, inactive.Error.Message));
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Conta_que_nao_precisa_trocar_so_responde_409_depois_de_conferir_a_senha()
    {
        AddUser();

        var wrong = await _service.CompleteRequiredPasswordChangeAsync("ana", new PasswordChangeInput("errada", "Nova@Senha22"), null, null, Ct);
        Assert.Equal((400, "INVALID_CREDENTIALS"), (wrong.Error!.Status, wrong.Error.Code));

        var right = await _service.CompleteRequiredPasswordChangeAsync("ana", new PasswordChangeInput("Senha@Atual1", "Nova@Senha22"), null, null, Ct);
        Assert.Equal((409, "PASSWORD_CHANGE_NOT_REQUIRED", "Esta conta não precisa trocar a senha agora. Entre com a sua senha."),
            (right.Error!.Status, right.Error.Code, right.Error.Message));
        Assert.Equal("hash:Senha@Atual1", _repository.Users[0].PasswordHash);
    }

    [Fact]
    public async Task Conferencia_do_409_usa_o_String_da_senha_atual()
    {
        var user = AddUser();
        user.PasswordHash = "hash:12345678";

        // currentPassword numérico: a troca vê "" (não é texto), mas a conferência do 409 usa String(12345678).
        var result = await _service.CompleteRequiredPasswordChangeAsync("ana",
            new PasswordChangeInput(null, "Nova@Senha22") { CurrentPasswordAsText = "12345678" }, null, null, Ct);

        Assert.Equal("PASSWORD_CHANGE_NOT_REQUIRED", result.Error!.Code);
    }

    [Fact]
    public async Task Troca_obrigatoria_de_conta_de_rede_e_403()
    {
        AddUser(authType: UserAuthType.ActiveDirectory);

        var result = await _service.CompleteRequiredPasswordChangeAsync("ana", new PasswordChangeInput("x", "Nova@Senha22"), null, null, Ct);

        Assert.Equal("PASSWORD_CHANGE_NOT_ALLOWED", result.Error!.Code);
    }

    // ── Logout ───────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Logout_revoga_o_refresh_token_e_registra()
    {
        var user = AddUser();
        var session = (await _service.LoginAsync("ana", "Senha@Atual1", null, null, Ct)).Session!;
        _audit.Entries.Clear();

        var result = await _service.LogoutAsync(session.RefreshToken, "10.0.0.1", "ua", Ct);

        Assert.True(result.IsSuccess);
        Assert.Empty(_repository.Tokens);
        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(("logout", "users", AuditResult.Success, user.Id, user.Id),
            (audit.Action, audit.Entity, audit.Result, audit.ActorUserId!.Value, audit.RecordId!.Value));

        var again = await _service.LogoutAsync(session.RefreshToken, null, null, Ct);
        Assert.Equal("LOGOUT_TOKEN_NOT_FOUND", Assert.Single(again.Error!.DetailsOrEmpty)["code"]);
    }

    [Theory]
    [InlineData("", "LOGOUT_TOKEN_MISSING", 400, "Refresh token não informado.", null, "Refresh token ausente.")]
    [InlineData("lixo", "LOGOUT_TOKEN_INVALID", 401, "Refresh token inválido.", null, "Refresh token inválido.")]
    [InlineData("forjado:5", "LOGOUT_TOKEN_NOT_FOUND", 401, "Refresh token inválido ou já revogado.", 5, "Refresh token nao localizado ou ja revogado.")]
    public async Task Logout_recusado(string token, string code, int status, string message, int? actor, string reason)
    {
        AddUser();

        var result = await _service.LogoutAsync(token, null, null, Ct);

        Assert.Equal((status, "BAD_REQUEST", message), (result.Error!.Status, result.Error.Code, result.Error.Message));
        Assert.Equal(code, Assert.Single(result.Error.DetailsOrEmpty)["code"]);
        var audit = Assert.Single(_audit.Entries);
        Assert.Equal(("logout_token_invalido", "refresh_tokens", AuditResult.Error, actor), (audit.Action, audit.Entity, audit.Result, audit.ActorUserId));
        Assert.Equal(reason, Assert.IsType<Dictionary<string, object?>>(audit.OldValues)["reason"]);
    }

    [Fact]
    public async Task Refresh_token_antigo_em_bcrypt_nao_casa()
    {
        var user = AddUser();
        var token = _tokens.CreateRefreshToken(user.Id).Token;
        _repository.Tokens.Add(new RefreshToken { UserId = user.Id, TokenHash = "$2b$10$KvrAq6IEjrQkwd7czYSK..VZjBkqoDHR07/kjFZTPiyFWsqo2nVle", ExpiresAt = _clock.Now.AddDays(1) });

        var result = await _service.RefreshAsync(token, null, null, Ct);

        Assert.Equal("REFRESH_TOKEN_REVOKED", Assert.Single(result.Error!.DetailsOrEmpty)["code"]);
    }

    [Fact]
    public async Task Usuario_removido_na_troca_voluntaria_e_404()
    {
        var result = await _service.ChangeOwnPasswordAsync(99, new PasswordChangeInput("a", "b"), null, null, Ct);

        Assert.Equal((404, "USER_NOT_FOUND", "Usuário não encontrado."), (result.Error!.Status, result.Error.Code, result.Error.Message));
    }
}
