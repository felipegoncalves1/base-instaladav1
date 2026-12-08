// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Acesso;

/// <summary>Mapeamento de <c>user_business_units</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class UserBusinessUnitConfig : EntityConfig<UserBusinessUnit>
{
    protected override void Map(EntityTypeBuilder<UserBusinessUnit> builder)
    {
        builder.ToTable("user_business_units");

        builder.HasKey(x => x.Id).HasName("PK_user_business_units");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.UserId)
            .HasColumnName("user_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.RoleId)
            .HasColumnName("role_id")
            .HasColumnType("bigint")
            .IsRequired();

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

        builder.HasIndex(["BusinessUnitId"], "user_business_units_business_unit_id_foreign");

        builder.HasIndex(["RoleId"], "user_business_units_role_id_foreign");

        builder.HasIndex(["UserId", "BusinessUnitId"], "ux_user_business_units_user_bu_active")
            .IsUnique()
            .HasFilter("[deleted_at] IS NULL");

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("user_business_units_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Role>().WithMany()
            .HasForeignKey(x => x.RoleId)
            .HasConstraintName("user_business_units_role_id_foreign")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.UserId)
            .HasConstraintName("user_business_units_user_id_foreign")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
