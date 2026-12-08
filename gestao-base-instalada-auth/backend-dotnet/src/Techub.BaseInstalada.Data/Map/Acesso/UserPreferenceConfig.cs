// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Acesso;

/// <summary>Mapeamento de <c>user_preferences</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class UserPreferenceConfig : EntityConfig<UserPreference>
{
    protected override void Map(EntityTypeBuilder<UserPreference> builder)
    {
        builder.ToTable("user_preferences", t =>
        {
            t.HasCheckConstraint("CK_user_preferences_menu_layout", "[menu_layout] IN (N'side', N'top')");
            t.HasCheckConstraint("CK_user_preferences_theme", "[theme] IN (N'light', N'dark', N'system')");
        });

        builder.HasKey(x => x.UserId).HasName("PK_user_preferences");

        builder.Property(x => x.UserId)
            .HasColumnName("user_id")
            .HasColumnType("int")
            .IsRequired()
            .ValueGeneratedNever();

        builder.Property(x => x.MenuLayout)
            .HasColumnName("menu_layout")
            .HasColumnType("nvarchar(4)")
            .HasMaxLength(4)
            .IsRequired()
            .HasDefaultValue("side")
            .ValueGeneratedNever();

        builder.Property(x => x.Theme)
            .HasColumnName("theme")
            .HasColumnType("nvarchar(6)")
            .HasMaxLength(6)
            .IsRequired()
            .HasDefaultValue("light")
            .ValueGeneratedNever();

        builder.Property(x => x.MenuColor)
            .HasColumnName("menu_color")
            .HasColumnType("nvarchar(20)")
            .HasMaxLength(20)
            .IsRequired()
            .HasDefaultValue("verde")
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

        builder.HasOne<User>().WithOne()
            .HasForeignKey<UserPreference>(x => x.UserId)
            .HasConstraintName("user_preferences_user_id_foreign")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
