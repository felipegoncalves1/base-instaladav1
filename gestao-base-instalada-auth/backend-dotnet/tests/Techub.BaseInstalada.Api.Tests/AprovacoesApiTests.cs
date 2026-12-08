using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Aprovacoes;
using Techub.BaseInstalada.Domain.Acesso;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Aprovação de cadastro (etapa 8b), comparada ao ApprovalController/ApprovalService do Node: rotas públicas do link (o token é a autorização)
/// e as administrativas com a autorização legada <c>authorizePermission('aprovacao_usuarios', ...)</c>.
/// </summary>
public sealed class AprovacoesApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _s = null!;
    private int _pendente;
    private int _pedido;
    private int _operador;
    private const string Token = "11111111-2222-4333-8444-555555555555";

    public async ValueTask InitializeAsync()
    {
        _s = await factory.ResetAsync();
        await factory.GrantAdminAsync("aprovacao_usuarios");
        // Bloco B01 (AJ-USR-01): a passagem do Administrador sem empresa saiu; "admin" usa as rotas administrativas como administrador global.
        await factory.GrantGlobalAdminAsync(_s.Admin);
        factory.Time.Set(new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.FromHours(-3)));
        (_pendente, _pedido, _operador) = await factory.WithDbAsync(async db =>
        {
            var user = new User
            {
                Name = "Maria Pendente", Email = "maria@empresa.com.br", Login = "maria", Status = UserStatus.Pendente, AuthType = "local",
                Position = "Analista", Department = "TI", CreatedAt = new DateTime(2026, 11, 29, 9, 0, 0),
            };
            var semPedido = new User
            {
                Name = "Zé Sem Pedido", Email = "ze@empresa.com.br", Login = "ze", Status = UserStatus.Pendente, AuthType = "ad",
                CreatedAt = new DateTime(2026, 11, 28, 9, 0, 0),
            };
            db.Users.AddRange(user, semPedido);
            await db.SaveChangesAsync(Ct);
            var request = new ApprovalRequest { UserId = user.Id, Status = "PENDENTE", RequestedAt = new DateTime(2026, 11, 29, 9, 0, 0) };
            db.ApprovalRequests.Add(request);
            await db.SaveChangesAsync(Ct);
            // Item 1 (Node de 30/11): o banco guarda o SHA-256; o link leva o texto.
            db.ApprovalTokens.Add(new ApprovalToken { RequestId = request.Id, Token = OneTimeTokens.Hash(Token), ExpiresAt = new DateTime(2026, 12, 1, 9, 0, 0) });
            var operador = await db.Roles.SingleAsync(r => r.Name == "Operador", Ct);
            await db.SaveChangesAsync(Ct);
            return (user.Id, request.Id, (int)operador.Id);
        });
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Public() => factory.CreateClient();

    private HttpClient Admin() => factory.ClientFor(_s.Admin, "admin");

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(Task<HttpResponseMessage> request)
    {
        var response = await request;
        return (response.StatusCode, await response.JsonAsync());
    }

    private Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(HttpClient client, string url, string json) =>
        SendAsync(client.PostAsync(url, Http.Body(json), Ct));

    private Task<User> UserAsync(int id) => factory.WithDbAsync(db => db.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == id, Ct));

    // ── Link do e-mail ─────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Link_valida_e_aprova_com_o_perfil_escolhido_e_o_token_vale_uma_vez()
    {
        var (status, body) = await SendAsync(Public().GetAsync($"/api/approval/validate/{Token}", Ct));
        Assert.Equal(HttpStatusCode.OK, status);
        var data = body.AssertSuccess("Token válido.");
        Assert.Equal($$$"""{"request":{"id":{{{_pedido}}},"status":"PENDENTE","requested_at":"2026-11-29T12:00:00.000Z"},"user":{"id":{{{_pendente}}},"name":"Maria Pendente","email":"maria@empresa.com.br","login":"maria","auth_type":"local","position":"Analista","department":"TI"}}""",
            data.GetRawText());

        // role_id/business_unit_id pelo parseInt ("1abc" = 1). Sem autor (item 9: antes o usuário 1); a trilha leva via "link".
        (status, body) = await PostAsync(Public(), $"/api/approval/approve/{Token}", $$"""{"role_id":"{{_operador}}abc","business_unit_id":{{_s.Bu1}}}""");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(JsonValueKind.Null, body.AssertSuccess("Usuário aprovado e ativado com sucesso.").ValueKind);
        var (user, request, token, link) = await factory.WithDbAsync(async db => (await db.Users.SingleAsync(u => u.Id == _pendente, Ct),
            await db.ApprovalRequests.SingleAsync(r => r.Id == _pedido, Ct), await db.ApprovalTokens.SingleAsync(Ct),
            await db.UserBusinessUnits.SingleAsync(u => u.UserId == _pendente, Ct)));
        Assert.Equal(UserStatus.Ativo, user.Status);
        Assert.Equal(("APROVADO", (int?)null, new DateTime(2026, 11, 30, 10, 0, 0)), (request.Status, request.ActionedBy, request.ActionedAt!.Value));
        Assert.Equal(new DateTime(2026, 11, 30, 10, 0, 0), token.UsedAt);
        Assert.Equal((_s.Bu1, (long)_operador), (link.BusinessUnitId, link.RoleId));
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(Ct));
        Assert.Equal(("aprovacao_rejeicao_usuario", "approval_requests", _pedido, (int?)null, _pendente, (int?)null),
            (trilha.Action, trilha.Entity, trilha.RecordId!.Value, trilha.ActorUserId, trilha.TargetUserId!.Value, trilha.BusinessUnitId));
        Assert.Equal(("""{"status":"PENDENTE"}""", $$"""{"status":"APROVADO","roleId":{{_operador}},"buId":{{_s.Bu1}},"via":"link"}"""), (trilha.OldValues, trilha.NewValues));
        Assert.True(trilha.RequestId is { Length: > 0 }); // AuditService.logWith: a linha do log com os ids da requisição, na transação

        // Uso único.
        (await SendAsync(Public().GetAsync($"/api/approval/validate/{Token}", Ct))).Body.AssertError("VALIDATION_ERROR", "Este link de aprovação já foi utilizado.");
        (await PostAsync(Public(), $"/api/approval/approve/{Token}", """{"role_id":1,"business_unit_id":1}""")).Body
            .AssertError("VALIDATION_ERROR", "Este link de aprovação já foi utilizado.");

        // O valor gravado (o hash) não serve de token.
        (await SendAsync(Public().GetAsync($"/api/approval/validate/{OneTimeTokens.Hash(Token)}", Ct))).Body.AssertError("VALIDATION_ERROR", "Link de aprovação inválido.");
    }

    [Fact]
    public async Task Link_com_token_antigo_em_texto_puro_continua_valendo()
    {
        // Linha gravada antes da correção (UUID em texto puro): achada pelo próprio texto até expirar — os dois backends convivem com as antigas.
        const string antigo = "22222222-3333-4444-8555-666666666666";
        await factory.WithDbAsync(async db =>
        {
            db.ApprovalTokens.Add(new ApprovalToken { RequestId = _pedido, Token = antigo, ExpiresAt = new DateTime(2026, 12, 1, 9, 0, 0) });
            return await db.SaveChangesAsync(Ct);
        });
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(Public().GetAsync($"/api/approval/validate/%20{antigo}%20", Ct))).Status); // aparado
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Public(), $"/api/approval/approve/{antigo}", $$"""{"role_id":{{_operador}},"business_unit_id":{{_s.Bu1}}}""")).Status);
        Assert.NotNull((await factory.WithDbAsync(db => db.ApprovalTokens.SingleAsync(t => t.Token == antigo, Ct))).UsedAt);
    }

    [Fact]
    public async Task Link_recusa_como_o_Node_sem_gravar_pela_metade()
    {
        (await SendAsync(Public().GetAsync("/api/approval/validate/nao-existe", Ct))).Body.AssertError("VALIDATION_ERROR", "Link de aprovação inválido.");
        foreach (var json in new[] { "{}", """{"role_id":1}""", """{"role_id":0,"business_unit_id":1}""", """{"role_id":"","business_unit_id":1}""" })
            (await PostAsync(Public(), $"/api/approval/approve/{Token}", json)).Body.AssertError("BAD_REQUEST", "Parâmetros obrigatórios ausentes.");

        // Id que não é inteiro positivo: 400 "Erro ao aprovar usuário."; perfil ou BU inexistente/excluído: 400 no campo (o assertApprovalTargets do
        // Node de 30/11 — antes o link aceitava perfil/BU excluídos e só o insert do vínculo falhava). Nada gravado.
        (await PostAsync(Public(), $"/api/approval/approve/{Token}", $$"""{"role_id":{{_operador}},"business_unit_id":"abc"}""")).Body
            .AssertError("VALIDATION_ERROR", "Erro ao aprovar usuário.");
        var perfilExcluido = await factory.WithDbAsync(async db =>
        {
            var role = new Role { Name = "Perfil excluído", DeletedAt = new DateTime(2026, 11, 1) };
            db.Roles.Add(role);
            await db.SaveChangesAsync(Ct);
            return role.Id;
        });
        foreach (var (json, field, message) in new[]
                 {
                     ("""{"role_id":999,"business_unit_id":1}""", "role_id", "Papel não encontrado."),
                     ($$"""{"role_id":{{perfilExcluido}},"business_unit_id":{{_s.Bu1}}}""", "role_id", "Papel não encontrado."),
                     ($$"""{"role_id":{{_operador}},"business_unit_id":999}""", "business_unit_id", "Business Unit não encontrada."),
                     ($$"""{"role_id":{{_operador}},"business_unit_id":{{_s.BuExcluida}}}""", "business_unit_id", "Business Unit não encontrada."),
                 })
        {
            var detail = Assert.Single((await PostAsync(Public(), $"/api/approval/approve/{Token}", json)).Body.AssertError("VALIDATION_ERROR", message)
                .GetProperty("details").EnumerateArray());
            Assert.Equal((field, message), (detail.GetProperty("field").GetString(), detail.GetProperty("message").GetString()));
        }
        Assert.Equal(UserStatus.Pendente, (await UserAsync(_pendente)).Status);
        Assert.Null((await factory.WithDbAsync(db => db.ApprovalTokens.SingleAsync(Ct))).UsedAt);

        // Rejeição pelo link: motivo obrigatório (texto), até 255 (a coluna; no Node, erro do banco → 400 da rota).
        foreach (var json in new[] { "{}", """{"rejection_reason":""}""" })
            (await PostAsync(Public(), $"/api/approval/reject/{Token}", json)).Body.AssertError("BAD_REQUEST", "Parâmetros obrigatórios ausentes.");
        (await PostAsync(Public(), $"/api/approval/reject/{Token}", """{"rejection_reason":5}""")).Body.AssertError("INVALID_JSON", "Payload JSON inválido.");
        (await PostAsync(Public(), $"/api/approval/reject/{Token}", JsonSerializer.Serialize(new { rejection_reason = new string('m', 256) }))).Body
            .AssertError("VALIDATION_ERROR", "Erro ao rejeitar usuário.");

        var (status, body) = await PostAsync(Public(), $"/api/approval/reject/{Token}", """{"rejection_reason":"Cadastro duplicado"}""");
        Assert.Equal(HttpStatusCode.OK, status);
        body.AssertSuccess("Solicitação de usuário rejeitada.");
        var (user, request) = await factory.WithDbAsync(async db => (await db.Users.SingleAsync(u => u.Id == _pendente, Ct),
            await db.ApprovalRequests.SingleAsync(r => r.Id == _pedido, Ct)));
        Assert.Equal((UserStatus.Inativo, "REJEITADO", "Cadastro duplicado", (int?)null), (user.Status, request.Status, request.RejectionReason, request.ActionedBy));
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(Ct));
        Assert.Equal("""{"status":"REJEITADO","reason":"Cadastro duplicado","via":"link"}""", trilha.NewValues);
        Assert.Null(trilha.ActorUserId);
        // Item 13: depois do commit, o aviso de rejeição ao usuário (antes ninguém era avisado).
        var (_, aviso) = Assert.Single(factory.Email.Sent);
        Assert.Equal(("maria@empresa.com.br", "[Base Instalada] Solicitação de acesso rejeitada"), (aviso.To, aviso.Subject));
        Assert.Contains("<p>Motivo: Cadastro duplicado</p>", aviso.Html);
        (await SendAsync(Public().GetAsync($"/api/approval/validate/{Token}", Ct))).Body.AssertError("VALIDATION_ERROR", "Este link de aprovação já foi utilizado.");

        // Vencido (48 h) e solicitação que não está mais pendente.
        await factory.WithDbAsync(async db =>
        {
            var request2 = new ApprovalRequest { UserId = _pendente, Status = "PENDENTE", RequestedAt = new DateTime(2026, 11, 28) };
            var request3 = new ApprovalRequest { UserId = _pendente, Status = "APROVADO", RequestedAt = new DateTime(2026, 11, 28) };
            db.ApprovalRequests.AddRange(request2, request3);
            await db.SaveChangesAsync(Ct);
            db.ApprovalTokens.AddRange(new ApprovalToken { RequestId = request2.Id, Token = OneTimeTokens.Hash("vencido"), ExpiresAt = new DateTime(2026, 11, 30, 9, 59, 59) },
                new ApprovalToken { RequestId = request3.Id, Token = OneTimeTokens.Hash("nao-pendente"), ExpiresAt = new DateTime(2026, 12, 2) });
            return await db.SaveChangesAsync(Ct);
        });
        (await SendAsync(Public().GetAsync("/api/approval/validate/vencido", Ct))).Body.AssertError("VALIDATION_ERROR", "Este link de aprovação expirou.");
        (await SendAsync(Public().GetAsync("/api/approval/validate/nao-pendente", Ct))).Body
            .AssertError("VALIDATION_ERROR", "Esta solicitação não está mais pendente.");
    }

    // ── Administração ──────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Lista_e_detalhe_dos_pendentes_como_o_Node()
    {
        var (status, body) = await SendAsync(Admin().GetAsync("/api/v1/admin/approval/pending", Ct));
        Assert.Equal(HttpStatusCode.OK, status);
        var lista = body.AssertSuccess("Aprovações pendentes listadas.");
        Assert.Equal(2, lista.GetArrayLength()); // pela data de cadastro: o Zé (sem solicitação) primeiro
        Assert.Equal(["id", "name", "email", "login", "auth_type", "registered_at", "request_id", "request_status"], lista[0].Keys());
        Assert.Equal(("ze", JsonValueKind.Null), (lista[0].GetProperty("login").GetString(), lista[0].GetProperty("request_id").ValueKind));
        Assert.Equal(("maria", _pedido, "PENDENTE", "2026-11-29T12:00:00.000Z"), (lista[1].GetProperty("login").GetString(),
            lista[1].GetProperty("request_id").GetInt32(), lista[1].GetProperty("request_status").GetString(), lista[1].GetProperty("registered_at").GetString()));

        (status, body) = await SendAsync(Admin().GetAsync($"/api/v1/admin/approval/pending/{_pendente}", Ct));
        var detalhe = body.AssertSuccess("Detalhe do cadastro pendente.");
        Assert.Equal($$"""{"id":{{_pendente}},"name":"Maria Pendente","email":"maria@empresa.com.br","login":"maria","auth_type":"local","status":"PENDENTE","created_at":"2026-11-29T12:00:00.000Z","request_id":{{_pedido}},"request_status":"PENDENTE","rejection_reason":null}""",
            detalhe.GetRawText());
        // Qualquer situação (o detalhe não exige PENDENTE); sem solicitação = nulos.
        Assert.Equal(JsonValueKind.Null, (await SendAsync(Admin().GetAsync($"/api/v1/admin/approval/pending/{_s.Ana}", Ct))).Body
            .AssertSuccess("Detalhe do cadastro pendente.").GetProperty("request_id").ValueKind);
        foreach (var id in new[] { "999999", "abc", "0", "1.5" })
            (await SendAsync(Admin().GetAsync($"/api/v1/admin/approval/pending/{id}", Ct))).Body.AssertError("NOT_FOUND", "Usuário não encontrado.");
    }

    [Fact]
    public async Task Aprovacao_administrativa_ativa_vincula_e_grava_trilha_e_evento()
    {
        // Perfil inexistente ou excluído (antes aceito) e BU excluída: 400 no campo (o assertApprovalTargets do Node de 30/11).
        var perfilExcluido = await factory.WithDbAsync(async db =>
        {
            var role = new Role { Name = "Perfil excluído", DeletedAt = new DateTime(2026, 11, 1) };
            db.Roles.Add(role);
            await db.SaveChangesAsync(Ct);
            return role.Id;
        });
        foreach (var (json, field, message) in new[]
                 {
                     ($$"""{"role_id":999,"business_unit_id":{{_s.Bu1}}}""", "role_id", "Papel não encontrado."),
                     ($$"""{"role_id":{{perfilExcluido}},"business_unit_id":{{_s.Bu1}}}""", "role_id", "Papel não encontrado."),
                     ($$"""{"role_id":{{_operador}},"business_unit_id":{{_s.BuExcluida}}}""", "business_unit_id", "Business Unit não encontrada."),
                 })
        {
            var detail = Assert.Single((await PostAsync(Admin(), $"/api/v1/admin/approval/{_pendente}/approve", json)).Body
                .AssertError("VALIDATION_ERROR", message).GetProperty("details").EnumerateArray());
            Assert.Equal((field, message), (detail.GetProperty("field").GetString(), detail.GetProperty("message").GetString()));
        }
        foreach (var (id, json) in new[] { (_pendente.ToString(System.Globalization.CultureInfo.InvariantCulture), "{}"), ("abc", """{"role_id":1,"business_unit_id":1}"""),
                     ("0", """{"role_id":1,"business_unit_id":1}""") })
            (await PostAsync(Admin(), $"/api/v1/admin/approval/{id}/approve", json)).Body.AssertError("BAD_REQUEST", "userId, role_id e business_unit_id são obrigatórios.");
        (await PostAsync(Admin(), $"/api/v1/admin/approval/{_s.Ana}/approve", """{"role_id":1,"business_unit_id":1}""")).Body
            .AssertError("NOT_FOUND", "Usuário não encontrado ou não está pendente.");

        // Vínculo antigo excluído com outra BU: fica como está; o da BU aprovada é criado.
        await factory.WithDbAsync(async db =>
        {
            db.UserBusinessUnits.Add(new UserBusinessUnit { UserId = _pendente, BusinessUnitId = _s.Bu2, RoleId = 1, DeletedAt = new DateTime(2026, 1, 1) });
            return await db.SaveChangesAsync(Ct);
        });
        var client = factory.ClientFor(_s.Admin, "admin", _s.Bu1);
        var (status, body) = await PostAsync(client, $"/api/v1/admin/approval/{_pendente}/approve", $$"""{"role_id":"{{_operador}}","business_unit_id":"{{_s.Bu1}}"}""");
        Assert.Equal(HttpStatusCode.OK, status);
        body.AssertSuccess("Usuário aprovado com sucesso.");
        var (user, request, links) = await factory.WithDbAsync(async db => (await db.Users.SingleAsync(u => u.Id == _pendente, Ct),
            await db.ApprovalRequests.SingleAsync(r => r.Id == _pedido, Ct),
            await db.UserBusinessUnits.IgnoreQueryFilters().Where(u => u.UserId == _pendente).OrderBy(u => u.Id).ToListAsync(Ct)));
        Assert.Equal((UserStatus.Ativo, "APROVADO", (int?)_s.Admin), (user.Status, request.Status, request.ActionedBy));
        Assert.Equal([(_s.Bu2, 1L, true), (_s.Bu1, (long)_operador, false)], links.Select(l => (l.BusinessUnitId, l.RoleId, l.DeletedAt is not null)));

        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "admin_aprovacao_usuario", Ct));
        Assert.Equal((_s.Admin, _pendente, _pendente, (int?)_s.Bu1), (trilha.ActorUserId!.Value, trilha.TargetUserId!.Value, trilha.RecordId!.Value,
            trilha.BusinessUnitId));
        Assert.Equal($$"""{"status":"ATIVO","roleId":{{_operador}},"buId":{{_s.Bu1}}}""", trilha.NewValues);
        var evento = await factory.WithDbAsync(db => db.DomainEvents.SingleAsync(Ct));
        Assert.Equal(("usuario.aprovado", "usuario", _pendente, _s.Admin), (evento.EventType, evento.AggregateType, evento.AggregateId!.Value, evento.ActorUserId!.Value));
        var payload = JsonDocument.Parse(evento.PayloadJson!).RootElement.GetProperty("data");
        Assert.Equal(["userId", "email", "authType", "roleId", "buId"], payload.Keys());
        Assert.Equal((_pendente, "local", _operador), (payload.GetProperty("userId").GetInt32(), payload.GetProperty("authType").GetString(),
            payload.GetProperty("roleId").GetInt32()));
    }

    [Fact]
    public async Task Aprovacao_administrativa_atualiza_so_o_vinculo_ativo_da_BU()
    {
        // Item 10 (assignActiveBusinessUnitRole, Node de 30/11): vínculo excluído da BU nunca é tocado — cria um ativo (antes o perfil ia para a
        // linha excluída e o usuário ficava ATIVO sem acesso à BU aprovada).
        await factory.WithDbAsync(async db =>
        {
            db.UserBusinessUnits.Add(new UserBusinessUnit { UserId = _pendente, BusinessUnitId = _s.Bu1, RoleId = 1, DeletedAt = new DateTime(2026, 1, 1) });
            return await db.SaveChangesAsync(Ct);
        });
        var (status, _) = await PostAsync(Admin(), $"/api/v1/admin/approval/{_pendente}/approve", $$"""{"role_id":{{_operador}},"business_unit_id":{{_s.Bu1}}}""");
        Assert.Equal(HttpStatusCode.OK, status);
        var links = await factory.WithDbAsync(db => db.UserBusinessUnits.IgnoreQueryFilters().Where(u => u.UserId == _pendente).OrderBy(u => u.Id).ToListAsync(Ct));
        Assert.Equal([(1L, true), ((long)_operador, false)], links.Select(l => (l.RoleId, l.DeletedAt is not null)));
        Assert.Equal(UserStatus.Ativo, (await UserAsync(_pendente)).Status);

        // Vínculo ativo existente: troca o perfil só nessa linha.
        var outro = await factory.WithDbAsync(async db =>
        {
            var user = new User { Name = "Rui", Email = "rui@empresa.com.br", Login = "rui", Status = UserStatus.Pendente, AuthType = "local" };
            db.Users.Add(user);
            await db.SaveChangesAsync(Ct);
            db.UserBusinessUnits.Add(new UserBusinessUnit { UserId = user.Id, BusinessUnitId = _s.Bu1, RoleId = 1 });
            await db.SaveChangesAsync(Ct);
            return user.Id;
        });
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(Admin(), $"/api/v1/admin/approval/{outro}/approve", $$"""{"role_id":{{_operador}},"business_unit_id":{{_s.Bu1}}}""")).Status);
        var vinculo = await factory.WithDbAsync(db => db.UserBusinessUnits.IgnoreQueryFilters().SingleAsync(u => u.UserId == outro, Ct));
        Assert.Equal(((long)_operador, false), (vinculo.RoleId, vinculo.DeletedAt is not null));
    }

    [Fact]
    public async Task Aprovacao_com_acesso_completo_e_atomica_e_reusa_o_acesso_por_BU()
    {
        (await PostAsync(Admin(), $"/api/v1/admin/approval/{_pendente}/approve-full", """{"businessUnits":[]}""")).Body
            .AssertError("BAD_REQUEST", "Pelo menos uma Business Unit é obrigatória para aprovar.");
        (await PostAsync(Admin(), $"/api/v1/admin/approval/{_pendente}/approve-full", """{"businessUnits":[1]}""")).Body
            .AssertError("VALIDATION_ERROR", "Vínculo de Business Unit inválido.");
        (await PostAsync(Admin(), $"/api/v1/admin/approval/{_s.Ana}/approve-full", """{"businessUnits":[{"businessUnitId":1,"roleId":1}]}""")).Body
            .AssertError("NOT_FOUND", "Usuário não encontrado ou não está pendente.");

        // Acesso conferido antes de ativar (normalizeBuAccessConfigs + assertAccessTargets, item 15): 400 no campo, nada gravado.
        async Task Recusado(string items, string message, string field)
        {
            var (status, body) = await PostAsync(Admin(), $"/api/v1/admin/approval/{_pendente}/approve-full", $$"""{"businessUnits":{{items}}}""");
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Equal(field, body.AssertError("VALIDATION_ERROR", message).GetProperty("details")[0].GetProperty("field").GetString());
        }
        await Recusado($$"""[{"businessUnitId":999,"roleId":{{_operador}},"accessMode":"GLOBAL_BU"}]""", "Business Unit 999 não encontrada ou inativa.", "businessUnitId");
        await Recusado($$"""[{"roleId":{{_operador}}}]""", "Business Unit é obrigatória.", "businessUnitId"); // antes: 500 "Erro ao aprovar usuário."
        await Recusado($$"""[{"businessUnitId":{{_s.Bu1}},"roleId":{{_operador}}}]""", "Escolha a abrangência: Todos os Projetos da empresa ou Projetos selecionados.", "accessMode");
        await Recusado($$"""[{"businessUnitId":{{_s.Bu1}},"roleId":{{_operador}},"accessMode":"PROJECT_RESTRICTED","projectIds":[{{_s.ProjetoOutraBu}}]}]""",
            $"Projeto {_s.ProjetoOutraBu} não pertence à BU \"Unidade Alfa\". Operação cross-BU não permitida.", "projectIds");
        Assert.Equal(UserStatus.Pendente, (await UserAsync(_pendente)).Status);
        Assert.Empty(await factory.WithDbAsync(db => db.AuditLogs.ToListAsync(Ct)));

        var json = $$"""{"businessUnits":[{"businessUnitId":{{_s.Bu1}},"roleId":{{_operador}},"accessMode":"PROJECT_RESTRICTED","projectIds":[{{_s.ProjetoAtivo}}],"extra":"ok"}],"observation":"ignorada"}""";
        var (status, body) = await PostAsync(Admin(), $"/api/v1/admin/approval/{_pendente}/approve-full", json);
        Assert.Equal(HttpStatusCode.OK, status);
        body.AssertSuccess("Usuário aprovado e acesso configurado com sucesso.");
        var (user, request, token, link, projects) = await factory.WithDbAsync(async db => (await db.Users.SingleAsync(u => u.Id == _pendente, Ct),
            await db.ApprovalRequests.SingleAsync(r => r.Id == _pedido, Ct), await db.ApprovalTokens.SingleAsync(Ct),
            await db.UserBusinessUnits.SingleAsync(u => u.UserId == _pendente, Ct),
            await db.UserProjectAccesses.Where(p => p.UserId == _pendente).Select(p => p.ProjetoId ?? 0).ToListAsync(Ct)));
        Assert.Equal((UserStatus.Ativo, "APROVADO", (int?)_s.Admin), (user.Status, request.Status, request.ActionedBy));
        Assert.NotNull(token.UsedAt);
        Assert.Equal((_s.Bu1, (long)_operador), (link.BusinessUnitId, link.RoleId));
        Assert.Equal([_s.ProjetoAtivo], projects);

        // Trilha pelo AuditService.logWith (máscara e ids da requisição; sem cabeçalho = sem BU; businessUnits como veio) e depois a do acesso.
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.OrderBy(a => a.Id).ToListAsync(Ct));
        Assert.Equal(["aprovacao_usuario_com_acesso_completo", "alteracao_business_unit_autorizada", "definicao_escopo_projeto"], trilha.Select(a => a.Action));
        var completa = trilha[0];
        Assert.Equal(((int?)null, true, true), (completa.BusinessUnitId, completa.RequestId is { Length: > 0 }, completa.CorrelationId is { Length: > 0 }));
        Assert.Equal($$"""{"status":"ATIVO","businessUnits":[{"businessUnitId":{{_s.Bu1}},"roleId":{{_operador}},"accessMode":"PROJECT_RESTRICTED","projectIds":[{{_s.ProjetoAtivo}}],"extra":"ok"}]}""",
            completa.NewValues);

        // Aviso de aprovação ao usuário.
        var (_, message) = Assert.Single(factory.Email.Sent);
        Assert.Equal(("maria@empresa.com.br", "[Base Instalada] Seu acesso foi aprovado"), (message.To, message.Subject));
        Assert.Contains("Olá, <strong>Maria Pendente</strong>!", message.Html);
    }

    [Fact]
    public async Task Rejeicao_administrativa_e_autorizacao_legada()
    {
        // Item 20: motivo de rejection_reason OU reason (a gaveta manda reason), aparado; vazio ou que não é texto = 400 no campo rejection_reason.
        var pendenteId = _pendente.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var (id, json) in new[] { (pendenteId, "{}"), ("abc", """{"rejection_reason":"x"}"""), (pendenteId, """{"reason":"   "}"""),
                     (pendenteId, """{"rejection_reason":5}"""), (pendenteId, """{"rejection_reason":"","reason":"usado não"}""") })
        {
            var erro = (await PostAsync(Admin(), $"/api/v1/admin/approval/{id}/reject", json)).Body.AssertError("BAD_REQUEST", "userId e rejection_reason são obrigatórios.");
            Assert.Equal("""[{"field":"rejection_reason","message":"Informe o motivo da rejeição."}]""", erro.GetProperty("details").GetRawText());
        }
        // Motivo acima de 255: o 500 do Node (erro do banco), sem deixar o usuário INATIVO pela metade.
        (await PostAsync(Admin(), $"/api/v1/admin/approval/{_pendente}/reject", JsonSerializer.Serialize(new { rejection_reason = new string('m', 256) }))).Body
            .AssertError("INTERNAL_ERROR", "Erro ao rejeitar usuário.");
        Assert.Equal(UserStatus.Pendente, (await UserAsync(_pendente)).Status);

        var (status, body) = await PostAsync(Admin(), $"/api/v1/admin/approval/{_pendente}/reject", """{"rejection_reason":null,"reason":"  Sem vínculo com a empresa "}""");
        Assert.Equal(HttpStatusCode.OK, status);
        body.AssertSuccess("Usuário rejeitado com sucesso.");
        var (user, request) = await factory.WithDbAsync(async db => (await db.Users.SingleAsync(u => u.Id == _pendente, Ct),
            await db.ApprovalRequests.SingleAsync(r => r.Id == _pedido, Ct)));
        Assert.Equal((UserStatus.Inativo, "REJEITADO", "Sem vínculo com a empresa"), (user.Status, request.Status, request.RejectionReason));
        var trilha = await factory.WithDbAsync(db => db.AuditLogs.SingleAsync(Ct));
        Assert.Equal(("admin_rejeicao_usuario", """{"status":"INATIVO","reason":"Sem vínculo com a empresa"}"""), (trilha.Action, trilha.NewValues));
        Assert.Equal("usuario.rejeitado", (await factory.WithDbAsync(db => db.DomainEvents.SingleAsync(Ct))).EventType);
        var (_, aviso) = Assert.Single(factory.Email.Sent); // item 13: aviso ao usuário depois do commit
        Assert.Equal(("maria@empresa.com.br", "[Base Instalada] Solicitação de acesso rejeitada"), (aviso.To, aviso.Subject));
        (await PostAsync(Admin(), $"/api/v1/admin/approval/{_pendente}/reject", """{"rejection_reason":"de novo"}""")).Body
            .AssertError("NOT_FOUND", "Usuário não encontrado ou não está pendente.");

        // Autorização legada: sem empresa ativa, só o administrador global (CTX-02: 403 genérico); Operador sem aprovacao_usuarios = 403
        // PERMISSION_DENIED.
        // Mais de uma empresa disponível: a sessão sem empresa fica sem empresa (com uma só, ela seria assumida — CTX-01).
        await factory.LinkExtraCompanyAsync(_s.Ana);
        var ana = factory.ClientFor(_s.Ana, "ana");
        (await SendAsync(ana.GetAsync("/api/v1/admin/approval/pending", Ct))).Body.AssertError("FORBIDDEN",
            "Você não possui permissão para executar esta ação neste módulo.");
        var anaBu = factory.ClientFor(_s.Ana, "ana", _s.Bu1);
        await factory.GrantAsync("Operador", false, true, false, false, "aprovacao_usuarios");
        Assert.Equal(HttpStatusCode.OK, (await anaBu.GetAsync("/api/v1/admin/approval/pending", Ct)).StatusCode);
        var negado = await anaBu.PostAsync($"/api/v1/admin/approval/{_pendente}/approve", Http.Body("""{"role_id":1,"business_unit_id":1}"""), Ct);
        Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        Assert.Equal("PERMISSION_DENIED", (await negado.JsonAsync()).GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await Public().GetAsync("/api/v1/admin/approval/pending", Ct)).StatusCode);
    }
}
