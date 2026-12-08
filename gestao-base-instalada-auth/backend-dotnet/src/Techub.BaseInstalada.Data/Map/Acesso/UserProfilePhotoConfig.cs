// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Acesso;

/// <summary>Mapeamento de <c>user_profile_photos</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class UserProfilePhotoConfig : EntityConfig<UserProfilePhoto>
{
    protected override void Map(EntityTypeBuilder<UserProfilePhoto> builder)
    {
        builder.ToTable("user_profile_photos");

        builder.HasKey(x => x.UserId).HasName("PK_user_profile_photos");

        builder.Property(x => x.UserId)
            .HasColumnName("user_id")
            .HasColumnType("int")
            .IsRequired()
            .ValueGeneratedNever();

        builder.Property(x => x.MimeType)
            .HasColumnName("mime_type")
            .HasColumnType("nvarchar(30)")
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(x => x.Content)
            .HasColumnName("content")
            .HasColumnType("varbinary(max)")
            .IsRequired();

        builder.Property(x => x.SizeBytes)
            .HasColumnName("size_bytes")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.Version)
            .HasColumnName("version")
            .HasColumnType("nvarchar(40)")
            .HasMaxLength(40)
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

        builder.HasOne<User>().WithOne()
            .HasForeignKey<UserProfilePhoto>(x => x.UserId)
            .HasConstraintName("user_profile_photos_user_id_foreign")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
