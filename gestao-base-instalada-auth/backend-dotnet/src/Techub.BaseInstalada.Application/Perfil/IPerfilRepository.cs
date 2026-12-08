using Techub.BaseInstalada.Domain.Acesso;

namespace Techub.BaseInstalada.Application.Perfil;

/// <summary>
/// Personalização da própria conta (tabelas <c>user_preferences</c>, <c>user_profile_photos</c>, <c>user_table_preferences</c> e
/// <c>user_saved_filters</c>). Os métodos <c>Get…</c> devolvem a entidade rastreada (para alterar e gravar pela unidade de trabalho).
/// </summary>
public interface IPerfilRepository
{
    Task<UserPreference?> GetPreferencesAsync(int userId, CancellationToken cancellationToken = default);

    void Add(UserPreference preference);

    Task<UserProfilePhoto?> GetPhotoAsync(int userId, CancellationToken cancellationToken = default);

    void Add(UserProfilePhoto photo);

    void Remove(UserProfilePhoto photo);

    /// <summary>Preferências de tabela do usuário (sem rastreamento), pela chave da tabela.</summary>
    Task<IReadOnlyList<UserTablePreference>> ListTablePreferencesAsync(int userId, CancellationToken cancellationToken = default);

    Task<UserTablePreference?> GetTablePreferenceAsync(int userId, string tableKey, CancellationToken cancellationToken = default);

    void Add(UserTablePreference preference);

    /// <summary>Filtros salvos do usuário (de uma tela, se informada), por tela e nome (sem rastreamento).</summary>
    Task<IReadOnlyList<UserSavedFilter>> ListSavedFiltersAsync(int userId, string? screenKey, CancellationToken cancellationToken = default);

    /// <summary>Quantidade de filtros salvos do usuário (de uma tela, se informada).</summary>
    Task<int> CountSavedFiltersAsync(int userId, string? screenKey, CancellationToken cancellationToken = default);

    /// <summary>Já existe filtro da tela com este nome comparável (fora o <paramref name="exceptId"/>)?</summary>
    Task<bool> SavedFilterNameExistsAsync(int userId, string screenKey, string nameKey, int? exceptId, CancellationToken cancellationToken = default);

    Task<UserSavedFilter?> GetSavedFilterAsync(int userId, int id, CancellationToken cancellationToken = default);

    /// <summary>Filtros da tela (rastreados), para desmarcar o "padrão da tela".</summary>
    Task<IReadOnlyList<UserSavedFilter>> ListScreenFiltersForUpdateAsync(int userId, string screenKey, CancellationToken cancellationToken = default);

    void Add(UserSavedFilter filter);

    void Remove(UserSavedFilter filter);
}
