using System.Text.Json.Serialization;
using Techub.BaseInstalada.Domain.Acesso;

namespace Techub.BaseInstalada.Application.Acesso;

/// <summary>Mensagens e códigos do contexto da sessão (bloco B04: AJ-USR-02, CTX-01 a CTX-06).</summary>
public static class ContextoMessages
{
    // CTX-02 — contexto que deixou de valer (409 context_invalidated)
    public const string ContextInvalidatedCode = "context_invalidated";
    public const string EmpresaInvalidada = "A empresa selecionada deixou de estar disponível para você. Selecione a empresa para continuar.";
    public const string ProjetoInvalidado = "O Projeto selecionado deixou de estar disponível para você. O contexto passou para todos os Projetos.";

    // CTX-01 — última empresa perdida na sessão (a sessão é encerrada)
    public const string NoCompanyAvailableCode = "NO_COMPANY_AVAILABLE";
    public const string SemEmpresaDisponivel = "Não há empresa disponível para você. Entre em contato com o administrador.";

    // CTX-02 — passagem do contexto do administrador global para somente consulta (aviso, sem recusar a requisição)
    public const string ContextReadOnlyCode = "context_read_only";

    public static string PassouSomenteConsulta(string status) => $"A empresa passou a {EmpresaStatus.Label(status)}: somente consulta.";

    // CTX-01/CTX-03 — escolha recusada pelo servidor (nada muda)
    public const string ContextNotAvailableCode = "CONTEXT_NOT_AVAILABLE";
    public const string EmpresaIndisponivel = "A empresa selecionada não está disponível para você.";
    public const string ProjetoIndisponivel = "O Projeto selecionado não está disponível para você.";
    public const string EmpresaObrigatoria = "Empresa é obrigatória.";
    public const string ContextoDefinido = "Contexto definido com sucesso.";
    public const string ContextoMantido = "Contexto mantido.";
    public const string EmpresaAtivaDefinida = "Empresa ativa definida com sucesso.";
    public const string EmpresasCarregadas = "Empresas disponíveis carregadas.";
    public const string ProjetosCarregados = "Projetos disponíveis carregados.";

    // AJ-USR-02 — login sem empresa disponível (a mesma mensagem da conta em situação não permitida, D-004 Q-011)
    public const string LoginNaoPermitidoCode = "LOGIN_NOT_ALLOWED";
    public const string LoginNaoPermitido = "Não foi possível concluir a autenticação. Entre em contato com o administrador.";

    // CTX-03 — "Todos os Projetos" (Projeto ativo nulo) e "Projeto no contexto"
    public const string TodosOsProjetos = "Todos os Projetos";
    public const string ProjetoForaDoContexto = "O registro é de um Projeto fora do contexto da sessão.";
    public const string ProjetoForaDoContextoCode = "projeto-fora-do-contexto";

    // Cabeçalhos do aviso de contexto (expostos pelo CORS para a tela)
    public const string NoticeHeader = "x-context-notice";
    public const string NoticeCodeHeader = "x-context-notice-code";
}

/// <summary>Ações da trilha do contexto (CTX-05). Substituem as antigas ações de troca de BU.</summary>
public static class ContextoAuditActions
{
    public const string Alterado = "contexto_alterado";
    public const string Invalidado = "contexto_invalidado";
    public const string SomenteConsulta = "contexto_somente_consulta";
    public const string SelecaoNegada = "contexto_selecao_negada";
    public const string ViolacaoIsolamento = "violacao_isolamento";
    public const string Entity = "user_sessions";
}

/// <summary>Aviso do contexto para a tela: o que mudou na sessão e a mensagem.</summary>
public sealed record ContextNoticeDto(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("target")] string Target)
{
    public const string TargetEmpresa = "empresa";
    public const string TargetProjeto = "projeto";

    public static ContextNoticeDto EmpresaInvalidada { get; } =
        new(ContextoMessages.ContextInvalidatedCode, ContextoMessages.EmpresaInvalidada, TargetEmpresa);

    public static ContextNoticeDto ProjetoInvalidado { get; } =
        new(ContextoMessages.ContextInvalidatedCode, ContextoMessages.ProjetoInvalidado, TargetProjeto);

    public static ContextNoticeDto SomenteConsulta(string status) =>
        new(ContextoMessages.ContextReadOnlyCode, ContextoMessages.PassouSomenteConsulta(status), TargetEmpresa);

