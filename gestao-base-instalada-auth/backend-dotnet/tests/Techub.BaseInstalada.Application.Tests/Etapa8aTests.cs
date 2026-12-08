using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Comum;
using Techub.BaseInstalada.Application.Papeis;
using Techub.BaseInstalada.Application.Usuarios;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Tests;

/// <summary>Regras puras da etapa 8a (administração de acesso), conferidas com o comportamento do JavaScript/MySQL do Node.</summary>
public sealed class Etapa8aTests
{
    [Theory]
    [InlineData("12abc", 12)]
    [InlineData(" -3", -3)]
    [InlineData("1e5", 1)]
    [InlineData("+7", 7)]
    [InlineData(" 5", 5)]
    [InlineData("99999999999", 99999999999)]
    [InlineData("2.9", 2)]
    public void JsParseInt_e_o_parseInt_do_JavaScript_como_numero(string text, double expected) =>
        Assert.Equal(expected, NodeCompat.JsParseInt(text));

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("-")]
    [InlineData(null)]
    public void JsParseInt_sem_digito_e_NaN(string? text) => Assert.True(double.IsNaN(NodeCompat.JsParseInt(text)));

    [Theory]
    [InlineData("ativo", "ATIVO")]
    [InlineData("Bloqueado", "BLOQUEADO")]
    [InlineData("PÊNDENTE", "PENDENTE")] // _ai_ci: sem acento
    [InlineData("ATIVO ", null)]          // NO PAD: espaço no fim não casa
    [InlineData("SUSPENSO", null)]
    public void EnumMember_reproduz_o_ENUM_do_MySQL_com_collation_ai_ci(string value, string? expected) =>
        Assert.Equal(expected, MySqlCompat.EnumMember(value, UsuarioRules.Statuses));

    [Theory]
    [InlineData("5abc", 5)]
    [InlineData(" 7", 7)]
    [InlineData("1e1", 10)]
    [InlineData(".5", 0.5)]
    [InlineData("abc", 0)]
    [InlineData("Infinity", 0)]
    public void Texto_comparado_com_coluna_numerica_como_o_MySQL(string text, double expected) => Assert.Equal(expected, MySqlCompat.ToNumber(text));

    [Fact]
    public void Chave_inteira_do_texto_so_quando_o_numero_e_inteiro()
    {
        Assert.Equal(2L, MySqlCompat.ToIntegerKey("2abc"));
        Assert.Equal(0L, MySqlCompat.ToIntegerKey("abc"));
        Assert.Null(MySqlCompat.ToIntegerKey("1.5"));
    }

    [Theory]
    [InlineData(" Ana ", "Ana")]
    [InlineData("  ", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("﻿x ", "x")]
    public void SanitizeText_e_o_trim_do_JavaScript(string? value, string? expected) => Assert.Equal(expected, UsuarioRules.SanitizeText(value));

    [Fact]
    public void Catalogo_de_permissoes_e_ordenacao_do_Node()
    {
        Assert.Equal(new PermissionCatalog.Meta("administracao", "Administracao", "Usuarios", 10), PermissionCatalog.For("usuarios"));
        Assert.Equal(new PermissionCatalog.Meta("outros", "Outros", "ativos", 999), PermissionCatalog.For("ativos"));
        PermissionMatrixItemDto Item(int id, string module)
        {
            var meta = PermissionCatalog.For(module);
            return new PermissionMatrixItemDto(id, module, null, false, false, false, false, meta.ParentKey, meta.ParentLabel, meta.DisplayName, meta.SortOrder);
        }
        var sorted = PermissionCatalog.Sort([Item(1, "projetos"), Item(2, "auditoria"), Item(3, "base_instalada"), Item(4, "usuarios"), Item(5, "projetos")]);
        Assert.Equal([4, 2, 3, 1, 5], sorted.Select(i => i.Id)); // ordem do catálogo; depois o nome; empate estável
    }

    [Fact]
    public void Valores_da_trilha_lidos_como_o_mysql2_e_mascarados()
    {
        Assert.Null(AuditLogQueryService.Values(null));
        foreach (var falsy in new[] { "null", "false", "0", "\"\"" }) Assert.Null(AuditLogQueryService.Values(falsy));
        Assert.Equal("""{"a":1}""", AuditLogQueryService.Values("""{"a":1}""")!.ToJsonString());
        Assert.Equal("\"texto\"", AuditLogQueryService.Values("\"texto\"")!.ToJsonString());
        Assert.Equal("""{"senha":"***MASKED***"}""", AuditLogQueryService.Values("\"{\\\"senha\\\":\\\"x\\\"}\"")!.ToJsonString());
        Assert.Equal("\"nao json\"", AuditLogQueryService.Values("nao json")!.ToJsonString());
    }

    [Theory]
    [InlineData(null, "127.0.0.1")]
    [InlineData("::1", "127.0.0.1")]
    [InlineData("::ffff:10.1.2.3", "10.1.2.3")]
    [InlineData(" localhost ", "127.0.0.1")]
    [InlineData("200.1.1.1", "200.1.1.1")]
    public void Ip_normalizado_como_o_AuditService_do_Node(string? ip, string expected) => Assert.Equal(expected, AuditIp.Normalize(ip));

    [Fact]
    public void Registro_da_trilha_na_transacao_com_a_mascara_a_BU_e_os_ids_da_requisicao()
    {
        // AuditService.logWith do Node de 30/11 (item 54): a mesma linha do AuditService.log, dentro da transação.
        var request = new LongUserAgentRequest();
        var businessUnit = new BusinessUnitContext();
        businessUnit.Activate(3);
        var row = new DirectAuditLog(new FakeCurrentUser(7), businessUnit, request, new FixedClock(new DateTime(2026, 11, 30, 22, 0, 0)))
            .Create("edicao_usuario_manual", "users", 9, 9, new AuditValues { ["email"] = "ana@techub.com.br" },
                new AuditValues { ["department"] = null, ["password_hash"] = "x" });
        Assert.Equal((7, 9, 9, (int?)3, "req_x", "corr_x", "SUCCESS", "127.0.0.1"),
            (row.ActorUserId!.Value, row.TargetUserId!.Value, row.RecordId!.Value, row.BusinessUnitId, row.RequestId, row.CorrelationId, row.Result, row.IpAddress));
        Assert.Equal("""{"email":"an***@t***.com.br"}""", row.OldValues);
        Assert.Equal("""{"department":null,"password_hash":"***MASKED***"}""", row.NewValues);
        Assert.Equal(255, row.UserAgent!.Length);
        Assert.Equal(new DateTime(2026, 11, 30, 22, 0, 0), row.CreatedAt);

        // Sem BU ativa (rota administrativa sem cabeçalho) = sem BU; sem valores = null.
        var semBu = new DirectAuditLog(new FakeCurrentUser(7), new BusinessUnitContext(), request, new FixedClock(DateTime.Now)).Create("x", "users", null, 9);
        Assert.Equal(((int?)null, (string?)null, (string?)null), (semBu.BusinessUnitId, semBu.OldValues, semBu.NewValues));
    }

    // ── Correções do Node de 30/11 (etapa 9a, item a item: UserAdminRules.ts e etapa8a-correcoes.test.ts) ─────────────────

    [Theory]
    [InlineData("5", 5L)]
    [InlineData("007", 7L)]
    [InlineData("9007199254740991", 9007199254740991L)]
    [InlineData("5abc", null)]
    [InlineData("0", null)]
    [InlineData("-1", null)]
    [InlineData("1.5", null)]
    [InlineData("", null)]
    [InlineData(" 5", null)]
    [InlineData("99999999999999999999", null)]
    [InlineData("٣", null)] // \d do JavaScript: só dígitos ASCII
    [InlineData(null, null)]
    public void ParseStrictId_de_texto_so_inteiro_positivo(string? value, long? expected) => Assert.Equal(expected, UserAdminRules.ParseStrictId(value));

    [Theory]
    [InlineData("12", 12L)]
    [InlineData("1.0", 1L)]
    [InlineData("1e3", 1000L)]
    [InlineData("\"12\"", 12L)]
    [InlineData("1.5", null)]
    [InlineData("0", null)]
    [InlineData("-0", null)]
    [InlineData("null", null)]
    [InlineData("true", null)]
    [InlineData("[\"5\"]", null)]
    [InlineData("{}", null)]
    public void ParseStrictId_de_JSON(string json, long? expected) =>
        Assert.Equal(expected, UserAdminRules.ParseStrictId(System.Text.Json.JsonDocument.Parse(json).RootElement.Clone()));

    [Fact]
    public void Login_master_status_e_tipo_de_autenticacao_normalizados()
    {
        Assert.True(UserAdminRules.IsMasterLogin("master"));
        Assert.True(UserAdminRules.IsMasterLogin(" MASTER "));
        Assert.False(UserAdminRules.IsMasterLogin("master2"));
        Assert.False(UserAdminRules.IsMasterLogin(null));
        Assert.Equal(("BLOQUEADO", "ATIVO", (string?)null), (UserAdminRules.NormalizeUserStatus("bloqueado"), UserAdminRules.NormalizeUserStatus(" Ativo "),
            UserAdminRules.NormalizeUserStatus("suspenso")));
        Assert.Null(UserAdminRules.NormalizeUserStatus(System.Text.Json.JsonDocument.Parse("1").RootElement.Clone()));
        Assert.Equal(("local", "ad", (string?)null), (UserAdminRules.NormalizeAuthType("LOCAL"), UserAdminRules.NormalizeAuthType("AD"),
            UserAdminRules.NormalizeAuthType("ldap")));
    }

    [Fact]
    public void Situacao_do_master_e_da_propria_conta_protegidas()
    {
        var master = new Domain.Acesso.User { Login = "master", Status = "ATIVO" }.WithId(2);
        var propria = new Domain.Acesso.User { Login = "ana", Status = "ATIVO" }.WithId(1);
        Assert.Equal(UserAdminMessages.MasterStatus, UserAdminRules.StatusChangeError(master, 1, "BLOQUEADO")?.Message);
        Assert.Equal("status", UserAdminRules.StatusChangeError(master, 1, "BLOQUEADO")?.DetailsOrEmpty[0]["field"] as string);
        Assert.Equal(UserAdminMessages.SelfStatus, UserAdminRules.StatusChangeError(propria, 1, "INATIVO")?.Message);
        Assert.Null(UserAdminRules.StatusChangeError(master, 1, "ATIVO")); // mesma situação
        master.Status = "BLOQUEADO";
        Assert.Null(UserAdminRules.StatusChangeError(master, 1, "ATIVO")); // master bloqueado antes da proteção volta a ATIVO
        Assert.NotNull(UserAdminRules.StatusChangeError(master, 1, "INATIVO"));
        Assert.Null(UserAdminRules.StatusChangeError(new Domain.Acesso.User { Login = "x", Status = "ATIVO" }.WithId(7), 1, "BLOQUEADO"));
    }

    [Fact]
    public void Paginacao_com_padrao_e_teto_de_100()
    {
        Assert.Equal((1L, 20, 0d), UserAdminRules.ResolvePagination("0", "abc", UserAdminRules.AuditListLimit));
        Assert.Equal((3L, 100, 200d), UserAdminRules.ResolvePagination("3", "1000000", UserAdminRules.UserListLimit));
        Assert.Equal((1L, 10, 0d), UserAdminRules.ResolvePagination(null, "0", UserAdminRules.UserListLimit));
        Assert.Equal((1L, 15, 0d), UserAdminRules.ResolvePagination("-2", "15", UserAdminRules.AuditListLimit));
    }

    [Fact]
    public void Conflitos_com_registro_ativo_e_excluido()
    {
        Assert.Null(UserAdminRules.IdentityConflictError("email", null));
        var ativo = UserAdminRules.IdentityConflictError("email", new UniqueKeyHolder(3, false))!;
        Assert.Equal((Core.Application.Results.ErrorType.Validation, UserAdminMessages.EmailInUse, "email"), (ativo.Type, ativo.Message, ativo.DetailsOrEmpty[0]["field"] as string));
        var excluido = UserAdminRules.IdentityConflictError("login", new UniqueKeyHolder(3, true))!;
        Assert.Equal((Core.Application.Results.ErrorType.Conflict, UserAdminMessages.LoginDeleted, "login"), (excluido.Type, excluido.Message, excluido.DetailsOrEmpty[0]["field"] as string));
        Assert.Equal(UserAdminMessages.RoleNameDeleted, UserAdminRules.RoleNameConflictError(new UniqueKeyHolder(9, true))?.Message);
        Assert.Equal(UserAdminMessages.RoleNameInUse, UserAdminRules.RoleNameConflictError(new UniqueKeyHolder(9, false))?.Message);
        Assert.Equal(("login", Core.Application.Results.ErrorType.Conflict), (UserAdminRules.DuplicateEntryError("users_login_unique")?.DetailsOrEmpty[0]["field"] as string,
            UserAdminRules.DuplicateEntryError("users_login_unique")?.Type));
        Assert.Null(UserAdminRules.DuplicateEntryError("outro_indice"));
    }

    private static System.Text.Json.JsonElement Json(string json) => System.Text.Json.JsonDocument.Parse(json).RootElement.Clone();

    private static (string? Message, string? Field) NormalizeError(string json, bool requireAccessMode = true)
    {
        var result = UserAdminRules.NormalizeBuAccessConfigs(Json(json), BuAccessRaw.FromAccessItem, requireAccessMode, AccessFieldNames.Access);
        return (result.Error?.Message, result.Error?.DetailsOrEmpty.FirstOrDefault()?["field"] as string);
    }

    [Fact]
    public void Vinculos_normalizados_com_os_erros_nos_campos()
    {
        foreach (var mode in new[] { "\"project_restricted\"", "\"TODOS\"", "1" })
            Assert.Equal((UserAdminMessages.AccessModeInvalid, "accessMode"), NormalizeError($$"""[{"businessUnitId":1,"roleId":2,"accessMode":{{mode}},"projectIds":[3]}]"""));
        // AJ-USR-02: abrangência ausente (ou nula/vazia) = a mensagem da abrangência obrigatória, no mesmo campo.
        foreach (var mode in new[] { "null", "\"\"" })
            Assert.Equal((UserAdminMessages.AbrangenciaObrigatoria, "accessMode"), NormalizeError($$"""[{"businessUnitId":1,"roleId":2,"accessMode":{{mode}},"projectIds":[3]}]"""));
        Assert.Equal((UserAdminMessages.AbrangenciaObrigatoria, "accessMode"), NormalizeError("""[{"businessUnitId":1,"roleId":2}]"""));
        Assert.Equal((UserAdminMessages.BusinessUnitRequired, "businessUnitId"), NormalizeError("""[{"roleId":2,"accessMode":"GLOBAL_BU"}]"""));
        Assert.Equal((UserAdminMessages.BusinessUnitInvalid, "businessUnitId"), NormalizeError("""[{"businessUnitId":"5abc","roleId":2,"accessMode":"GLOBAL_BU"}]"""));
        Assert.Equal((UserAdminMessages.RoleRequired, "roleId"), NormalizeError("""[{"businessUnitId":1,"roleId":"","accessMode":"GLOBAL_BU"}]"""));
        Assert.Equal((UserAdminMessages.RoleInvalid, "roleId"), NormalizeError("""[{"businessUnitId":1,"roleId":1.5,"accessMode":"GLOBAL_BU"}]"""));
        Assert.Equal((UserAdminMessages.LinkInvalid, "businessUnits"), NormalizeError("[null]"));
        Assert.Equal((UserAdminMessages.LinksNotArray, "businessUnits"), NormalizeError("{}"));
        Assert.Equal((UserAdminMessages.ProjectIdsInvalid, "projectIds"), NormalizeError("""[{"businessUnitId":1,"roleId":2,"accessMode":"PROJECT_RESTRICTED","projectIds":"3"}]"""));
        Assert.Equal((UserAdminMessages.ProjectIdsInvalid, "projectIds"), NormalizeError("""[{"businessUnitId":1,"roleId":2,"accessMode":"PROJECT_RESTRICTED","projectIds":[3,"x"]}]"""));
        Assert.Equal((UserAdminMessages.DuplicateBusinessUnits, "businessUnits"),
            NormalizeError("""[{"businessUnitId":1,"roleId":2,"accessMode":"GLOBAL_BU"},{"businessUnitId":"1","roleId":3,"accessMode":"GLOBAL_BU"}]"""));

        var ok = UserAdminRules.NormalizeBuAccessConfigs(Json("""[{"businessUnitId":"1","roleId":2,"accessMode":"GLOBAL_BU","projectIds":[9]},{"businessUnitId":3,"roleId":"4","accessMode":"PROJECT_RESTRICTED","projectIds":[5,5,"6"]}]"""),
            BuAccessRaw.FromAccessItem, true, AccessFieldNames.Access).Value;
        Assert.Equal([(1L, 2L, "GLOBAL_BU", ""), (3L, 4L, "PROJECT_RESTRICTED", "5,6")],
            ok.Select(c => (c.BusinessUnitId, c.RoleId, c.AccessMode ?? "", string.Join(",", c.ProjectIds))));

        // Cadastro: modo opcional (sem modo = nenhuma linha de projeto), nomes snake_case com o ?? do Node, erros no campo businessUnits.
        var create = UserAdminRules.NormalizeBuAccessConfigs(Json("""[{"business_unit_id":null,"businessUnitId":4,"role_id":2}]"""),
            BuAccessRaw.FromCreateItem, false, AccessFieldNames.CreateLinks).Value;
        Assert.Equal((4L, 2L, (string?)null), (create[0].BusinessUnitId, create[0].RoleId, create[0].AccessMode));
        Assert.Empty(UserAdminRules.ProjectAccessRows(7, create));
        var createError = UserAdminRules.NormalizeBuAccessConfigs(Json("""[{"business_unit_id":"abc","role_id":2}]"""), BuAccessRaw.FromCreateItem, false,
            AccessFieldNames.CreateLinks).Error!;
        Assert.Equal((UserAdminMessages.BusinessUnitInvalid, "businessUnits"), (createError.Message, createError.DetailsOrEmpty[0]["field"] as string));
    }

    [Fact]
    public void Linhas_de_acesso_por_projeto_de_cada_modo()
    {
        var rows = UserAdminRules.ProjectAccessRows(7, [
            new NormalizedBuAccess(1, 2, "GLOBAL_BU", []),
            new NormalizedBuAccess(3, 2, "PROJECT_RESTRICTED", [10, 11]),
            new NormalizedBuAccess(4, 2, null, []),
        ]);
        Assert.Equal([(1, (int?)null, "GLOBAL_BU"), (3, 10, "PROJECT_RESTRICTED"), (3, 11, "PROJECT_RESTRICTED")],
            rows.Select(r => (r.BusinessUnitId, r.ProjetoId, r.AccessType)));
        Assert.All(rows, r => Assert.True(r.Ativo && r.UserId == 7));
    }

    [Fact]
    public void Politica_de_senha_com_o_sujeito_do_cadastro()
    {
        // checkPasswordPolicy(..., 'A senha') do cadastro pelo administrador; a troca continua "A nova senha".
        Assert.StartsWith("A nova senha precisa ter", Auth.PasswordRules.Check("abc", Auth.PasswordPolicyDto.Default));
        Assert.Equal("A senha precisa ter uma letra maiúscula, um número e um caractere especial (ex.: ! @ # $ %).",
            Auth.PasswordRules.Check("abcdefgh", Auth.PasswordPolicyDto.FromConfig("TRUE"), "A senha"));
        Assert.Equal("A senha precisa ter um número.", Auth.PasswordRules.Check("abcdefgh", Auth.PasswordPolicyDto.FromConfig("false"), "A senha"));
        Assert.Equal("A senha pode ter no máximo 64 caracteres.",
            Auth.PasswordRules.Check("Aa1@" + new string('x', 70), Auth.PasswordPolicyDto.FromConfig("false"), "A senha"));
    }

    private sealed class LongUserAgentRequest : IRequestContext
    {
        public string? RequestId => "req_x";
        public string? CorrelationId => "corr_x";
        public string? IpAddress => "::1";
        public string? UserAgent => new('a', 300);
        public string? Method => "PATCH";
        public string? Path => "/api/users/9";
    }
}
