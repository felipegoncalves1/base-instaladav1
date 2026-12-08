// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Acesso;

/// <summary>Mapeamento de <c>user_favorites</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class UserFavoriteConfig : EntityConfig<UserFavorite>
{
    protected override void Map(EntityTypeBuilder<UserFavorite> builder)
    {
        builder.ToTable("user_favorites", t =>
        {
            t.HasCheckConstraint("CK_user_favorites_type", "[type] IN (N'MENU', N'ACTION', N'FILTER')");
        });

        builder.HasKey(x => x.Id).HasName("PK_user_favorites");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.UserId)
            .HasColumnName("user_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.Type)
            .HasColumnName("type")
            .HasColumnType("nvarchar(6)")
            .HasMaxLength(6)
            .IsRequired()
            .HasDefaultValue("MENU")
            .ValueGeneratedNever();

        builder.Property(x => x.Key)
            .HasColumnName("key")
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.Label)
            .HasColumnName("label")
            .HasColumnType("nvarchar(200)")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(x => x.Route)
            .HasColumnName("route")
            .HasColumnType("nvarchar(500)")
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(x => x.Icon)
            .HasColumnName("icon")
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100)
            .IsRequired(false);

        builder.Property(x => x.ModuleName)
            .HasColumnName("module_name")
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100)
            .IsRequired(false);

        builder.Property(x => x.SortOrder)
            .HasColumnName("sort_order")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(0)
            .ValueGeneratedNever();

        builder.Property(x => x.IsActive)
            .HasColumnName("is_active")
            .HasColumnType("bit")
            .IsRequired()
            .HasDefaultValue(true)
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

        builder.Property<short?>("active_fav_key")
            .HasColumnName("active_fav_key")
            .HasColumnType("smallint")
            .HasComputedColumnSql("CASE WHEN [deleted_at] IS NULL AND [is_active] = 1 THEN CAST(1 AS smallint) ELSE NULL END", stored: false);

        builder.HasIndex(["UserId", "Type", "Key"], "idx_user_favorites_lookup");

        builder.HasIndex(["UserId"], "idx_user_favorites_user");

        builder.HasIndex(["UserId", "Type", "Key"], "ux_user_favorites_active")
            .IsUnique()
            .HasFilter("[deleted_at] IS NULL AND [is_active] = 1");

        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.UserId)
            .HasConstraintName("user_favorites_user_id_foreign")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
