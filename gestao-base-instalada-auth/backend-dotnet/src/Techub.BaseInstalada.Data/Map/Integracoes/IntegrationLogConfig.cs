// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Integracoes;

/// <summary>Mapeamento de <c>integration_logs</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class IntegrationLogConfig : EntityConfig<IntegrationLog>
{
    protected override void Map(EntityTypeBuilder<IntegrationLog> builder)
    {
        builder.ToTable("integration_logs");

        builder.HasKey(x => x.Id).HasName("PK_integration_logs");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.FlowType)
            .HasColumnName("flow_type")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.SourceSystem)
            .HasColumnName("source_system")
            .HasColumnType("nvarchar(200)")
            .HasMaxLength(200)
            .IsRequired(false);

        builder.Property(x => x.Endpoint)
            .HasColumnName("endpoint")
            .HasColumnType("nvarchar(500)")
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(x => x.Method)
            .HasColumnName("method")
            .HasColumnType("nvarchar(10)")
            .HasMaxLength(10)
            .IsRequired();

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

        builder.Property(x => x.IdempotencyKey)
            .HasColumnName("idempotency_key")
            .HasColumnType("nvarchar(500)")
            .HasMaxLength(500)
            .IsRequired(false);

        builder.Property(x => x.HttpStatus)
            .HasColumnName("http_status")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired()
            .HasDefaultValue("OK")
            .ValueGeneratedNever();

        builder.Property(x => x.RequestSummary)
            .HasColumnName("request_summary")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.ResponseSummary)
            .HasColumnName("response_summary")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.ErrorMessage)
            .HasColumnName("error_message")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.StartedAt)
            .HasColumnName("started_at")
            .HasColumnType("datetime2(0)")
            .IsRequired();

        builder.Property(x => x.FinishedAt)
            .HasColumnName("finished_at")
            .HasColumnType("datetime2(0)")
            .IsRequired(false);

        builder.Property(x => x.DurationMs)
            .HasColumnName("duration_ms")
            .HasColumnType("int")
            .IsRequired(false);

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

        builder.HasIndex(["BusinessUnitId"], "idx_intlog_bu");

        builder.HasIndex(["BusinessUnitId", "CorrelationId"], "idx_intlog_bu_correlation");

        builder.HasIndex(["BusinessUnitId", "CreatedAt"], "idx_intlog_bu_created_at");

        builder.HasIndex(["BusinessUnitId", "FlowType"], "idx_intlog_bu_flow");

        builder.HasIndex(["BusinessUnitId", "Status"], "idx_intlog_bu_status");

        builder.HasIndex(["StartedAt"], "idx_intlog_started");
    }
}
