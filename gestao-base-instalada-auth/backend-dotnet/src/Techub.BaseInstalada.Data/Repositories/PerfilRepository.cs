using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Application.Favoritos;
using Techub.BaseInstalada.Application.Perfil;
using Techub.BaseInstalada.Domain.Acesso;

namespace Techub.BaseInstalada.Data.Repositories;

/// <summary>Preferências, foto, preferências de tabela e filtros salvos da própria conta (tabelas sem BU nem exclusão lógica).</summary>
public sealed class PerfilRepository(BaseInstaladaDbContext context) : IPerfilRepository
{
    public Task<UserPreference?> GetPreferencesAsync(int userId, CancellationToken cancellationToken = default) =>
        context.UserPreferences.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);

    public void Add(UserPreference preference) => context.UserPreferences.Add(preference);

    public Task<UserProfilePhoto?> GetPhotoAsync(int userId, CancellationToken cancellationToken = default) =>
        context.UserProfilePhotos.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);

    public void Add(UserProfilePhoto photo) => context.UserProfilePhotos.Add(photo);

    public void Remove(UserProfilePhoto photo) => context.UserProfilePhotos.Remove(photo);

    /// <summary>Na ordem da chave primária (user_id, table_key), como o MySQL devolve sem ORDER BY.</summary>
    public async Task<IReadOnlyList<UserTablePreference>> ListTablePreferencesAsync(int userId, CancellationToken cancellationToken = default) =>
        await context.UserTablePreferences.AsNoTracking().Where(p => p.UserId == userId).OrderBy(p => p.TableKey).ToListAsync(cancellationToken);

    public Task<UserTablePreference?> GetTablePreferenceAsync(int userId, string tableKey, CancellationToken cancellationToken = default) =>
        context.UserTablePreferences.FirstOrDefaultAsync(p => p.UserId == userId && p.TableKey == tableKey, cancellationToken);

    public void Add(UserTablePreference preference) => context.UserTablePreferences.Add(preference);

    public async Task<IReadOnlyList<UserSavedFilter>> ListSavedFiltersAsync(int userId, string? screenKey, CancellationToken cancellationToken = default)
    {
        var query = context.UserSavedFilters.AsNoTracking().Where(f => f.UserId == userId);
        if (screenKey is not null) query = query.Where(f => f.ScreenKey == screenKey);
        return await query.OrderBy(f => f.ScreenKey).ThenBy(f => f.Name).ThenBy(f => f.Id).ToListAsync(cancellationToken);
    }

    public Task<int> CountSavedFiltersAsync(int userId, string? screenKey, CancellationToken cancellationToken = default) =>
        screenKey is null
            ? context.UserSavedFilters.CountAsync(f => f.UserId == userId, cancellationToken)
            : context.UserSavedFilters.CountAsync(f => f.UserId == userId && f.ScreenKey == screenKey, cancellationToken);

    public Task<bool> SavedFilterNameExistsAsync(int userId, string screenKey, string nameKey, int? exceptId, CancellationToken cancellationToken = default) =>
        context.UserSavedFilters.AnyAsync(f => f.UserId == userId && f.ScreenKey == screenKey && f.NameKey == nameKey && (exceptId == null || f.Id != exceptId),
            cancellationToken);

    public Task<UserSavedFilter?> GetSavedFilterAsync(int userId, int id, CancellationToken cancellationToken = default) =>
        context.UserSavedFilters.FirstOrDefaultAsync(f => f.Id == id && f.UserId == userId, cancellationToken);

    public async Task<IReadOnlyList<UserSavedFilter>> ListScreenFiltersForUpdateAsync(int userId, string screenKey, CancellationToken cancellationToken = default) =>
        await context.UserSavedFilters.Where(f => f.UserId == userId && f.ScreenKey == screenKey).ToListAsync(cancellationToken);

    public void Add(UserSavedFilter filter) => context.UserSavedFilters.Add(filter);

    public void Remove(UserSavedFilter filter) => context.UserSavedFilters.Remove(filter);
}

/// <summary>Favoritos (<c>user_favorites</c>): o filtro global de exclusão lógica já tira os excluídos.</summary>
public sealed class FavoriteRepository(BaseInstaladaDbContext context) : IFavoriteRepository
{
    public async Task<IReadOnlyList<UserFavorite>> ListActiveAsync(int userId, CancellationToken cancellationToken = default) =>
        await context.UserFavorites.AsNoTracking()
            .Where(f => f.UserId == userId && f.IsActive)
            .OrderBy(f => f.SortOrder).ThenBy(f => f.CreatedAt).ThenBy(f => f.Id)
            .ToListAsync(cancellationToken);

    public Task<UserFavorite?> FindActiveAsync(int userId, string type, string key, CancellationToken cancellationToken = default) =>
        context.UserFavorites.Where(f => f.UserId == userId && f.Type == type && f.Key == key && f.IsActive)
            .OrderBy(f => f.Id).FirstOrDefaultAsync(cancellationToken);

    public Task<UserFavorite?> GetActiveAsync(int userId, int id, CancellationToken cancellationToken = default) =>
        context.UserFavorites.FirstOrDefaultAsync(f => f.Id == id && f.UserId == userId && f.IsActive, cancellationToken);

    public void Add(UserFavorite favorite) => context.UserFavorites.Add(favorite);
}
