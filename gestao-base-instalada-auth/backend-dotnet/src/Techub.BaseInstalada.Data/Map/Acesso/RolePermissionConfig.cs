// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Acesso;

/// <summary>Mapeamento de <c>role_permissions</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class RolePermissionConfig : EntityConfig<RolePermission>
{
    protected override void Map(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("role_permissions");

        builder.HasKey(x => x.Id).HasName("PK_role_permissions");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.RoleId)
            .HasColumnName("role_id")
            .HasColumnType("bigint")
            .IsRequired();

        builder.Property(x => x.PermissionId)
            .HasColumnName("permission_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.CanCreate)
            .HasColumnName("can_create")
            .HasColumnType("bit")
            .IsRequired()
            .HasDefaultValue(false)
            .ValueGeneratedNever();

        builder.Property(x => x.CanRead)
            .HasColumnName("can_read")
            .HasColumnType("bit")
            .IsRequired()
            .HasDefaultValue(false)
            .ValueGeneratedNever();

        builder.Property(x => x.CanUpdate)
            .HasColumnName("can_update")
            .HasColumnType("bit")
            .IsRequired()
            .HasDefaultValue(false)
            .ValueGeneratedNever();

        builder.Property(x => x.CanDelete)
            .HasColumnName("can_delete")
            .HasColumnType("bit")
            .IsRequired()
            .HasDefaultValue(false)
            .ValueGeneratedNever();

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

        builder.Property<short?>("active_unique_key")
            .HasColumnName("active_unique_key")
            .HasColumnType("smallint")
            .HasComputedColumnSql("CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END", stored: true);

        builder.HasIndex(["PermissionId"], "role_permissions_permission_id_foreign");

        builder.HasIndex(["RoleId", "PermissionId"], "ux_role_permissions_role_permission_active")
            .IsUnique()
            .HasFilter("[deleted_at] IS NULL");

        builder.HasOne<Permission>().WithMany()
            .HasForeignKey(x => x.PermissionId)
            .HasConstraintName("role_permissions_permission_id_foreign")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Role>().WithMany()
            .HasForeignKey(x => x.RoleId)
            .HasConstraintName("role_permissions_role_id_foreign")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
