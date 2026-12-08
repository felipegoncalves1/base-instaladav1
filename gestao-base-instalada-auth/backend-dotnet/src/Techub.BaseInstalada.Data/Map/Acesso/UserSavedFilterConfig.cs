// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Acesso;

/// <summary>Mapeamento de <c>user_saved_filters</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class UserSavedFilterConfig : EntityConfig<UserSavedFilter>
{
    protected override void Map(EntityTypeBuilder<UserSavedFilter> builder)
    {
        builder.ToTable("user_saved_filters");

        builder.HasKey(x => x.Id).HasName("PK_user_saved_filters");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.UserId)
            .HasColumnName("user_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.ScreenKey)
            .HasColumnName("screen_key")
            .HasColumnType("nvarchar(60)")
            .HasMaxLength(60)
            .IsRequired();

        builder.Property(x => x.Name)
            .HasColumnName("name")
            .HasColumnType("nvarchar(60)")
            .HasMaxLength(60)
            .IsRequired();

        builder.Property(x => x.NameKey)
            .HasColumnName("name_key")
            .HasColumnType("nvarchar(60)")
            .HasMaxLength(60)
            .IsRequired();

        builder.Property(x => x.Query)
            .HasColumnName("query")
            .HasColumnType("nvarchar(max)")
            .IsRequired();

        builder.Property(x => x.IsDefault)
            .HasColumnName("is_default")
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

        builder.HasIndex(["UserId", "ScreenKey"], "idx_saved_filters_user_screen");

        builder.HasIndex(["UserId", "ScreenKey", "NameKey"], "uq_saved_filters_user_screen_name")
            .IsUnique()
            .HasFilter(null);

        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.UserId)
            .HasConstraintName("user_saved_filters_user_id_foreign")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
