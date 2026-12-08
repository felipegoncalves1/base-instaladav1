// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Acesso;

/// <summary>Mapeamento de <c>approval_tokens</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class ApprovalTokenConfig : EntityConfig<ApprovalToken>
{
    protected override void Map(EntityTypeBuilder<ApprovalToken> builder)
    {
        builder.ToTable("approval_tokens");

        builder.HasKey(x => x.Id).HasName("PK_approval_tokens");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.RequestId)
            .HasColumnName("request_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.Token)
            .HasColumnName("token")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(x => x.ExpiresAt)
            .HasColumnName("expires_at")
            .HasColumnType("datetime2(0)")
            .IsRequired();

        builder.Property(x => x.UsedAt)
            .HasColumnName("used_at")
            .HasColumnType("datetime2(0)")
            .IsRequired(false);

        builder.HasIndex(["RequestId"], "approval_tokens_request_id_foreign");

        builder.HasIndex(["Token"], "approval_tokens_token_unique")
            .IsUnique()
            .HasFilter(null);

        builder.HasOne<ApprovalRequest>().WithMany()
            .HasForeignKey(x => x.RequestId)
            .HasConstraintName("approval_tokens_request_id_foreign")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
