using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Techub.BaseInstalada.Api.Security;
using Techub.Core.Api.Controllers;
using Techub.Core.Application.Abstractions;
using Techub.Core.Domain.Entities;

namespace Techub.BaseInstalada.ArchitectureTests;

/// <summary>
/// Regras dos testes de isolamento (CTX-06): funções puras sobre os tipos e o código, para que o mesmo teste reprove o build com o código real e
/// prove, com dado preparado no teste, que reprovaria (e que a réplica do catálogo é reconhecida).
/// </summary>
public static partial class IsolamentoRegras
{
    /// <summary>
    /// Entidades com <c>business_unit_id</c> sem o filtro da empresa (<see cref="IBusinessUnitScoped"/> = filtro global e conferência na gravação),
    /// fora das exceções conhecidas.
    /// </summary>
    public static IReadOnlyList<string> EntidadesSemFiltro(IEnumerable<Type> entidadesComEmpresa, IReadOnlyDictionary<Type, string> excecoes) =>
        entidadesComEmpresa.Where(t => !typeof(IBusinessUnitScoped).IsAssignableFrom(t) && !excecoes.ContainsKey(t)).Select(t => t.Name).ToList();

    /// <summary>
    /// Ações com parâmetro de rota de identificador (<c>id</c> ou terminado em <c>Id</c>) sem a verificação de acesso entre empresas: nem
    /// <see cref="IsolamentoEmpresaAttribute"/> para aquele parâmetro, nem <see cref="SemIsolamentoEmpresaAttribute"/> (com o motivo).
    /// </summary>
    public static IReadOnlyList<string> RotasSemVerificacao(IEnumerable<Type> controllers)
    {
        var problemas = new List<string>();
        foreach (var controller in controllers)
        {
            var classRoute = controller.GetCustomAttribute<RouteAttribute>()?.Template ?? string.Empty;
            foreach (var action in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                var templates = action.GetCustomAttributes<HttpMethodAttribute>().Select(h => h.Template ?? string.Empty).ToList();
                if (templates.Count == 0) continue;
                var parametros = templates.SelectMany(t => Parametros(classRoute + "/" + t)).Where(EhIdentificador).Distinct(StringComparer.OrdinalIgnoreCase);
                var isento = action.GetCustomAttribute<SemIsolamentoEmpresaAttribute>() ?? controller.GetCustomAttribute<SemIsolamentoEmpresaAttribute>();
                if (isento is not null)
                {
                    if (string.IsNullOrWhiteSpace(isento.Motivo)) problemas.Add($"{controller.Name}.{action.Name}: isenção sem motivo");
                    continue;
                }
                var cobertos = action.GetCustomAttributes<IsolamentoEmpresaAttribute>().Concat(controller.GetCustomAttributes<IsolamentoEmpresaAttribute>())
                    .ToList();
                foreach (var parametro in parametros)
                {
                    var atributo = cobertos.FirstOrDefault(a => string.Equals(a.RouteParameter, parametro, StringComparison.OrdinalIgnoreCase));
                    if (atributo is null) problemas.Add($"{controller.Name}.{action.Name}: {{{parametro}}} sem a verificação de isolamento");
                    else if (atributo.Entity.GetProperty("BusinessUnitId") is null)
                        problemas.Add($"{controller.Name}.{action.Name}: {atributo.Entity.Name} não pertence a empresa");
                }
            }
        }
        return problemas;
    }