    public bool Invalidou => Code == ContextoMessages.ContextInvalidatedCode;
}

/// <summary>Projeto do contexto (Projeto ativo, ou item da lista dos Projetos disponíveis): "CÓDIGO - Nome".</summary>
public sealed record ProjetoContextoDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("codigo")] string Codigo,
    [property: JsonPropertyName("nome")] string Nome)
{
    [JsonPropertyName("label")]
    public string Label => $"{Codigo} - {Nome}";
}

/// <summary>Empresa disponível para a sessão (CTX-01): "CÓDIGO - Nome", situação e a marca "(somente consulta)" do administrador global.</summary>
public sealed record EmpresaContextoDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("codigo")] string Codigo,
    [property: JsonPropertyName("nome")] string Nome,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("somente_consulta")] bool SomenteConsulta,
    [property: JsonPropertyName("role_name")] string RoleName)
{
    [JsonPropertyName("label")]
    public string Label => SomenteConsulta ? $"{Codigo} - {Nome} (somente consulta)" : $"{Codigo} - {Nome}";
}

/// <summary>Projeto lido para o contexto (sem o filtro da empresa: a sessão ainda não ativou a empresa na requisição).</summary>
public sealed record ProjetoContextoRef(int Id, int BusinessUnitId, string Codigo, string Nome, string Status);

/// <summary>
/// Retrato da sessão lido a cada requisição numa consulta só: a sessão (com refresh token valendo), a empresa do contexto (situação atual,
/// código e nome; nulos = inexistente ou excluída) e o perfil do vínculo vigente do usuário com ela.
/// </summary>
public sealed record SessionSnapshot(
    int SessionId,
    int UserId,
    int? BusinessUnitId,
    int? ProjetoId,
    string? StoredStatus,
    string? BusinessUnitStatus,
    string? BusinessUnitCode,
    string? BusinessUnitName,
    long? RoleId);

/// <summary>Sessões do servidor (CTX-02): leitura do retrato, criação, mudança do contexto e encerramento.</summary>
public interface ISessionRepository
{
    /// <summary>Retrato da sessão do usuário; nulo = sessão inexistente, de outro usuário ou sem refresh token (encerrada).</summary>
    Task<SessionSnapshot?> FindSnapshotAsync(int sessionId, int userId, CancellationToken cancellationToken = default);

