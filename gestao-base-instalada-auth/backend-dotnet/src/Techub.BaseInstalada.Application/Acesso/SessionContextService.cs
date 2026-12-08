using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Acesso;

/// <summary>Abrangência do vínculo do usuário com a empresa (AJ-USR-02): "Todos os Projetos da empresa" ou "Projetos selecionados".</summary>
public sealed record Abrangencia(bool TodosOsProjetos, IReadOnlyList<int> Projetos)
{
    public static Abrangencia Todos { get; } = new(true, []);

    /// <summary>O Projeto está na abrangência? (Sem abrangência definida, nenhum: a lista vazia nunca equivale a todos.)</summary>
    public bool Contem(int projetoId) => TodosOsProjetos || Projetos.Contains(projetoId);
}

/// <summary>
/// Contexto da sessão no servidor (bloco B04 — CTX-01 a CTX-05; dono do componente comum "contexto da sessão e a conferência a cada requisição",
/// CTX-02). A empresa e o Projeto ativos ficam na sessão (<c>user_sessions</c>), nunca na tela:
/// <list type="bullet">
/// <item><see cref="VerifyAsync"/>, a cada requisição autenticada: a empresa continua disponível para o usuário (EMP-03) e o vínculo vigente; o
/// Projeto ativo continua Ativo, da empresa e na abrangência. O que deixou de valer sai do contexto, com aviso e trilha; sem nenhuma empresa
/// disponível (quem não é administrador global), a sessão é encerrada; sessão sem empresa com uma só empresa disponível a assume (CTX-01 —
/// também para quem chama a Api direto, sem a tela).</item>
/// <item><see cref="SetContextAsync"/>: escolha e troca da empresa e do Projeto numa operação só, conferidas pelo servidor (CTX-01, CTX-03, CTX-04);
/// o mesmo contexto não muda nada nem registra.</item>
/// <item><see cref="EnsureAutomaticAsync"/>: com uma só empresa disponível, ela é assumida com "Todos os Projetos" (CTX-01).</item>
/// </list>
/// A trilha (CTX-05) tem um registro por troca (<c>contexto_alterado</c>, com o anterior e o novo pelo código e nome), por contexto retirado
/// (<c>contexto_invalidado</c>, com o motivo) e pela passagem do administrador global para somente consulta (<c>contexto_somente_consulta</c>).
/// <para>
/// Consultas por requisição: o retrato da sessão vem numa consulta só (sessão + situação da empresa + perfil do vínculo); o privilégio de
/// administrador global vem do usuário já lido pela autenticação. Isso substitui as duas consultas que o bloco B01 fazia a mais em cada requisição
/// (situação da empresa e privilégio) sem perder a regra "a Bloqueada some na requisição seguinte".
/// </para>
/// </summary>
public sealed class SessionContextService(
    ISessionRepository sessions,
    IAccessRepository access,
    SessionContextState state,
    IAuditTrail audit)
{
    public const string OrigemManual = "manual";
    public const string OrigemAutomatica = "automatica";

    /// <summary>Confere e ajusta o contexto da sessão desta requisição e preenche o <see cref="ICurrentSessionContext"/>.</summary>
    public async Task<SessionVerification> VerifyAsync(User user, int sessionId, CancellationToken cancellationToken = default)
    {
        var snapshot = await sessions.FindSnapshotAsync(sessionId, user.Id, cancellationToken);
        if (snapshot is null) return SessionVerification.SessionMissing;
        state.Begin(snapshot.SessionId, user.Id, user.IsGlobalAdmin);

        if (snapshot.BusinessUnitId is not { } businessUnitId)
        {
            var disponiveis = await AvailableBusinessUnitsAsync(user, cancellationToken);
            if (!user.IsGlobalAdmin && disponiveis.Count == 0)
            {
                await EndSessionAsync(snapshot, user, null, null, "Sem empresa disponível.", cancellationToken);
                return SessionVerification.NoCompanyAvailable;
            }
            // CTX-01: com uma só empresa disponível, ela é assumida com "Todos os Projetos" (também para quem chama a Api direto, sem a tela).
            if (disponiveis.Count == 1
                && (await SetContextAsync(user, snapshot.SessionId, disponiveis[0].BusinessUnitId, null, OrigemAutomatica, cancellationToken)) is
                    { IsSuccess: true, Value: true })
                state.MarkAutoSelected();
            return SessionVerification.Ok;
        }

        var status = snapshot.BusinessUnitStatus;
        var availability = status is null
            ? EmpresaDisponibilidade.Indisponivel
            : EmpresaDisponibilidade.Avaliar(status, user.IsGlobalAdmin, snapshot.RoleId is not null);
        var empresa = Ref(businessUnitId, snapshot.BusinessUnitCode, snapshot.BusinessUnitName);

        if (!availability.Disponivel)
        {
            var projetoAntes = snapshot.ProjetoId is { } p ? await ProjetoRefAsync(p, cancellationToken) : null;
            var motivo = MotivoEmpresa(status, snapshot.RoleId is not null, user.IsGlobalAdmin);
            if (!user.IsGlobalAdmin && !await HasAvailableCompanyAsync(user, cancellationToken))
            {
                await EndSessionAsync(snapshot, user, empresa, projetoAntes, motivo, cancellationToken);
                return SessionVerification.NoCompanyAvailable;
            }

            if (await sessions.TryChangeContextAsync(snapshot.SessionId, businessUnitId, snapshot.ProjetoId, null, null, null, cancellationToken))
                await LogInvalidatedAsync(user.Id, snapshot.SessionId, businessUnitId, empresa, projetoAntes, null, motivo, false, cancellationToken);
            state.SetNotice(ContextNoticeDto.EmpresaInvalidada);
            return SessionVerification.Ok;
        }

        state.SetCompany(businessUnitId, snapshot.BusinessUnitCode, snapshot.BusinessUnitName, status!, availability.SomenteConsulta, snapshot.RoleId);
        if (!string.Equals(snapshot.StoredStatus, status, StringComparison.Ordinal)
            && await sessions.TryChangeStoredStatusAsync(snapshot.SessionId, businessUnitId, snapshot.StoredStatus, status!, cancellationToken)
            && availability.SomenteConsulta && snapshot.StoredStatus is null or EmpresaStatus.Ativa)
        {
            // CTX-02/CTX-05: a empresa do contexto do administrador global passou a Inativa/Encerrada — o contexto continua, só de consulta.
            await audit.LogAsync(new AuditEntry(ContextoAuditActions.SomenteConsulta, ContextoAuditActions.Entity, AuditResult.Success)
            {
                ActorUserId = user.Id,
                TargetUserId = user.Id,
                BusinessUnitId = businessUnitId,
                RecordId = snapshot.SessionId,
                OldValues = new AuditValues { ["empresa"] = empresa, ["situacao"] = snapshot.StoredStatus ?? EmpresaStatus.Ativa },
                NewValues = new AuditValues { ["empresa"] = empresa, ["situacao"] = status, ["somente_consulta"] = true },
            }, cancellationToken);
            state.SetNotice(ContextNoticeDto.SomenteConsulta(status!));
        }

        if (snapshot.ProjetoId is { } projetoId)
        {
            var projeto = await sessions.FindProjetoAsync(projetoId, cancellationToken);
            var motivoProjeto = await MotivoProjetoAsync(projeto, businessUnitId, user, cancellationToken);
            if (motivoProjeto is null)
            {
                state.SetProjeto(new ProjetoContextoDto(projeto!.Id, projeto.Codigo, projeto.Nome));
            }
            else
            {
                if (await sessions.TryChangeContextAsync(snapshot.SessionId, businessUnitId, projetoId, businessUnitId, null, status, cancellationToken))
                    await LogInvalidatedAsync(user.Id, snapshot.SessionId, businessUnitId, empresa,
                        projeto is null ? new AuditValues { ["id"] = projetoId } : ProjetoRef(projeto), empresa, motivoProjeto, false, cancellationToken);
                state.SetNotice(ContextNoticeDto.ProjetoInvalidado);
            }
        }
        return SessionVerification.Ok;
    }

    /// <summary>
    /// Empresas disponíveis para a sessão do usuário (EMP-03), pelo nome: o administrador global vê toda empresa Ativa, Inativa ou Encerrada
    /// (com o perfil do vínculo, se houver; senão "Administrador global"); os demais, só as Ativas em que têm vínculo vigente. A Bloqueada não
    /// aparece para ninguém.
    /// </summary>
    public async Task<IReadOnlyList<UserBusinessUnitDto>> AvailableBusinessUnitsAsync(User user, CancellationToken cancellationToken = default)
    {
        var links = await access.ListAssignmentsAsync(user.Id, cancellationToken);
        if (!user.IsGlobalAdmin)
            return links.Where(l => EmpresaDisponibilidade.Avaliar(l.BusinessUnitStatus ?? string.Empty, false, true).Disponivel).ToList();

        var byCompany = links.GroupBy(l => l.BusinessUnitId).ToDictionary(g => g.Key, g => g.First());
        return (await access.ListBusinessUnitsAsync(cancellationToken))
            .Where(b => EmpresaDisponibilidade.Avaliar(b.Status, administradorGlobal: true, byCompany.ContainsKey(b.Id)).Disponivel)
            .Select(b => byCompany.TryGetValue(b.Id, out var link)
                ? link with { BusinessUnitStatus = b.Status }
                : new UserBusinessUnitDto(b.Id, b.Name, b.Code, 0, UserBusinessUnitDto.GlobalAdminRoleName, b.Status))
            .ToList();
    }

    /// <summary>A lista da tela "Selecione a empresa" e da troca (CTX-01/CTX-04), com a marca "(somente consulta)".</summary>
    public async Task<IReadOnlyList<EmpresaContextoDto>> ListEmpresasAsync(User user, CancellationToken cancellationToken = default) =>
        (await AvailableBusinessUnitsAsync(user, cancellationToken))
        .Select(b =>
        {
            var availability = EmpresaDisponibilidade.Avaliar(b.BusinessUnitStatus ?? string.Empty, user.IsGlobalAdmin, b.RoleId != 0 || !user.IsGlobalAdmin);
            return new EmpresaContextoDto(b.BusinessUnitId, b.BusinessUnitCode, b.BusinessUnitName, b.BusinessUnitStatus ?? string.Empty,
                availability.SomenteConsulta, b.RoleName);
        })
        .ToList();

    /// <summary>
    /// Projetos disponíveis na empresa (CTX-03): os Ativos da empresa e, para quem não é administrador global, só os da abrangência. A empresa
    /// precisa estar disponível para o usuário; senão, 403 (nada é listado).
    /// </summary>
    public async Task<Result<IReadOnlyList<ProjetoContextoDto>>> ListProjetosAsync(User user, int businessUnitId, CancellationToken cancellationToken = default)
    {
        if ((await AvailableBusinessUnitsAsync(user, cancellationToken)).All(b => b.BusinessUnitId != businessUnitId))
            return EmpresaIndisponivelError();
        return (await ProjetosDisponiveisAsync(user, businessUnitId, cancellationToken)).Select(p => new ProjetoContextoDto(p.Id, p.Codigo, p.Nome)).ToList();
    }

    /// <summary>
    /// Escolha ou troca do contexto (CTX-01, CTX-03, CTX-04): a empresa e o Projeto (nulo = "Todos os Projetos") juntos, numa operação só. Se um dos
    /// dois não está disponível, nada muda (403 com o motivo, e a tentativa vai para a trilha). O mesmo contexto não grava nem registra (devolve
    /// <c>false</c>). Uma troca gera um único registro na trilha, com o contexto anterior e o novo pelo código e nome.
    /// </summary>
    public async Task<Result<bool>> SetContextAsync(User user, int sessionId, int businessUnitId, int? projetoId, string origem,
        CancellationToken cancellationToken = default)
    {
        var session = await sessions.FindTrackedAsync(sessionId, cancellationToken);
        if (session is null || session.UserId != user.Id) return new Error(ErrorType.Unauthorized, "Sessão inválida ou token expirado.", "INVALID_SESSION");

        var empresa = (await AvailableBusinessUnitsAsync(user, cancellationToken)).FirstOrDefault(b => b.BusinessUnitId == businessUnitId);
        if (empresa is null)
        {
            await LogDeniedAsync(user.Id, sessionId, businessUnitId, projetoId, ContextoMessages.EmpresaIndisponivel, cancellationToken);
            return EmpresaIndisponivelError();
        }

        ProjetoContextoRef? projeto = null;
        if (projetoId is { } pid)
        {
            projeto = (await ProjetosDisponiveisAsync(user, businessUnitId, cancellationToken)).FirstOrDefault(p => p.Id == pid);
            if (projeto is null)
            {
                await LogDeniedAsync(user.Id, sessionId, businessUnitId, projetoId, ContextoMessages.ProjetoIndisponivel, cancellationToken);
                return new Error(ErrorType.Forbidden, ContextoMessages.ProjetoIndisponivel, ContextoMessages.ContextNotAvailableCode,
                    [ErrorDetail.Of(("field", "projeto_id"), ("message", ContextoMessages.ProjetoIndisponivel), ("code", "PROJETO_INDISPONIVEL"))]);
            }
        }

        if (session.BusinessUnitId == businessUnitId && session.ProjetoId == projetoId) return false; // mesmo contexto: nada muda

        var empresaAntes = session.BusinessUnitId is { } antes && await sessions.FindBusinessUnitRefAsync(antes, cancellationToken) is { } refAntes
            ? Ref(antes, refAntes.Codigo, refAntes.Nome)
            : null;
        var projetoAntes = session.ProjetoId is { } projetoAntesId ? await ProjetoRefAsync(projetoAntesId, cancellationToken) : null;
        var (anteriorBu, anteriorProjeto) = (session.BusinessUnitId, session.ProjetoId);

        if (!await sessions.TryChangeContextAsync(sessionId, anteriorBu, anteriorProjeto, businessUnitId, projetoId, empresa.BusinessUnitStatus,
                cancellationToken))
            return new Error(ErrorType.Conflict, "O contexto da sessão foi alterado por outra requisição. Tente novamente.", "CONTEXT_CONFLICT");

        var availability = EmpresaDisponibilidade.Avaliar(empresa.BusinessUnitStatus ?? string.Empty, user.IsGlobalAdmin, empresa.RoleId != 0 || !user.IsGlobalAdmin);
        var novaEmpresa = Ref(businessUnitId, empresa.BusinessUnitCode, empresa.BusinessUnitName);
        var novos = new AuditValues
        {
            ["empresa"] = novaEmpresa,
            ["projeto"] = projeto is null ? ContextoMessages.TodosOsProjetos : ProjetoRef(projeto),
            ["origem"] = origem,
        };
        if (user.IsGlobalAdmin)
        {
            // CTX-05: a escolha de empresa pelo administrador global registra se é "somente consulta" (no mesmo registro da troca).
            novos["administrador_global"] = true;
            novos["somente_consulta"] = availability.SomenteConsulta;
        }
        await audit.LogAsync(new AuditEntry(ContextoAuditActions.Alterado, ContextoAuditActions.Entity, AuditResult.Success)
        {
            ActorUserId = user.Id,
            TargetUserId = user.Id,
            BusinessUnitId = businessUnitId,
            RecordId = sessionId,
            OldValues = new AuditValues
            {
                ["empresa"] = empresaAntes,
                ["projeto"] = anteriorBu is null ? null : projetoAntes ?? (object)ContextoMessages.TodosOsProjetos,
            },
            NewValues = novos,
        }, cancellationToken);

        if (state.SessionId == sessionId)
        {
            state.SetCompany(businessUnitId, empresa.BusinessUnitCode, empresa.BusinessUnitName, empresa.BusinessUnitStatus ?? string.Empty,
                availability.SomenteConsulta, empresa.RoleId == 0 ? null : empresa.RoleId);
            state.SetProjeto(projeto is null ? null : new ProjetoContextoDto(projeto.Id, projeto.Codigo, projeto.Nome));
        }
        return true;
    }

    /// <summary>
    /// CTX-01: sessão sem empresa e com uma só empresa disponível — ela é assumida, com "Todos os Projetos" (registrada como escolha automática).
    /// Devolve se assumiu.
    /// </summary>
    public async Task<bool> EnsureAutomaticAsync(User user, CancellationToken cancellationToken = default)
    {
        if (state.SessionId is not { } sessionId || state.BusinessUnitId is not null) return false;
        var available = await AvailableBusinessUnitsAsync(user, cancellationToken);
        if (available.Count != 1) return false;
        var result = await SetContextAsync(user, sessionId, available[0].BusinessUnitId, null, OrigemAutomatica, cancellationToken);
        if (result is { IsSuccess: true, Value: true }) state.MarkAutoSelected();
        return result.IsSuccess && result.Value;
    }

    /// <summary>Abrangência do usuário na empresa (o administrador global: todos os Projetos).</summary>
    public async Task<Abrangencia> AbrangenciaAsync(int userId, int businessUnitId, bool isGlobalAdmin, CancellationToken cancellationToken = default)
    {
        if (isGlobalAdmin || await access.HasGlobalBuAccessAsync(userId, businessUnitId, cancellationToken)) return Abrangencia.Todos;
        var (_, projetos) = await access.GetRestrictedProjectAccessAsync(userId, businessUnitId, cancellationToken);
        return new Abrangencia(false, projetos);
    }

    /// <summary>Usuário que não é administrador global: tem vínculo vigente com ao menos uma empresa Ativa? (AJ-USR-02, CTX-01.)</summary>
    public async Task<bool> HasAvailableCompanyAsync(User user, CancellationToken cancellationToken = default) =>
        user.IsGlobalAdmin || (await AvailableBusinessUnitsAsync(user, cancellationToken)).Count > 0;

    private async Task<IReadOnlyList<ProjetoContextoRef>> ProjetosDisponiveisAsync(User user, int businessUnitId, CancellationToken cancellationToken)
    {
        var abrangencia = await AbrangenciaAsync(user.Id, businessUnitId, user.IsGlobalAdmin, cancellationToken);
        if (!abrangencia.TodosOsProjetos && abrangencia.Projetos.Count == 0) return [];
        return await sessions.ListProjetosAtivosAsync(businessUnitId, abrangencia.TodosOsProjetos ? null : abrangencia.Projetos, cancellationToken);
    }

    private async Task<string?> MotivoProjetoAsync(ProjetoContextoRef? projeto, int businessUnitId, User user, CancellationToken cancellationToken)
    {
        if (projeto is null) return "Projeto excluído.";
        if (projeto.BusinessUnitId != businessUnitId) return "Projeto de outra empresa.";
        if (projeto.Status != ProjetoStatus.Ativo) return $"Projeto {ProjetoStatus.Label(projeto.Status)}.";
        var abrangencia = await AbrangenciaAsync(user.Id, businessUnitId, user.IsGlobalAdmin, cancellationToken);
        return abrangencia.Contem(projeto.Id) ? null : "Projeto fora da abrangência do usuário.";
    }

    private static string MotivoEmpresa(string? status, bool temVinculo, bool isGlobalAdmin) => status switch
    {
        null => "Empresa excluída.",
        EmpresaStatus.Bloqueada => "Empresa Bloqueada.",
        EmpresaStatus.Ativa when !temVinculo && !isGlobalAdmin => "Vínculo com a empresa não está vigente.",
        _ when !temVinculo && !isGlobalAdmin => $"Empresa {EmpresaStatus.Label(status)}.",
        _ => $"Empresa {EmpresaStatus.Label(status)}.",
    };

    private async Task EndSessionAsync(SessionSnapshot snapshot, User user, AuditValues? empresa, AuditValues? projeto, string motivo,
        CancellationToken cancellationToken)
    {
        await sessions.EndAsync(snapshot.SessionId, cancellationToken);
        await LogInvalidatedAsync(user.Id, snapshot.SessionId, snapshot.BusinessUnitId, empresa, projeto, null, motivo, true, cancellationToken);
    }

    private Task LogInvalidatedAsync(int userId, int sessionId, int? businessUnitId, AuditValues? empresaAntes, AuditValues? projetoAntes,
        AuditValues? empresaDepois, string motivo, bool sessaoEncerrada, CancellationToken cancellationToken) =>
        audit.LogAsync(new AuditEntry(ContextoAuditActions.Invalidado, ContextoAuditActions.Entity, AuditResult.Success)
        {
            ActorUserId = userId,
            TargetUserId = userId,
            BusinessUnitId = businessUnitId,
            RecordId = sessionId,
            OldValues = new AuditValues
            {
                ["empresa"] = empresaAntes,
                ["projeto"] = empresaAntes is null ? null : projetoAntes ?? (object)ContextoMessages.TodosOsProjetos,
            },
            NewValues = new AuditValues
            {
                ["empresa"] = empresaDepois,
                ["projeto"] = empresaDepois is null ? null : ContextoMessages.TodosOsProjetos,
                ["motivo"] = motivo,
                ["sessao_encerrada"] = sessaoEncerrada,
            },
        }, cancellationToken);

    private Task LogDeniedAsync(int userId, int sessionId, int businessUnitId, int? projetoId, string motivo, CancellationToken cancellationToken) =>
        audit.LogAsync(new AuditEntry(ContextoAuditActions.SelecaoNegada, ContextoAuditActions.Entity, AuditResult.Error)
        {
            ActorUserId = userId,
            TargetUserId = userId,
            RecordId = sessionId,
            OldValues = new AuditValues { ["business_unit_id"] = businessUnitId, ["projeto_id"] = projetoId, ["motivo"] = motivo },
        }, cancellationToken);

    private async Task<AuditValues?> ProjetoRefAsync(int projetoId, CancellationToken cancellationToken) =>
        await sessions.FindProjetoAsync(projetoId, cancellationToken) is { } projeto ? ProjetoRef(projeto) : new AuditValues { ["id"] = projetoId };

    private static AuditValues ProjetoRef(ProjetoContextoRef projeto) =>
        new() { ["id"] = projeto.Id, ["codigo"] = projeto.Codigo, ["nome"] = projeto.Nome };

    private static AuditValues Ref(int businessUnitId, string? codigo, string? nome) =>
        new() { ["id"] = businessUnitId, ["codigo"] = codigo, ["nome"] = nome };

    private static Error EmpresaIndisponivelError() =>
        new(ErrorType.Forbidden, ContextoMessages.EmpresaIndisponivel, ContextoMessages.ContextNotAvailableCode,
            [ErrorDetail.Of(("field", "business_unit_id"), ("message", ContextoMessages.EmpresaIndisponivel), ("code", "EMPRESA_INDISPONIVEL"))]);
}