    /// <summary>
    /// Leituras do catálogo de equipamentos sem o filtro da empresa como fonte da consulta (<c>from x in context.Fabricantes.IgnoreQueryFilters()</c>
    /// ou <c>context.Fabricantes.IgnoreQueryFilters(...)</c> fora de um <c>join</c>), fora das classes da réplica do catálogo
    /// (<c>[ReplicaDoCatalogo]</c>) e das exceções conhecidas. O <c>join</c> pela chave estrangeira de um registro já filtrado pela empresa ativa e o
    /// <c>IgnoreQueryFilters(SoftDelete)</c> (que mantém o filtro da empresa) não contam.
    /// </summary>
    public static IReadOnlyList<string> LeiturasDoCatalogoForaDaReplica(string arquivo, string conteudo, IReadOnlySet<string> excecoes)
    {
        if (conteudo.Contains("[ReplicaDoCatalogo", StringComparison.Ordinal) || excecoes.Contains(Path.GetFileName(arquivo))) return [];
        var problemas = new List<string>();
        var linhas = conteudo.Split('\n');
        for (var i = 0; i < linhas.Length; i++)
        {
            foreach (Match m in LeituraDoCatalogo().Matches(linhas[i]))
            {
                var argumentos = m.Groups["args"].Value;
                var mantemEmpresa = argumentos.Length > 0 && !argumentos.Contains("BusinessUnit", StringComparison.Ordinal)
                                    && !argumentos.Contains("[]", StringComparison.Ordinal);
                var ehJoin = Regex.IsMatch(linhas[i][..m.Index], @"\bjoin\s+\w+\s+in\s*$");
                if (!mantemEmpresa && !ehJoin) problemas.Add($"{Path.GetFileName(arquivo)}:{i + 1}: {m.Value.Trim()}");
            }
        }
        return problemas;
    }

    private static bool EhIdentificador(string parametro) =>
        parametro.Equals("id", StringComparison.OrdinalIgnoreCase) || parametro.EndsWith("Id", StringComparison.Ordinal);

    private static IEnumerable<string> Parametros(string template) =>
        RouteParameter().Matches(template).Select(m => m.Groups["nome"].Value);

