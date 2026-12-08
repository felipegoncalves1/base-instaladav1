// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Acesso;

/// <summary>Mapeamento de <c>approval_requests</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class ApprovalRequestConfig : EntityConfig<ApprovalRequest>
{
    protected override void Map(EntityTypeBuilder<ApprovalRequest> builder)
    {
        builder.ToTable("approval_requests", t =>
        {
            t.HasCheckConstraint("CK_approval_requests_status", "[status] IN (N'PENDENTE', N'APROVADO', N'REJEITADO')");
        });

        builder.HasKey(x => x.Id).HasName("PK_approval_requests");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.UserId)
            .HasColumnName("user_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnType("nvarchar(9)")
            .HasMaxLength(9)
            .IsRequired()
            .HasDefaultValue("PENDENTE")
            .ValueGeneratedNever();

        builder.Property(x => x.RequestedAt)
            .HasColumnName("requested_at")
            .HasColumnType("datetime2(0)")
            .IsRequired(false)
            .HasDefaultValueSql("SYSDATETIME()");

        builder.Property(x => x.ActionedBy)
            .HasColumnName("actioned_by")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.ActionedAt)
            .HasColumnName("actioned_at")
            .HasColumnType("datetime2(0)")
            .IsRequired(false);

        builder.Property(x => x.RejectionReason)
            .HasColumnName("rejection_reason")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired(false);

        builder.HasIndex(["ActionedBy"], "approval_requests_actioned_by_foreign");

        builder.HasIndex(["UserId"], "approval_requests_user_id_foreign");

        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.ActionedBy)
            .HasConstraintName("approval_requests_actioned_by_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.UserId)
            .HasConstraintName("approval_requests_user_id_foreign")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
