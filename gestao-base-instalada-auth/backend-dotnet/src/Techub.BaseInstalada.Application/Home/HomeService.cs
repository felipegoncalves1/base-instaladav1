using System.Text.Json.Serialization;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Application.Favoritos;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Authorization;

namespace Techub.BaseInstalada.Application.Home;

/// <summary>Contagens e listas da tela Início (consultas do HomeService do Node).</summary>
public interface IHomeRepository
{
    /// <summary>Vínculos não excluídos do usuário com BUs (todas).</summary>
    Task<int> CountUserBusinessUnitsAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Nome da BU não excluída; nulo se não houver.</summary>
    Task<string?> FindBusinessUnitNameAsync(int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>Nome do perfil não excluído; nulo se não houver.</summary>
    Task<string?> FindRoleNameAsync(long roleId, CancellationToken cancellationToken = default);

    /// <summary>Usuários PENDENTE não excluídos (de todas as BUs).</summary>
    Task<int> CountPendingUsersAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Ciclos não excluídos da BU com situação ATIVO e status entre <paramref name="statuses"/> (e sem monitoramento, se pedido);
    /// <paramref name="projetoIds"/> não nulo = desses projetos ou sem projeto (<c>whereIn(...).orWhereNull(...)</c> do Node desde 30/11,
    /// como a listagem e o dashboard); lista vazia = nada.
    /// </summary>
    Task<int> CountCiclosAtivosAsync(int businessUnitId, IReadOnlyCollection<string> statuses, bool onlyWithoutMonitoring,
        IReadOnlyCollection<int>? projetoIds, CancellationToken cancellationToken = default);

    /// <summary>Ativos ATIVO não excluídos da BU sem ciclo com situação ATIVO (em qualquer BU).</summary>
    Task<int> CountAtivosSemCicloAsync(int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary>Contratos ATIVO não excluídos da BU com fim depois de <paramref name="hoje"/> e até <paramref name="limite"/>.</summary>
    Task<int> CountContratosVencendoAsync(int businessUnitId, DateTime hoje, DateTime limite, CancellationToken cancellationToken = default);

    /// <summary>Projetos não excluídos da BU (só ATIVO, se pedido; só os ids, se informados), por nome; até <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<HomeProjetoDto>> ListProjetosAsync(int businessUnitId, bool onlyAtivos, IReadOnlyCollection<int>? ids, int? limit,
        CancellationToken cancellationToken = default);
}

/// <summary>Dados da tela Início: <c>{ welcome, quickActions, pending, authorizedProjects, favorites }</c>.</summary>
public sealed record HomeDto(
    [property: JsonPropertyName("welcome")] HomeWelcomeDto Welcome,
    [property: JsonPropertyName("quickActions")] IReadOnlyList<QuickActionDto> QuickActions,
    [property: JsonPropertyName("pending")] IReadOnlyList<PendingItemDto> Pending,
    [property: JsonPropertyName("authorizedProjects")] AuthorizedProjectsDto AuthorizedProjects,
    [property: JsonPropertyName("favorites")] IReadOnlyList<FavoriteDto> Favorites);

public sealed record HomeWelcomeDto(
    [property: JsonPropertyName("userName")] string UserName,
    [property: JsonPropertyName("activeBusinessUnit")] HomeBusinessUnitDto ActiveBusinessUnit,
    [property: JsonPropertyName("roleName")] string RoleName,
    [property: JsonPropertyName("authType")] string AuthType,
    [property: JsonPropertyName("businessUnitsCount")] int BusinessUnitsCount,
    [property: JsonPropertyName("accessMode")] string AccessMode,
    [property: JsonPropertyName("authorizedProjectsCount")] int? AuthorizedProjectsCount);

public sealed record HomeBusinessUnitDto([property: JsonPropertyName("id")] int Id, [property: JsonPropertyName("name")] string Name);

/// <summary>Ação rápida: <c>{ key, label, description, route, moduleName, icon }</c>.</summary>
public sealed record QuickActionDto(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("route")] string Route,
    [property: JsonPropertyName("moduleName")] string ModuleName,
    [property: JsonPropertyName("icon")] string Icon);