    [GeneratedRegex(@"\{\*{0,2}(?<nome>[A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex RouteParameter();

    [GeneratedRegex(@"(?:context|db)\.(?:Fabricantes|Tecnologias|TiposAtivo|ModelosAtivo|Set<(?:Fabricante|Tecnologia|TipoAtivo|ModeloAtivo)>\(\))\s*\.IgnoreQueryFilters\((?<args>[^)]*)\)")]
    private static partial Regex LeituraDoCatalogo();
}

/// <summary>
/// CTX-06 — testes de isolamento que reprovam o build: entidade por empresa sem o filtro, rota por identificador fora da verificação de acesso entre
/// empresas e leitura do catálogo de outra empresa fora da réplica (CAT-03/CAT-04).
/// </summary>
public sealed class IsolamentoEmpresaTests
{
    /// <summary>Entidades com <c>business_unit_id</c> que não são registros "da empresa" filtrados pela sessão, com o motivo.</summary>
    private static readonly Dictionary<Type, string> ExcecoesDeEntidade = new()
    {
        [typeof(Domain.Acesso.UserBusinessUnit)] = "vínculo do usuário com a empresa: mantido pela manutenção de usuários (CTX-02: só a empresa ativa para quem não é administrador global)",
        [typeof(Domain.Acesso.UserProjectAccess)] = "abrangência do vínculo: idem",
        [typeof(Domain.Acesso.UserSession)] = "a sessão do servidor é quem diz a empresa da requisição (lida antes de existir a empresa ativa)",
        [typeof(Domain.Auditoria.AuditLog)] = "trilha: a empresa é o contexto do registro; a consulta da trilha é administrativa",
        [typeof(Domain.Eventos.DomainEvent)] = "eventos: a consulta filtra pela empresa da sessão (DomainEventQueryService); o despachante é processo de sistema",
        [typeof(Domain.Integracoes.IntegrationLog)] = "log da integração: lido pelo escopo da importação da empresa",
    };

    /// <summary>Leituras do catálogo como fonte da consulta, sem o filtro da empresa, já conferidas (o id vem de registro da empresa ativa).</summary>
    private static readonly HashSet<string> ExcecoesDoCatalogo =
    [
        "EntitySnapshotService.cs", // retrato do evento/da trilha pelo id já conferido na empresa ativa pelo caso de uso (sem filtros, como o Node)
        // Estado operacional do ciclo (bloco B10, ABI-14): os cadastros citados pelo ciclo já conferido na empresa ativa (como os retratos dos eventos).
        "CicloEstadoRepository.cs",
        // Conversão do catálogo (CAT-05): processo de sistema acionado só pelo administrador global, com as mesmas regras da migração B05 — o
        // relatório e a execução são de todas as empresas, como a própria migração (não é leitura do catálogo de outra empresa por um usuário).
        "CatalogoConversaoRepository.cs",
    ];

    private static IReadOnlyList<Type> EntidadesComEmpresa()
    {
        var options = new DbContextOptionsBuilder<Data.BaseInstaladaDbContext>().UseSqlServer("Server=nao-usado;Database=nao-usado").Options;
        var businessUnit = new BusinessUnitContext();
        businessUnit.RunAsSystemProcess();
        using var context = new Data.BaseInstaladaDbContext(options, businessUnit);
        return context.Model.GetEntityTypes()
            .Where(e => e.GetProperties().Any(p => p.GetColumnName() == "business_unit_id"))
            .Select(e => e.ClrType)
            .ToList();
    }

    private static string RaizDaSolucao()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Techub.BaseInstalada.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Raiz da solução não encontrada.");
    }

    [Fact]
    public void Toda_entidade_com_empresa_tem_o_filtro_da_empresa_ou_esta_nas_excecoes()
    {
        var entidades = EntidadesComEmpresa();
        Assert.Contains(typeof(Domain.Clientes.Cliente), entidades);
        var problemas = IsolamentoRegras.EntidadesSemFiltro(entidades, ExcecoesDeEntidade);
        Assert.True(problemas.Count == 0, "Entidade por empresa sem o filtro: " + string.Join(", ", problemas));
        // Toda exceção ainda existe no modelo (exceção órfã esconderia um erro de digitação).
        Assert.All(ExcecoesDeEntidade.Keys, t => Assert.Contains(t, entidades));
    }

    [Fact]
    public void Entidade_nova_sem_o_filtro_da_empresa_reprovaria_o_build()
    {
        // Dado preparado no teste: uma entidade com business_unit_id que não declara IBusinessUnitScoped.
        var problemas = IsolamentoRegras.EntidadesSemFiltro([typeof(EntidadeSemFiltro), typeof(Domain.Clientes.Cliente)], ExcecoesDeEntidade);
        Assert.Equal([nameof(EntidadeSemFiltro)], problemas);
    }

    [Fact]
    public void Toda_rota_por_identificador_esta_na_verificacao_de_acesso_entre_empresas()
    {
        var controllers = typeof(Program).Assembly.GetTypes().Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract).ToList();
        var problemas = IsolamentoRegras.RotasSemVerificacao(controllers);
        Assert.True(problemas.Count == 0, string.Join("; ", problemas));
    }

    [Fact]
    public void Rota_por_identificador_sem_a_verificacao_reprovaria_o_build()
    {
        var problemas = IsolamentoRegras.RotasSemVerificacao([typeof(ControllerSemVerificacao)]);
        Assert.Equal(["ControllerSemVerificacao.Detalhe: {id} sem a verificação de isolamento"], problemas);
    }

