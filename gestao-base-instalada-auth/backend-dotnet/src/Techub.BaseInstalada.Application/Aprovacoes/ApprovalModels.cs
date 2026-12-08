using System.Security.Cryptography;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Auditoria;

namespace Techub.BaseInstalada.Application.Aprovacoes;

/// <summary>Mensagens do ApprovalController/ApprovalService do Node.</summary>
public static class ApprovalMessages
{
    public const string TokenValido = "Token válido.";
    public const string TokenInvalidoErro = "Token inválido.";
    public const string ParametrosAusentes = "Parâmetros obrigatórios ausentes.";
    public const string Aprovado = "Usuário aprovado e ativado com sucesso.";
    public const string AprovarErro = "Erro ao aprovar usuário.";
    public const string Rejeitado = "Solicitação de usuário rejeitada.";
    public const string RejeitarErro = "Erro ao rejeitar usuário.";
    public const string PendentesListados = "Aprovações pendentes listadas.";
    public const string PendentesErro = "Erro ao listar pendentes.";
    public const string Detalhe = "Detalhe do cadastro pendente.";
    public const string DetalheErro = "Erro ao carregar detalhe.";
    public const string AdminAprovado = "Usuário aprovado com sucesso.";
    public const string AdminAprovarObrigatorios = "userId, role_id e business_unit_id são obrigatórios.";
    public const string AdminRejeitado = "Usuário rejeitado com sucesso.";
    public const string AdminRejeitarObrigatorios = "userId e rejection_reason são obrigatórios.";
    public const string MotivoRejeicaoObrigatorio = "Informe o motivo da rejeição.";
    public const string AprovadoComAcesso = "Usuário aprovado e acesso configurado com sucesso.";
    public const string BusinessUnitObrigatoria = "Pelo menos uma Business Unit é obrigatória para aprovar.";

    public const string LinkInvalido = "Link de aprovação inválido.";
    public const string LinkUtilizado = "Este link de aprovação já foi utilizado.";
    public const string LinkExpirado = "Este link de aprovação expirou.";
    public const string NaoPendente = "Esta solicitação não está mais pendente.";
    public const string UsuarioAssociadoNaoEncontrado = "Usuário associado não encontrado.";
    public const string UsuarioNaoEncontrado = "Usuário não encontrado.";
    public const string UsuarioNaoPendente = "Usuário não encontrado ou não está pendente.";
    public const string PapelNaoEncontrado = "Papel não encontrado.";
    public const string BusinessUnitNaoEncontrada = "Business Unit não encontrada.";
    public const string ApprovalEmailNaoConfigurado = "APPROVAL_EMAIL não configurado. Configure em Configurações → Segurança.";
}

/// <summary>Situações de <c>approval_requests.status</c>.</summary>
public static class ApprovalStatus
{
    public const string Pendente = "PENDENTE";
    public const string Aprovado = "APROVADO";
    public const string Rejeitado = "REJEITADO";
}

/// <summary>Tokens aleatórios no formato do <c>crypto.randomUUID()</c> do Node (UUID v4 em minúsculas), gerados pelo gerador criptográfico.</summary>
public static class SecureTokens
{
    public static string RandomUuid()
    {
        Span<byte> bytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(bytes);
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40); // versão 4
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80); // variante RFC 4122
        var hex = Convert.ToHexStringLower(bytes);
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..]}";
    }
}

/// <summary>GET /api/approval/validate/:token — <c>{ request: { id, status, requested_at }, user: { ... } }</c>.</summary>
public sealed record ApprovalValidationDto(ApprovalRequestInfoDto Request, ApprovalUserInfoDto User);

public sealed record ApprovalRequestInfoDto(int Id, string Status, DateTime? RequestedAt);

public sealed record ApprovalUserInfoDto(int Id, string Name, string Email, string Login, string AuthType, string? Position, string? Department);

/// <summary>GET /api/v1/admin/approval/pending — usuário PENDENTE com a solicitação PENDENTE (LEFT JOIN).</summary>
public sealed record PendingApprovalDto(int Id, string Name, string Email, string Login, string AuthType, DateTime RegisteredAt, int? RequestId,
    string? RequestStatus);

/// <summary>GET /api/v1/admin/approval/pending/:userId.</summary>
public sealed record PendingDetailDto(int Id, string Name, string Email, string Login, string AuthType, string Status, DateTime CreatedAt,
    int? RequestId, string? RequestStatus, string? RejectionReason);

/// <summary>Solicitações e tokens de aprovação de cadastro (<c>approval_requests</c>, <c>approval_tokens</c>) e o que a aprovação grava.</summary>
public interface IApprovalRepository
{
    void AddRequest(ApprovalRequest request);

    void AddToken(ApprovalToken token);

    void AddAssignment(UserBusinessUnit assignment);

    void AddAuditLog(AuditLog row);

    /// <summary>Token por um dos valores (o hash do link e, se for UUID, o texto antigo — <see cref="OneTimeTokens.LookupValues"/>), rastreado.</summary>
    Task<ApprovalToken?> FindTokenAsync(IReadOnlyCollection<string> values, CancellationToken cancellationToken = default);

    /// <summary>Solicitação pelo id (rastreada).</summary>
    Task<ApprovalRequest?> FindRequestAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Usuário pelo id, rastreado, mesmo excluído (o <c>where({ id })</c> do Node não filtra <c>deleted_at</c>).</summary>
    Task<User?> FindUserAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Usuário PENDENTE e não excluído (rastreado).</summary>
    Task<User?> FindPendingUserAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Usuário não excluído, em qualquer situação.</summary>
    Task<User?> FindNotDeletedUserAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Solicitação mais recente do usuário (por <c>requested_at</c> e id, do mais recente para o mais antigo).</summary>
    Task<ApprovalRequest?> FindLatestRequestAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Solicitações PENDENTES do usuário (rastreadas).</summary>
    Task<IReadOnlyList<ApprovalRequest>> ListPendingRequestsAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Tokens ainda não usados das solicitações do usuário (rastreados).</summary>
    Task<IReadOnlyList<ApprovalToken>> ListUnusedTokensAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Usuários PENDENTES não excluídos com a solicitação PENDENTE (LEFT JOIN), pela data de cadastro.</summary>
    Task<IReadOnlyList<PendingApprovalDto>> ListPendingAsync(CancellationToken cancellationToken = default);

    /// <summary>Perfil não excluído com o id (o <c>assertApprovalTargets</c> do Node de 30/11: <c>whereNull('deleted_at')</c>).</summary>
    Task<bool> RoleExistsAsync(long roleId, CancellationToken cancellationToken = default);

    /// <summary>BU não excluída com o id (o <c>assertApprovalTargets</c> do Node de 30/11).</summary>
    Task<bool> BusinessUnitExistsAsync(int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>Vínculo ATIVO (não excluído) do usuário com a BU, rastreado — o <c>assignActiveBusinessUnitRole</c> do Node de 30/11.</summary>
    Task<UserBusinessUnit?> FindActiveAssignmentAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>Há vínculo ativo do usuário com a BU (o índice único <c>ux_user_business_units_user_bu_active</c>)?</summary>
    Task<bool> ActiveAssignmentExistsAsync(int userId, int businessUnitId, CancellationToken cancellationToken = default);
}
