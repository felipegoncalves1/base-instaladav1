namespace Techub.BaseInstalada.Domain.Acesso;

/// <summary>Situações do usuário (<c>users.status</c>).</summary>
public static class UserStatus
{
    public const string Pendente = "PENDENTE";
    public const string Ativo = "ATIVO";
    public const string Bloqueado = "BLOQUEADO";
    public const string Inativo = "INATIVO";
}

/// <summary>Tipo de autenticação do usuário (<c>users.auth_type</c>).</summary>
public static class UserAuthType
{
    public const string Local = "local";
    public const string ActiveDirectory = "ad";
}

public partial class User
{
    public bool IsActive => Status == UserStatus.Ativo;
}

public partial class RefreshToken
{
    /// <summary>Data de criação ausente conta como a mais antiga (ordenação dos tokens do usuário).</summary>
    public DateTime CreatedAtOrMin => CreatedAt ?? DateTime.MinValue;
}
