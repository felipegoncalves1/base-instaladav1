using System.Text.Json;
using System.Text.Json.Nodes;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Perfil;

/// <summary>
/// Preferências de listas da própria conta (ListPreferencesService do Node): por tabela, colunas ocultas e densidade; filtros
/// salvos por tela, com nome único (sem acento/caixa) e no máximo um "padrão da tela" — 20 por tela, 200 por conta. Sem trilha,
/// como no Node. (A resposta 503 MIGRATION_PENDING do Node, para tabela ainda não criada, não existe aqui: as tabelas vêm da
/// migration do EF.)
/// </summary>
public sealed class ListPreferencesService(IPerfilRepository repository, IUnitOfWork unitOfWork, IClock clock)
{
    // ── Tabelas ──────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>GET /api/auth/me/table-preferences: <c>{ [tableKey]: { hiddenColumns, density } }</c> (densidade desconhecida = confortável).</summary>
    public async Task<JsonObject> GetTablePreferencesAsync(int userId, CancellationToken cancellationToken = default)
    {
        var result = new JsonObject();
        foreach (var row in await repository.ListTablePreferencesAsync(userId, cancellationToken))
        {
            result[row.TableKey] = new JsonObject
            {
                ["hiddenColumns"] = new JsonArray(ListPreferences.ParseHidden(row.HiddenColumns).Select(c => (JsonNode?)JsonValue.Create(c)).ToArray()),
                ["density"] = ListPreferences.Densities.Contains(row.Density) ? row.Density : ListPreferences.Comfortable,
            };
        }
        return result;
    }

    /// <summary>PUT /api/auth/me/table-preferences/:tableKey: grava (inclui ou substitui) e devolve <c>{ hiddenColumns, density }</c>.</summary>
    public async Task<Result<TablePreferenceDto>> SaveTablePreferenceAsync(int userId, string? tableKey, JsonElement? body,
        CancellationToken cancellationToken = default)
    {
        var key = ListPreferences.ParseKey(tableKey, "tableKey");
        if (key.IsFailure) return key.Error!;
        var preference = ListPreferences.ParseTablePreference(body);
        if (preference.IsFailure) return preference.Error!;

        var row = await repository.GetTablePreferenceAsync(userId, key.Value, cancellationToken);
        if (row is null)
        {
            row = new UserTablePreference { UserId = userId, TableKey = key.Value };
            repository.Add(row);
        }
        row.HiddenColumns = ListPreferences.SerializeHidden(preference.Value.HiddenColumns);
        row.Density = preference.Value.Density;
        row.UpdatedAt = clock.Now;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return preference.Value;
    }

    // ── Filtros salvos ───────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>GET /api/auth/me/saved-filters?screen=: os filtros do usuário (de uma tela), por tela e nome.</summary>
    public async Task<IReadOnlyList<SavedFilterDto>> ListSavedFiltersAsync(int userId, string? screenKey, CancellationToken cancellationToken = default) =>
        (await repository.ListSavedFiltersAsync(userId, screenKey, cancellationToken)).Select(ToDto).ToList();

    /// <summary>
    /// POST /api/auth/me/saved-filters (<c>{ screen, name, query, isDefault? }</c>): limites da conta e da tela, nome único na tela e
    /// "padrão" exclusivo, numa transação. Devolve o filtro criado.
    /// </summary>
    public async Task<Result<SavedFilterDto>> CreateSavedFilterAsync(int userId, JsonElement? body, CancellationToken cancellationToken = default)
    {
        var screen = ListPreferences.ParseKey(NodeCompat.StringProperty(body, "screen"), "screen");
        if (screen.IsFailure) return screen.Error!;
        var input = ListPreferences.ParseSavedFilterInput(body);
        if (input.IsFailure) return input.Error!;
        var (name, query, isDefault) = (input.Value.Name!, input.Value.Query!, input.Value.IsDefault == true);
        var screenKey = screen.Value;

        return await unitOfWork.ExecuteInTransactionAsync<Result<SavedFilterDto>>(async ct =>
        {
            var key = ListPreferences.NameKey(name);
            if (await repository.CountSavedFiltersAsync(userId, null, ct) >= ListPreferences.SavedFiltersPerAccount)
                return Error.Conflict(PerfilMessages.LimiteConta);
            if (await repository.CountSavedFiltersAsync(userId, screenKey, ct) >= ListPreferences.SavedFiltersPerScreen)
                return Error.Conflict(PerfilMessages.LimiteTela);
            if (await repository.SavedFilterNameExistsAsync(userId, screenKey, key, null, ct))
                return Error.Conflict(PerfilMessages.FiltroDuplicado, "name");
            if (isDefault)
                foreach (var other in await repository.ListScreenFiltersForUpdateAsync(userId, screenKey, ct)) other.IsDefault = false;

            var filter = new UserSavedFilter { UserId = userId, ScreenKey = screenKey, Name = name, NameKey = key, Query = query, IsDefault = isDefault };
            repository.Add(filter);
            await unitOfWork.SaveChangesAsync(ct);
            return ToDto(filter);
        }, cancellationToken);
    }

    /// <summary>
    /// PUT /api/auth/me/saved-filters/:id: renomear (nome único na tela), trocar a consulta ou marcar/desmarcar o padrão (desmarca os
    /// outros da tela). Devolve o filtro atualizado.
    /// </summary>
    public async Task<Result<SavedFilterDto>> UpdateSavedFilterAsync(int userId, int id, JsonElement? body, CancellationToken cancellationToken = default)
    {
        if (id <= 0) return Error.NotFound(PerfilMessages.FiltroNaoEncontrado);
        var change = ListPreferences.ParseSavedFilterInput(body, partial: true);
        if (change.IsFailure) return change.Error!;

        return await unitOfWork.ExecuteInTransactionAsync<Result<SavedFilterDto>>(async ct =>
        {
            var row = await repository.GetSavedFilterAsync(userId, id, ct);
            if (row is null) return Error.NotFound(PerfilMessages.FiltroNaoEncontrado);
            if (change.Value.Name is { } name)
            {
                var key = ListPreferences.NameKey(name);
                if (await repository.SavedFilterNameExistsAsync(userId, row.ScreenKey, key, id, ct))
                    return Error.Conflict(PerfilMessages.FiltroDuplicado, "name");
                row.Name = name;
                row.NameKey = key;
            }
            if (change.Value.Query is { } query) row.Query = query;
            if (change.Value.IsDefault is { } isDefault)
            {
                if (isDefault)
                    foreach (var other in await repository.ListScreenFiltersForUpdateAsync(userId, row.ScreenKey, ct)) other.IsDefault = false;
                row.IsDefault = isDefault;
            }
            row.UpdatedAt = clock.Now; // `update.updated_at = trx.fn.now()` (mesmo sem outro campo)
            await unitOfWork.SaveChangesAsync(ct);
            return ToDto(row);
        }, cancellationToken);
    }

    /// <summary>DELETE /api/auth/me/saved-filters/:id (só do próprio usuário).</summary>
    public async Task<Result> DeleteSavedFilterAsync(int userId, int id, CancellationToken cancellationToken = default)
    {
        if (id <= 0) return Error.NotFound(PerfilMessages.FiltroNaoEncontrado);
        var row = await repository.GetSavedFilterAsync(userId, id, cancellationToken);
        if (row is null) return Error.NotFound(PerfilMessages.FiltroNaoEncontrado);
        repository.Remove(row);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private static SavedFilterDto ToDto(UserSavedFilter row) => new(row.Id, row.ScreenKey, row.Name, row.Query ?? string.Empty, row.IsDefault);
}
