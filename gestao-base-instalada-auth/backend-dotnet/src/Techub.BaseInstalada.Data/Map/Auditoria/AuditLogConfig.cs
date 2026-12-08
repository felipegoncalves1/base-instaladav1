// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Auditoria;

/// <summary>Mapeamento de <c>audit_logs</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class AuditLogConfig : EntityConfig<AuditLog>
{
    protected override void Map(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs", t =>
        {
            t.HasCheckConstraint("CK_audit_logs_result", "[result] IN (N'SUCCESS', N'ERROR')");
            t.HasCheckConstraint("CK_audit_logs_old_values_json", "ISJSON([old_values]) = 1");
            t.HasCheckConstraint("CK_audit_logs_new_values_json", "ISJSON([new_values]) = 1");
        });

        builder.HasKey(x => x.Id).HasName("PK_audit_logs");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.ActorUserId)
            .HasColumnName("actor_user_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.TargetUserId)
            .HasColumnName("target_user_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.Action)
            .HasColumnName("action")
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.Entity)
            .HasColumnName("entity")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.RecordId)
            .HasColumnName("record_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.Result)
            .HasColumnName("result")
            .HasColumnType("nvarchar(7)")
            .HasMaxLength(7)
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

        builder.Property(x => x.RequestId)
            .HasColumnName("request_id")
            .HasColumnType("nvarchar(200)")
            .HasMaxLength(200)
            .IsRequired(false);

        builder.Property(x => x.CorrelationId)
            .HasColumnName("correlation_id")
            .HasColumnType("nvarchar(200)")
            .HasMaxLength(200)
            .IsRequired(false);

        builder.Property(x => x.OldValues)
            .HasColumnName("old_values")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.NewValues)
            .HasColumnName("new_values")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("datetime2(0)")
            .IsRequired(false)
            .HasDefaultValueSql("SYSDATETIME()");

        builder.HasIndex(["ActorUserId"], "idx_audit_logs_actor");

        builder.HasIndex(["BusinessUnitId"], "idx_audit_logs_bu");

        builder.HasIndex(["BusinessUnitId", "Action"], "idx_audit_logs_bu_action");

        builder.HasIndex(["BusinessUnitId", "CorrelationId"], "idx_audit_logs_bu_correlation");

        builder.HasIndex(["BusinessUnitId", "CreatedAt"], "idx_audit_logs_bu_created_at");

        builder.HasIndex(["BusinessUnitId", "Entity"], "idx_audit_logs_bu_entity");

        builder.HasIndex(["BusinessUnitId", "Entity", "RecordId"], "idx_audit_logs_bu_entity_record");

        builder.HasIndex(["BusinessUnitId", "ActorUserId"], "idx_audit_logs_bu_user");

        builder.HasIndex(["CreatedAt"], "idx_audit_logs_created_at");

        builder.HasIndex(["Entity", "RecordId"], "idx_audit_logs_entity_record");

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("audit_logs_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.SetNull);
    }
}
