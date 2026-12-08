using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.Domain.Acesso;

/// <summary>
/// Tabela <c>user_sessions</c> (bloco B04, CTX-02): a sessão autenticada no servidor, com o contexto de trabalho — a empresa ativa e o Projeto
/// ativo (nulo = "Todos os Projetos"). Nasce no login, passa de um refresh token para o seguinte na renovação e vale enquanto tiver um refresh
/// token (<c>refresh_tokens.session_id</c>): logout, troca de senha e o encerramento das sessões pelo administrador apagam os tokens e a sessão
/// deixa de valer. O token de acesso leva o id (<c>sid</c>); o contexto nunca vem da tela.
/// </summary>
public partial class UserSession : Entity<int>, IAudited
{
    public int UserId { get; set; }

    /// <summary>Empresa ativa (nula = sem contexto: a escolha da empresa ainda não foi feita, ou a empresa saiu do contexto).</summary>
    public int? BusinessUnitId { get; set; }

    /// <summary>Projeto ativo (nulo = "Todos os Projetos", isto é, os da abrangência do usuário).</summary>
    public int? ProjetoId { get; set; }

    /// <summary>
    /// Situação da empresa ativa vista pela sessão na última conferência — serve para perceber a passagem da empresa do contexto do administrador
    /// global para Inativa/Encerrada (somente consulta) e registrar essa passagem uma vez.
    /// </summary>
    public string? BusinessUnitStatus { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