    [Fact]
    public void Leitura_do_catalogo_de_outra_empresa_so_na_replica()
    {
        var raiz = RaizDaSolucao();
        var problemas = new List<string>();
        foreach (var pasta in new[] { "src/Techub.BaseInstalada.Data", "src/Techub.BaseInstalada.Application" })
        {
            foreach (var arquivo in Directory.EnumerateFiles(Path.Combine(raiz, pasta), "*.cs", SearchOption.AllDirectories)
                         .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                     && !f.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
                problemas.AddRange(IsolamentoRegras.LeiturasDoCatalogoForaDaReplica(arquivo, File.ReadAllText(arquivo), ExcecoesDoCatalogo));
        }
        Assert.True(problemas.Count == 0, "Leitura do catálogo de outra empresa fora da réplica: " + string.Join("; ", problemas));
    }

    [Fact]
    public void A_replica_do_catalogo_e_marcada_e_e_a_unica_a_ler_o_catalogo_de_outra_empresa()
    {
        // Bloco B05 (CAT-03/CAT-04): o repositório e o serviço da réplica levam a marca, com o motivo.
        foreach (var tipo in new[] { typeof(Data.Repositories.CatalogoReplicaRepository), typeof(Application.Cadastros.CatalogoReplicaService) })
        {
            var marca = tipo.GetCustomAttributes(typeof(Application.Acesso.ReplicaDoCatalogoAttribute), false)
                .Cast<Application.Acesso.ReplicaDoCatalogoAttribute>().SingleOrDefault();
            Assert.NotNull(marca);
            Assert.False(string.IsNullOrWhiteSpace(marca.Motivo));
        }
        // Sem a marca, o mesmo arquivo da réplica reprovaria o build.
        var raiz = RaizDaSolucao();
        var replica = File.ReadAllText(Path.Combine(raiz, "src/Techub.BaseInstalada.Data/Repositories/CatalogoReplicaRepository.cs"))
            .Replace("[ReplicaDoCatalogo", "[OutraMarca", StringComparison.Ordinal);
        Assert.NotEmpty(IsolamentoRegras.LeiturasDoCatalogoForaDaReplica("CatalogoReplicaRepository.cs", replica, ExcecoesDoCatalogo));
    }

    [Fact]
    public void Leitura_do_catalogo_fora_da_replica_reprovaria_o_build_e_a_da_replica_nao()
    {
        // Dado preparado no teste: a mesma leitura em classe comum e em classe da réplica.
        const string leitura = """
            public sealed class X(BaseInstaladaDbContext context)
            {
                public Task<List<int>> Ler(int destino) => context.Fabricantes.IgnoreQueryFilters().Where(f => f.BusinessUnitId == destino).Select(f => f.Id).ToListAsync();
                public Task<List<int>> Junta() => (from a in context.Ativos join f in context.Fabricantes.IgnoreQueryFilters() on a.FabricanteId equals f.Id select f.Id).ToListAsync();
                public Task<List<int>> SoExcluidos() => context.ModelosAtivo.IgnoreQueryFilters(SoftDelete).Select(m => m.Id).ToListAsync();
            }
            """;
        var comum = IsolamentoRegras.LeiturasDoCatalogoForaDaReplica("Comum.cs", leitura, ExcecoesDoCatalogo);
        Assert.Single(comum); // só a leitura como fonte; o join pela FK e o IgnoreQueryFilters(SoftDelete) mantêm a empresa
        Assert.StartsWith("Comum.cs:3:", comum[0]);

        var replica = "[ReplicaDoCatalogo(\"CAT-03: lista dos destinos e prévia\")]\n" + leitura;
        Assert.Empty(IsolamentoRegras.LeiturasDoCatalogoForaDaReplica("ReplicaCatalogoRepository.cs", replica, ExcecoesDoCatalogo));
    }

    /// <summary>Entidade de mentira com <c>business_unit_id</c> e sem o filtro (dado preparado no teste).</summary>
    private sealed class EntidadeSemFiltro : Entity<int>
    {
        public int BusinessUnitId { get; set; }
    }

    /// <summary>Controller de mentira com rota por identificador e sem a verificação (dado preparado no teste).</summary>
    [Route("api/v1/teste")]
    private sealed class ControllerSemVerificacao : ApiControllerBase
    {
        [HttpGet("{id}")]
        public IActionResult Detalhe(int id) => Ok(id);
    }
}
