using System.Text.Json;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Favoritos;

/// <summary>Mensagens do FavoritesController/FavoritesService do Node.</summary>
public static class FavoritesMessages
{
    public const string Listados = "Favoritos listados.";
    public const string ListarErro = "Erro ao listar favoritos.";
    public const string Adicionado = "Favorito adicionado.";
    public const string Removido = "Favorito removido.";
    public const string AlternarErro = "Erro ao alternar favorito.";
    public const string RemoverErro = "Erro ao remover favorito.";
    public const string Obrigatorios = "key, label e route são obrigatórios.";
    public const string NaoEncontrado = "Favorito não encontrado.";
    public const string SortOrderInvalido = "sortOrder deve ser um número inteiro.";

    public static string PermissaoNegada(string modulo) => $"Permissão negada para favoritar o módulo \"{modulo}\".";

    public static string TipoInvalido => $"Tipo de favorito inválido. Use: {string.Join(", ", FavoritesService.Types)}.";

    public static string DeveSerTexto(string field) => $"{field} deve ser texto.";

    public static string TamanhoMaximo(string field, int max) => $"{field} deve ter no máximo {max} caracteres.";
}

/// <summary>Favorito: <c>{ id, type, key, label, route, icon, module_name, sort_order }</c>.</summary>
public sealed record FavoriteDto(int Id, string Type, string Key, string Label, string Route, string? Icon, string? ModuleName, int SortOrder)
{
    public static FavoriteDto From(UserFavorite f) => new(f.Id, f.Type, f.Key, f.Label, f.Route, f.Icon, f.ModuleName, f.SortOrder);
}

/// <summary>Resultado do toggle: <c>{ added, favorite }</c> (<c>favorite</c> nulo quando removeu).</summary>
public sealed record FavoriteToggleDto(bool Added, FavoriteDto? Favorite);

/// <summary>Favoritos do usuário (tabela <c>user_favorites</c>, exclusão lógica; não são por BU).</summary>
public interface IFavoriteRepository
{
    /// <summary>Favoritos ativos do usuário, por ordem e data de criação.</summary>
    Task<IReadOnlyList<UserFavorite>> ListActiveAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Favorito ativo (rastreado) do usuário com este tipo e chave.</summary>
    Task<UserFavorite?> FindActiveAsync(int userId, string type, string key, CancellationToken cancellationToken = default);

    /// <summary>Favorito ativo (rastreado) do usuário pelo id.</summary>
    Task<UserFavorite?> GetActiveAsync(int userId, int id, CancellationToken cancellationToken = default);

    void Add(UserFavorite favorite);
}