/// <summary>Pendência: <c>{ key, label, count, description, route, severity }</c>.</summary>
public sealed record PendingItemDto(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("count")] int Count,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("route")] string Route,
    [property: JsonPropertyName("severity")] string Severity);

/// <summary>Projetos autorizados: <c>{ mode, message, items }</c>.</summary>
public sealed record AuthorizedProjectsDto(
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("items")] IReadOnlyList<HomeProjetoDto> Items);

/// <summary>Projeto da Início: <c>{ id, codigo_projeto, nome_projeto, status }</c>.</summary>
public sealed record HomeProjetoDto(int Id, string CodigoProjeto, string NomeProjeto, string Status);

/// <summary>Ação rápida do catálogo com a ação exigida do módulo.</summary>
public sealed record QuickActionDefinition(string Key, string Label, string Description, string Route, string ModuleName, string Icon,
    PermissionAction RequiredAction);

/// <summary>
/// Tela Início (HomeService do Node): boas-vindas (usuário, BU, perfil, tipo de conta, BUs e modo de acesso), ações rápidas
/// permitidas ao perfil, pendências (contagens por permissão e escopo por projeto), projetos autorizados e favoritos.
/// </summary>
public sealed class HomeService(
    IHomeRepository repository,
    IFavoriteRepository favorites,
    IAccessRepository access,
    ICurrentOperationalScope currentScope,
    IClock clock)
{
    public const string Carregado = "Dados da tela Início carregados.";
    public const string Erro = "Erro ao carregar dados da Home.";

    /// <summary>Rotas do front (HOME_ROUTES).</summary>
    public const string AprovacaoUsuarios = "/aprovacoes/usuarios";
    public const string BaseInstaladaGeral = "/base-instalada/geral";
    public const string Ativos = "/ativos";
    public const string Contratos = "/contratos";

    /// <summary>QUICK_ACTIONS_CATALOG do Node (só ações de tarefa, com destino direto).</summary>
    public static readonly IReadOnlyList<QuickActionDefinition> QuickActionsCatalog =
    [
        new("novo_ciclo", "Novo ciclo", "Registrar a instalação de um equipamento", $"{BaseInstaladaGeral}?action=new", "base_instalada", "plus-circle", PermissionAction.Create),
        new("novo_ativo", "Novo ativo", "Cadastrar um equipamento", "/ativos?action=new", "ativos", "hard-drive", PermissionAction.Create),
        new("novo_contrato", "Novo contrato", "Cadastrar um contrato ou aditivo", "/contratos?action=new", "contratos", "file-plus", PermissionAction.Create),
        new("novo_projeto", "Novo projeto", "Abrir um projeto de implantação", "/projetos?action=new", "projetos", "folder-plus", PermissionAction.Create),
        new("novo_cliente", "Novo cliente", "Cadastrar um cliente", "/clientes?action=new", "clientes", "user-plus", PermissionAction.Create),
        new("aprovar_usuarios", "Aprovar usuários", "Analisar solicitações de acesso", AprovacaoUsuarios, "aprovacao_usuarios", "user-check", PermissionAction.Read),
    ];

    /// <summary>GET /api/v1/home.</summary>
    public async Task<HomeDto> GetAsync(int userId, CancellationToken cancellationToken = default)
    {
        var scope = currentScope.Scope ?? throw new InvalidOperationException("Escopo operacional não definido: a rota precisa de [RequireActiveBusinessUnit].");
        var perms = scope.Permissions;
        var buId = scope.BusinessUnitId;

        var buCount = await repository.CountUserBusinessUnitsAsync(userId, cancellationToken);
        var pending = await CalculatePendingAsync(buId, scope, perms, cancellationToken);
        var authorized = await CalculateAuthorizedProjectsAsync(buId, scope, perms, cancellationToken);
        var favoritos = await FavoritesService.ListVisibleAsync(favorites, userId, perms, cancellationToken);

        var user = await access.FindUserAsync(userId, cancellationToken);
        var welcome = new HomeWelcomeDto(
            user?.Name ?? string.Empty,
            new HomeBusinessUnitDto(buId, await repository.FindBusinessUnitNameAsync(buId, cancellationToken) ?? string.Empty),
            await repository.FindRoleNameAsync(scope.RoleId, cancellationToken) ?? string.Empty,
            user?.AuthType == "ad" ? "AD / LDAP" : "Senha Local",
            buCount,
            scope.AccessMode,
            scope.IsProjectRestricted ? scope.AllowedProjectIds.Count : null);

        return new HomeDto(welcome, BuildQuickActions(perms), pending, authorized, favoritos);
    }

    /// <summary>Ações rápidas permitidas ao perfil (<c>buildQuickActions</c>).</summary>
    public static IReadOnlyList<QuickActionDto> BuildQuickActions(IReadOnlyList<EffectivePermissionDto> perms) =>
        QuickActionsCatalog
            .Where(a => Can(perms, a.ModuleName, a.RequiredAction))
            .Select(a => new QuickActionDto(a.Key, a.Label, a.Description, a.Route, a.ModuleName, a.Icon))
            .ToList();

    private static bool Can(IReadOnlyList<EffectivePermissionDto> perms, string module, PermissionAction action) =>
        perms.FirstOrDefault(p => p.ModuleName == module)?.Allows(action) == true;

    /// <summary>Visão geral da Base Instalada já filtrada (<c>?status=</c> e <c>?situacao=</c>).</summary>
    private static string BaseInstaladaFiltrada(string? status, string? situacao)
    {
        var query = string.Join("&", new[] { ("status", status), ("situacao", situacao) }
            .Where(p => !string.IsNullOrEmpty(p.Item2)).Select(p => $"{p.Item1}={Uri.EscapeDataString(p.Item2!)}"));
        return query.Length > 0 ? $"{BaseInstaladaGeral}?{query}" : BaseInstaladaGeral;
    }

    private static string Plural(int n, string singular, string plural) => n > 1 ? plural : singular;

    private async Task<IReadOnlyList<PendingItemDto>> CalculatePendingAsync(int buId, OperationalScope scope, IReadOnlyList<EffectivePermissionDto> perms,
        CancellationToken cancellationToken)
    {
        var canBaseInst = Can(perms, "base_instalada", PermissionAction.Read);
        var canAtivos = Can(perms, "ativos", PermissionAction.Read);
        var canContratos = Can(perms, "contratos", PermissionAction.Read);
        var canAprovacao = Can(perms, "aprovacao_usuarios", PermissionAction.Read);

        // applyProjectScope: restrito com projetos = whereIn(projeto_id) ou sem projeto (Node, 30/11); restrito sem projetos = nada;
        // global = tudo.
        IReadOnlyCollection<int>? projetos = scope.IsGlobalBuAccess ? null : scope.AllowedProjectIds;
        Task<int> Ciclos(string[] statuses, bool semMonitoramento = false) =>
            repository.CountCiclosAtivosAsync(buId, statuses, semMonitoramento, projetos, cancellationToken);

        var pendingUsers = canAprovacao ? await repository.CountPendingUsersAsync(cancellationToken) : 0;
        var devolucao = canBaseInst ? await Ciclos([CicloStatus.EmProcessoDevolucao]) : 0;
        var pendente = canBaseInst ? await Ciclos([CicloStatus.Pendente]) : 0;
        var implantacao = canBaseInst ? await Ciclos([CicloStatus.EmImplantacao]) : 0;
        var semMonitoramento = canBaseInst
            ? await Ciclos([CicloStatus.Pendente, CicloStatus.EmImplantacao, CicloStatus.Ativo, CicloStatus.EmProcessoDevolucao], semMonitoramento: true)
            : 0;
        var ativosSemCiclo = canAtivos && canBaseInst ? await repository.CountAtivosSemCicloAsync(buId, cancellationToken) : 0;
        var hoje = clock.Now.Date; // CURDATE() da sessão −03:00
        var contratosVencendo = canContratos ? await repository.CountContratosVencendoAsync(buId, hoje, hoje.AddDays(60), cancellationToken) : 0;

        var items = new List<PendingItemDto>();
        if (canAprovacao && pendingUsers > 0)
            items.Add(new("usuarios_pendentes", $"{pendingUsers} usuário{Plural(pendingUsers, "", "s")} aguardando aprovação", pendingUsers,
                "Solicitações aguardando análise administrativa", AprovacaoUsuarios, "warning"));
        if (canBaseInst && devolucao > 0)
            items.Add(new("ciclos_devolucao", $"{devolucao} ciclo{Plural(devolucao, "", "s")} em processo de devolução", devolucao,
                "Equipamentos aguardando conclusão da devolução", BaseInstaladaFiltrada(CicloStatus.EmProcessoDevolucao, CicloSituacao.Ativo), "danger"));
        if (canBaseInst && pendente > 0)
            items.Add(new("ciclos_pendentes", $"{pendente} ciclo{Plural(pendente, "", "s")} pendente{Plural(pendente, "", "s")}", pendente,
                "Ciclos criados mas ainda não em implantação", BaseInstaladaFiltrada(CicloStatus.Pendente, CicloSituacao.Ativo), "info"));
        if (canBaseInst && implantacao > 0)
            items.Add(new("ciclos_implantacao", $"{implantacao} ciclo{Plural(implantacao, "", "s")} em implantação", implantacao,
                "Equipamentos em processo de implantação", BaseInstaladaFiltrada(CicloStatus.EmImplantacao, CicloSituacao.Ativo), "info"));
        if (canBaseInst && semMonitoramento > 0)
            items.Add(new("ciclos_sem_monitoramento", $"{semMonitoramento} ciclo{Plural(semMonitoramento, "", "s")} sem monitoramento", semMonitoramento,
                "Equipamentos ativos sem monitoramento ativado", BaseInstaladaFiltrada(null, CicloSituacao.Ativo), "warning"));
        if (canAtivos && canBaseInst && ativosSemCiclo > 0)
            items.Add(new("ativos_sem_ciclo", $"{ativosSemCiclo} ativo{Plural(ativosSemCiclo, "", "s")} sem ciclo ativo", ativosSemCiclo,
                "Equipamentos cadastrados sem ciclo de base instalada ativo", Ativos, "info"));
        if (canContratos && contratosVencendo > 0)
            items.Add(new("contratos_vencendo",
                $"{contratosVencendo} contrato{Plural(contratosVencendo, "", "s")} próximo{Plural(contratosVencendo, "", "s")} do vencimento", contratosVencendo,
                "Contratos ativos com vencimento nos próximos 60 dias", Contratos, "warning"));
        return items;
    }

    private async Task<AuthorizedProjectsDto> CalculateAuthorizedProjectsAsync(int buId, OperationalScope scope, IReadOnlyList<EffectivePermissionDto> perms,
        CancellationToken cancellationToken)
    {
        if (scope.AccessMode == AccessModes.GlobalBu)
        {
            var items = Can(perms, "projetos", PermissionAction.Read)
                ? await repository.ListProjetosAsync(buId, onlyAtivos: true, ids: null, limit: 10, cancellationToken)
                : [];
            return new AuthorizedProjectsDto(AccessModes.GlobalBu, "Você possui acesso a todos os projetos da BU ativa.", items);
        }
        if (scope.AllowedProjectIds.Count == 0)
            return new AuthorizedProjectsDto(AccessModes.ProjectRestricted, "Nenhum projeto autorizado configurado para esta BU.", []);

        var restritos = await repository.ListProjetosAsync(buId, onlyAtivos: false, scope.AllowedProjectIds, limit: null, cancellationToken);
        var n = restritos.Count;
        var s = n != 1 ? "s" : string.Empty;
        return new AuthorizedProjectsDto(AccessModes.ProjectRestricted, $"{n} projeto{s} autorizado{s} para esta BU.", restritos);
    }
}
