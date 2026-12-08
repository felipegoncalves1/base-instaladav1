namespace Techub.Core.Domain.Entities;

/// <summary>Marcador de entidade persistida (qualquer tipo de chave).</summary>
public interface IEntity;

/// <summary>Entidade com chave simples <typeparamref name="TKey"/>.</summary>
public interface IEntity<out TKey> : IEntity where TKey : notnull
{
    TKey Id { get; }
}

/// <summary>
/// Base das entidades com chave simples. A chave numérica é gerada pelo banco (IDENTITY): é o padrão das aplicações vindas
/// do Node/MySQL, cujos dados são copiados com os mesmos ids. Igualdade por referência (padrão do EF Core).
/// </summary>
public abstract class Entity<TKey> : IEntity<TKey> where TKey : notnull
{
    public TKey Id { get; protected set; } = default!;

    /// <summary>Registro ainda não gravado (chave no valor padrão).</summary>
    public bool IsTransient => EqualityComparer<TKey>.Default.Equals(Id, default!);
}

/// <summary>
/// Datas de criação e de última alteração (colunas <c>created_at</c>/<c>updated_at</c>). Preenchidas pelo interceptor de
/// datas do Techub.Core.Data com o relógio da aplicação (<c>IClock</c>).
/// </summary>
public interface IAudited
{
    DateTime CreatedAt { get; set; }
    DateTime UpdatedAt { get; set; }
}

/// <summary>
/// Exclusão lógica (coluna <c>deleted_at</c>). Registros com data preenchida somem das consultas pelo filtro global
/// "SoftDelete" do Techub.Core.Data; para vê-los, use <c>IgnoreQueryFilters([TechubDbContext.SoftDeleteFilter])</c>
/// com justificativa.
/// </summary>
public interface ISoftDelete
{
    DateTime? DeletedAt { get; set; }
}

/// <summary>
/// Entidade que pertence a uma Business Unit (coluna <c>business_unit_id</c> obrigatória). Equivalente ao TenantEntity do
/// techub-oe: toda consulta é filtrada pela BU ativa da requisição (filtro global "BusinessUnit") e toda gravação é
/// conferida contra ela (interceptor de escopo do Techub.Core.Data).
/// </summary>
public interface IBusinessUnitScoped
{
    int BusinessUnitId { get; set; }
}

/// <summary>
/// Concorrência otimista (coluna <c>version</c>): a gravação só vale se a versão lida ainda for a atual, e soma 1. O
/// interceptor de versão do Techub.Core.Data incrementa; o EF usa a coluna como token de concorrência.
/// </summary>
public interface IVersioned
{
    int Version { get; set; }
}

public static class EntityExtensions
{
    public static bool IsDeleted(this ISoftDelete entity) => entity.DeletedAt.HasValue;

    /// <summary>Marca como excluído logicamente (mantém a primeira data, se já marcado).</summary>
    public static void MarkAsDeleted(this ISoftDelete entity, DateTime when) => entity.DeletedAt ??= when;
}