/// <summary>
/// Favoritos do menu (FavoritesService do Node). A lista some com os favoritos de módulos que o perfil não lê mais (permissões do
/// escopo da BU ativa); o toggle confere a leitura do módulo antes de favoritar e alterna (remove o ativo ou inclui um novo).
/// Trilha <c>favorito_adicionado</c>/<c>favorito_removido</c> com a BU ativa.
/// </summary>
public sealed class FavoritesService(
    IFavoriteRepository repository,
    IUnitOfWork unitOfWork,
    AuditService audit,
    ICurrentOperationalScope currentScope,
    IClock clock)
{
    public static readonly string[] Types = ["MENU", "ACTION", "FILTER"];

    private IReadOnlyList<EffectivePermissionDto> Permissions => currentScope.Scope?.Permissions ?? [];

    /// <summary>GET /api/v1/favorites.</summary>
    public async Task<IReadOnlyList<FavoriteDto>> ListAsync(int userId, CancellationToken cancellationToken = default) =>
        (await ListVisibleAsync(repository, userId, Permissions, cancellationToken)).ToList();

    /// <summary>Favoritos visíveis com estas permissões (também usado pela tela Início).</summary>
    public static async Task<IReadOnlyList<FavoriteDto>> ListVisibleAsync(IFavoriteRepository repository, int userId,
        IReadOnlyList<EffectivePermissionDto> permissions, CancellationToken cancellationToken = default) =>
        (await repository.ListActiveAsync(userId, cancellationToken))
            .Where(f => HasReadPermission(permissions, f.ModuleName))
            .Select(FavoriteDto.From)
            .ToList();

    /// <summary>
    /// POST /api/v1/favorites/toggle (<c>{ type?, key, label, route, moduleName?, icon?, sortOrder? }</c>): <c>key</c>, <c>label</c> e
    /// <c>route</c> obrigatórios (400 BAD_REQUEST, como o <c>sendError</c> do Node); depois o <see cref="ValidatePayload"/> (400 no campo,
    /// Node desde 30/11); leitura do módulo (403); remove o favorito ativo do mesmo tipo e chave, ou inclui. Uma ordem fora da faixa do
    /// INT é o erro de banco do Node: a exceção vira o 500 de fallback da rota.
    /// </summary>
    public async Task<Result<FavoriteToggleDto>> ToggleAsync(int userId, JsonElement? body, CancellationToken cancellationToken = default)
    {
        var rawKey = NodeCompat.Property(body, "key");
        var rawLabel = NodeCompat.Property(body, "label");
        var rawRoute = NodeCompat.Property(body, "route");
        if (!NodeCompat.IsTruthy(rawKey) || !NodeCompat.IsTruthy(rawLabel) || !NodeCompat.IsTruthy(rawRoute))
            return new Error(ErrorType.Validation, FavoritesMessages.Obrigatorios, "BAD_REQUEST");

        // `type ?? 'MENU'`, `moduleName ?? null`, `icon ?? null`, `sortOrder ?? 0`
        var rawType = NullIfNullish(NodeCompat.Property(body, "type"));
        var rawModule = NullIfNullish(NodeCompat.Property(body, "moduleName"));
        var rawIcon = NullIfNullish(NodeCompat.Property(body, "icon"));
        var rawSortOrder = NullIfNullish(NodeCompat.Property(body, "sortOrder"));
        if (ValidatePayload(rawType, rawKey, rawLabel, rawRoute, rawIcon, rawModule, rawSortOrder) is { } invalido) return invalido;

        // Validado: tipo da lista; key/label/route texto; ícone e módulo texto ou nulo; ordem inteira (ou 0).
        var type = rawType?.GetString() ?? "MENU";
        var key = rawKey!.Value.GetString()!;
        var moduleName = rawModule?.GetString();
        if (!HasReadPermission(Permissions, moduleName))
            return Error.Forbidden(FavoritesMessages.PermissaoNegada(moduleName!));

        var existing = await repository.FindActiveAsync(userId, type, key, cancellationToken);
        if (existing is not null)
        {
            existing.DeletedAt = clock.Now;
            existing.IsActive = false;
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.SuccessAsync("favorito_removido", "user_favorites", existing.Id, new AuditValues
            {
                ["type"] = type,
                ["key"] = key,
                ["label"] = existing.Label,
            }, cancellationToken: cancellationToken);
            return new FavoriteToggleDto(false, null);
        }

        var favorite = new UserFavorite
        {
            UserId = userId,
            Type = type,
            Key = key,
            Label = rawLabel!.Value.GetString()!,
            Route = rawRoute!.Value.GetString()!,
            Icon = rawIcon?.GetString(),
            ModuleName = moduleName,
            // Inteiro fora da faixa do INT = o erro de banco do Node (OverflowException → 500 de fallback).
            SortOrder = rawSortOrder is { } ordem ? Convert.ToInt32(ordem.GetDouble()) : 0,
            IsActive = true,
        };
        repository.Add(favorite);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.SuccessAsync("favorito_adicionado", "user_favorites", favorite.Id, newValues: new AuditValues
        {
            ["type"] = type,
            ["key"] = key,
            ["label"] = favorite.Label,
            ["route"] = favorite.Route,
        }, cancellationToken: cancellationToken);
        return new FavoriteToggleDto(true, FavoriteDto.From(favorite));
    }

    /// <summary>Tamanho máximo de cada texto do favorito (as colunas de <c>user_favorites</c>), na ordem em que o Node confere.</summary>
    private static readonly (string Field, int Max)[] MaxLengths = [("key", 100), ("label", 200), ("route", 500), ("icon", 100), ("moduleName", 100)];

    /// <summary>
    /// <c>validateFavoritePayload</c> do Node (30/11; antes, tipo fora da lista ou texto maior que a coluna caía no erro do banco → 500):
    /// tipo (ausente = MENU) igual a MENU, ACTION ou FILTER (400 no campo <c>type</c>); <c>key</c> (100), <c>label</c> (200),
    /// <c>route</c> (500), <c>icon</c> (100) e <c>moduleName</c> (100) texto e no tamanho (400 no campo; ausente/nulo passa);
    /// <c>sortOrder</c> (ausente = 0) número inteiro (<c>Number.isInteger</c>: texto, fração ou booleano = 400 no campo). Nulo = válido.
    /// </summary>
    public static Error? ValidatePayload(JsonElement? type, JsonElement? key, JsonElement? label, JsonElement? route, JsonElement? icon,
        JsonElement? moduleName, JsonElement? sortOrder)
    {
        if (NullIfNullish(type) is { } tipo && (tipo.ValueKind != JsonValueKind.String || !Types.Contains(tipo.GetString(), StringComparer.Ordinal)))
            return Error.Validation(FavoritesMessages.TipoInvalido, "type");
        JsonElement?[] values = [key, label, route, icon, moduleName];
        for (var i = 0; i < MaxLengths.Length; i++)
        {
            if (NullIfNullish(values[i]) is not { } value) continue;
            var (field, max) = MaxLengths[i];
            if (value.ValueKind != JsonValueKind.String) return Error.Validation(FavoritesMessages.DeveSerTexto(field), field);
            if (value.GetString()!.Length > max) return Error.Validation(FavoritesMessages.TamanhoMaximo(field, max), field);
        }
        if (NullIfNullish(sortOrder) is { } ordem
            && !(ordem.ValueKind == JsonValueKind.Number && ordem.TryGetDouble(out var numero) && double.IsFinite(numero) && Math.Floor(numero) == numero))
            return Error.Validation(FavoritesMessages.SortOrderInvalido, "sortOrder");
        return null;
    }

    /// <summary>DELETE /api/v1/favorites/:id: exclusão lógica do favorito ativo do próprio usuário (404 se não houver).</summary>
    public async Task<Result> RemoveAsync(int userId, int id, CancellationToken cancellationToken = default)
    {
        var row = await repository.GetActiveAsync(userId, id, cancellationToken);
        if (row is null) return Error.NotFound(FavoritesMessages.NaoEncontrado);
        row.DeletedAt = clock.Now;
        row.IsActive = false;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.SuccessAsync("favorito_removido", "user_favorites", id, new AuditValues { ["key"] = row.Key, ["label"] = row.Label },
            cancellationToken: cancellationToken);
        return Result.Success();
    }

    /// <summary><c>hasReadPermission</c>: sem módulo (vazio) não restringe; senão o perfil precisa ler o módulo (igualdade estrita).</summary>
    public static bool HasReadPermission(IReadOnlyList<EffectivePermissionDto> permissions, string? moduleName) =>
        string.IsNullOrEmpty(moduleName) || permissions.Any(p => p.ModuleName == moduleName && p.CanRead);

    /// <summary><c>valor ?? null</c>: ausente ou <c>null</c> do JSON = nulo.</summary>
    private static JsonElement? NullIfNullish(JsonElement? value) =>
        value is null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } ? null : value;
}
