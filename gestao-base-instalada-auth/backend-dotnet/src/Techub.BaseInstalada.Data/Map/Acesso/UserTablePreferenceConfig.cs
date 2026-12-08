// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Acesso;

/// <summary>Mapeamento de <c>user_table_preferences</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class UserTablePreferenceConfig : EntityConfig<UserTablePreference>
{
    protected override void Map(EntityTypeBuilder<UserTablePreference> builder)
    {
        builder.ToTable("user_table_preferences", t =>
        {
            t.HasCheckConstraint("CK_user_table_preferences_density", "[density] IN (N'comfortable', N'compact')");
        });

        builder.HasKey("UserId", "TableKey").HasName("PK_user_table_preferences");

        builder.Property(x => x.UserId)
            .HasColumnName("user_id")
            .HasColumnType("int")
            .IsRequired()
            .ValueGeneratedNever();

        builder.Property(x => x.TableKey)
            .HasColumnName("table_key")
            .HasColumnType("nvarchar(60)")
            .HasMaxLength(60)
            .IsRequired()
            .ValueGeneratedNever();

        builder.Property(x => x.HiddenColumns)
            .HasColumnName("hidden_columns")
            .HasColumnType("nvarchar(max)")
            .IsRequired();

        builder.Property(x => x.Density)
            .HasColumnName("density")
            .HasColumnType("nvarchar(11)")
            .HasMaxLength(11)
            .IsRequired()
            .HasDefaultValue("comfortable")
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

        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.UserId)
            .HasConstraintName("user_table_preferences_user_id_foreign")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
