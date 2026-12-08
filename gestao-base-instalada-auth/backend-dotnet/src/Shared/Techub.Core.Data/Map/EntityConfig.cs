using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Techub.Core.Data.Map;

/// <summary>
/// Base de todo mapeamento (padrão TecnoPricing.Data/techub-oe): uma classe por entidade, em <c>Map/</c>, aplicada pelo
/// <see cref="TechubDbContext"/>. Cada mapeamento declara tabela, colunas (nome, tipo, tamanho, nulo, default), chaves,
/// índices e FKs explicitamente — os nomes vêm do banco existente, não de convenção.
/// </summary>
public abstract class EntityConfig<TEntity> : IEntityTypeConfiguration<TEntity> where TEntity : class
{
    public void Configure(EntityTypeBuilder<TEntity> builder) => Map(builder);

    protected abstract void Map(EntityTypeBuilder<TEntity> builder);
}
