// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Integracoes;

/// <summary>Mapeamento de <c>integration_imports</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class IntegrationImportConfig : EntityConfig<IntegrationImport>
{
    protected override void Map(EntityTypeBuilder<IntegrationImport> builder)
    {
        builder.ToTable("integration_imports");

        builder.HasKey(x => x.Id).HasName("PK_integration_imports");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.FlowType)
            .HasColumnName("flow_type")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.SourceSystem)
            .HasColumnName("source_system")
            .HasColumnType("nvarchar(200)")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(x => x.ExternalId)
            .HasColumnName("external_id")
            .HasColumnType("nvarchar(500)")
            .HasMaxLength(500)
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

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired()
            .HasDefaultValue("RECEBIDO")
            .ValueGeneratedNever();

        builder.Property(x => x.Description)
            .HasColumnName("description")
            .HasColumnType("nvarchar(1000)")
            .HasMaxLength(1000)
            .IsRequired(false);

        builder.Property(x => x.TotalItems)
            .HasColumnName("total_items")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(0)
            .ValueGeneratedNever();

        builder.Property(x => x.ProcessedItems)
            .HasColumnName("processed_items")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(0)
            .ValueGeneratedNever();

        builder.Property(x => x.FailedItems)
            .HasColumnName("failed_items")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(0)
            .ValueGeneratedNever();

        builder.Property(x => x.RequestedBy)
            .HasColumnName("requested_by")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.ReceivedAt)
            .HasColumnName("received_at")
            .HasColumnType("datetime2(0)")
            .IsRequired(false);

        builder.Property(x => x.ProcessedAt)
            .HasColumnName("processed_at")
            .HasColumnType("datetime2(0)")
            .IsRequired(false);

        builder.Property(x => x.RawPayloadJson)
            .HasColumnName("raw_payload_json")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.ResultJson)
            .HasColumnName("result_json")
            .HasColumnType("nvarchar(max)")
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

        builder.Property(x => x.DeletedAt)
            .HasColumnName("deleted_at")
            .HasColumnType("datetime2(0)")
            .IsRequired(false);

        builder.HasIndex(["BusinessUnitId"], "idx_imports_bu");

        builder.HasIndex(["BusinessUnitId", "CreatedAt"], "idx_imports_bu_created_at");

        builder.HasIndex(["BusinessUnitId", "FlowType", "Status"], "idx_imports_bu_flow_status");

        builder.HasIndex(["BusinessUnitId", "RequestedBy"], "idx_imports_bu_requested_by");

        builder.HasIndex(["BusinessUnitId", "Status"], "idx_imports_bu_status");

        builder.HasIndex(["IdempotencyKey"], "idx_imports_idempotency");

        builder.HasIndex(["SourceSystem", "ExternalId"], "idx_imports_source_external");
    }
}