    /// <summary>Sessão rastreada (para mudar o contexto).</summary>
    Task<UserSession?> FindTrackedAsync(int sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Troca o contexto só se ele ainda é o esperado (gravação condicional: requisições paralelas que perceberam a mesma mudança gravam e
    /// registram uma vez). Devolve se gravou.
    /// </summary>
    Task<bool> TryChangeContextAsync(int sessionId, int? expectedBusinessUnitId, int? expectedProjetoId, int? businessUnitId, int? projetoId,
        string? businessUnitStatus, CancellationToken cancellationToken = default);

    /// <summary>Grava a situação da empresa vista pela sessão, se ainda for a esperada. Devolve se gravou.</summary>
    Task<bool> TryChangeStoredStatusAsync(int sessionId, int businessUnitId, string? expectedStatus, string status,
        CancellationToken cancellationToken = default);

    /// <summary>Encerra a sessão: apaga os refresh tokens dela e a própria sessão.</summary>
    Task EndAsync(int sessionId, CancellationToken cancellationToken = default);

    /// <summary>Projeto não excluído pelo id, de qualquer empresa (a conferência da empresa é de quem chama).</summary>
    Task<ProjetoContextoRef?> FindProjetoAsync(int projetoId, CancellationToken cancellationToken = default);

    /// <summary>Projetos Ativos não excluídos da empresa, pelo código; com <paramref name="restricao"/>, só os listados.</summary>
    Task<IReadOnlyList<ProjetoContextoRef>> ListProjetosAtivosAsync(int businessUnitId, IReadOnlyCollection<int>? restricao,
        CancellationToken cancellationToken = default);

    /// <summary>Código e nome da empresa (mesmo excluída), para a trilha.</summary>
    Task<(string Codigo, string Nome)?> FindBusinessUnitRefAsync(int businessUnitId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Contexto da sessão validado nesta requisição (CTX-02): preenchido pela autenticação a partir da sessão do servidor — nunca da tela. É a fonte
/// da empresa ativa (antes vinha do cabeçalho <c>x-business-unit-id</c>, que deixou de ser lido) e do Projeto ativo.
/// </summary>
public interface ICurrentSessionContext
{
    /// <summary>Sessão do servidor da requisição (nula fora de requisição autenticada: processos de sistema, rotas públicas).</summary>
    int? SessionId { get; }

    int? UserId { get; }

    bool IsGlobalAdmin { get; }

    /// <summary>Empresa ativa (já conferida: disponível para o usuário).</summary>
    int? BusinessUnitId { get; }

    string? BusinessUnitCode { get; }

    string? BusinessUnitName { get; }

    string? BusinessUnitStatus { get; }

    /// <summary>Empresa Inativa ou Encerrada no contexto do administrador global: só consulta.</summary>
    bool SomenteConsulta { get; }

    /// <summary>Perfil do vínculo vigente com a empresa ativa (nulo para o administrador global sem vínculo).</summary>
    long? RoleId { get; }

    /// <summary>Projeto ativo (nulo = "Todos os Projetos").</summary>
    ProjetoContextoDto? Projeto { get; }

    /// <summary>Aviso desta requisição (contexto retirado ou passagem para somente consulta).</summary>
    ContextNoticeDto? Notice { get; }

    /// <summary>A empresa foi assumida nesta requisição por ser a única disponível (CTX-01).</summary>
    bool AutoSelecionada { get; }
}

/// <summary>Implementação mutável por escopo de <see cref="ICurrentSessionContext"/> (preenchida só pelo <see cref="SessionContextService"/>).</summary>
public sealed class SessionContextState : ICurrentSessionContext
{
    public int? SessionId { get; private set; }
    public int? UserId { get; private set; }
    public bool IsGlobalAdmin { get; private set; }
    public int? BusinessUnitId { get; private set; }
    public string? BusinessUnitCode { get; private set; }
    public string? BusinessUnitName { get; private set; }
    public string? BusinessUnitStatus { get; private set; }
    public bool SomenteConsulta { get; private set; }
    public long? RoleId { get; private set; }
    public ProjetoContextoDto? Projeto { get; private set; }
    public ContextNoticeDto? Notice { get; private set; }
    public bool AutoSelecionada { get; private set; }

    internal void Begin(int sessionId, int userId, bool isGlobalAdmin)
    {
        SessionId = sessionId;
        UserId = userId;
        IsGlobalAdmin = isGlobalAdmin;
        ClearCompany();
        Notice = null;
        AutoSelecionada = false;
    }

    internal void MarkAutoSelected() => AutoSelecionada = true;

    internal void SetCompany(int businessUnitId, string? code, string? name, string status, bool somenteConsulta, long? roleId)
    {
        BusinessUnitId = businessUnitId;
        BusinessUnitCode = code;
        BusinessUnitName = name;
        BusinessUnitStatus = status;
        SomenteConsulta = somenteConsulta;
        RoleId = roleId;
        Projeto = null;
    }

    internal void ClearCompany()
    {
        BusinessUnitId = null;
        BusinessUnitCode = null;
        BusinessUnitName = null;
        BusinessUnitStatus = null;
        SomenteConsulta = false;
        RoleId = null;
        Projeto = null;
    }

    internal void SetProjeto(ProjetoContextoDto? projeto) => Projeto = projeto;

    /// <summary>O aviso de empresa prevalece sobre o de Projeto (a empresa saiu: o Projeto sai junto).</summary>
    internal void SetNotice(ContextNoticeDto notice)
    {
        if (Notice is { Invalidou: true, Target: ContextNoticeDto.TargetEmpresa }) return;
        Notice = notice;
    }
}

/// <summary>Resultado da conferência do contexto feita na autenticação.</summary>
public enum SessionVerification
{
    /// <summary>Sessão válida (o contexto pode ter sido ajustado: ver o aviso).</summary>
    Ok,

    /// <summary>Sem sessão do servidor (token sem <c>sid</c>, sessão inexistente ou encerrada): 401 sessão inválida.</summary>
    SessionMissing,

    /// <summary>O usuário não tem mais nenhuma empresa disponível: a sessão foi encerrada (CTX-01).</summary>
    NoCompanyAvailable,
}
