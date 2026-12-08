// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Acesso;

/// <summary>Mapeamento de <c>permissions</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class PermissionConfig : EntityConfig<Permission>
{
    protected override void Map(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("permissions");

        builder.HasKey(x => x.Id).HasName("PK_permissions");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.ModuleName)
            .HasColumnName("module_name")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasColumnName("description")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired(false);

        builder.Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("datetime2(0)")
            .IsRequired()
            .HasDefaultValueSql("SYSDATETIME()");

        builder.Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("datetime2(0)")
            .IsRequired()
            .HasDefaultValueSql("SYSDATETIME()");

        builder.Property(x => x.DeletedAt)
            .HasColumnName("deleted_at")
            .HasColumnType("datetime2(0)")
            .IsRequired(false);

        builder.HasIndex(["ModuleName"], "permissions_module_name_unique")
            .IsUnique()
            .HasFilter(null);
    }
}
