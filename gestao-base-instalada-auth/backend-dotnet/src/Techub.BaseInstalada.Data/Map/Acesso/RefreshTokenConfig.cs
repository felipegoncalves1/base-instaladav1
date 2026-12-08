// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Acesso;

/// <summary>Mapeamento de <c>refresh_tokens</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class RefreshTokenConfig : EntityConfig<RefreshToken>
{
    protected override void Map(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens");

        builder.HasKey(x => x.Id).HasName("PK_refresh_tokens");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.UserId)
            .HasColumnName("user_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.TokenHash)
            .HasColumnName("token_hash")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(x => x.ExpiresAt)
            .HasColumnName("expires_at")
            .HasColumnType("datetime2(0)")
            .IsRequired();

        builder.Property(x => x.IpAddress)
            .HasColumnName("ip_address")
            .HasColumnType("nvarchar(45)")
            .HasMaxLength(45)
            .IsRequired(false);

        builder.Property(x => x.UserAgent)
            .HasColumnName("user_agent")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired(false);

        builder.Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("datetime2(0)")
            .IsRequired(false)
            .HasDefaultValueSql("SYSDATETIME()");

        // Bloco B04 (CTX-02): a sessão do servidor a que o token pertence.
        builder.Property(x => x.SessionId)
            .HasColumnName("session_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.HasIndex(["TokenHash"], "refresh_tokens_token_hash_unique")
            .IsUnique()
            .HasFilter(null);

        builder.HasIndex(["UserId"], "refresh_tokens_user_id_foreign");

        builder.HasIndex(["SessionId"], "refresh_tokens_session_id_foreign");

        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.UserId)
            .HasConstraintName("refresh_tokens_user_id_foreign")
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<UserSession>().WithMany()
            .HasForeignKey(x => x.SessionId)
            .HasConstraintName("refresh_tokens_session_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
