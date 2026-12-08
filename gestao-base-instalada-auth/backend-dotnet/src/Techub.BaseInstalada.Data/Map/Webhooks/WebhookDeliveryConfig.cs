// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Webhooks;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Webhooks;

/// <summary>Mapeamento de <c>webhook_deliveries</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class WebhookDeliveryConfig : EntityConfig<WebhookDelivery>
{
    protected override void Map(EntityTypeBuilder<WebhookDelivery> builder)
    {
        builder.ToTable("webhook_deliveries");

        builder.HasKey(x => x.Id).HasName("PK_webhook_deliveries");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.SubscriptionId)
            .HasColumnName("subscription_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.DomainEventId)
            .HasColumnName("domain_event_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.EventId)
            .HasColumnName("event_id")
            .HasColumnType("nvarchar(36)")
            .HasMaxLength(36)
            .IsRequired();

        builder.Property(x => x.EventType)
            .HasColumnName("event_type")
            .HasColumnType("nvarchar(200)")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(x => x.PayloadJson)
            .HasColumnName("payload_json")
            .HasColumnType("nvarchar(max)")
            .IsRequired();

        builder.Property(x => x.PayloadSchemaVersion)
            .HasColumnName("payload_schema_version")
            .HasColumnType("nvarchar(10)")
            .HasMaxLength(10)
            .IsRequired()
            .HasDefaultValue("1.0")
            .ValueGeneratedNever();

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnType("nvarchar(30)")
            .HasMaxLength(30)
            .IsRequired()
            .HasDefaultValue("PENDING")
            .ValueGeneratedNever();

        builder.Property(x => x.AttemptsCount)
            .HasColumnName("attempts_count")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(0)
            .ValueGeneratedNever();

        builder.Property(x => x.NextRetryAt)
            .HasColumnName("next_retry_at")
            .HasColumnType("datetime2(0)")
            .IsRequired(false);

        builder.Property(x => x.LastError)
            .HasColumnName("last_error")
            .HasColumnType("nvarchar(max)")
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
            .IsRequired();

        builder.Property(x => x.DispatchedAt)
            .HasColumnName("dispatched_at")
            .HasColumnType("datetime2(0)")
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

        builder.HasIndex(["BusinessUnitId"], "idx_wdel_bu");

        builder.HasIndex(["EventId"], "idx_wdel_event_id");

        builder.HasIndex(["EventType"], "idx_wdel_event_type");

        builder.HasIndex(["IdempotencyKey"], "idx_wdel_idempotency")
            .IsUnique()
            .HasFilter(null);

        builder.HasIndex(["NextRetryAt"], "idx_wdel_next_retry");

        builder.HasIndex(["Status"], "idx_wdel_status");

        builder.HasIndex(["SubscriptionId"], "idx_wdel_subscription");
    }
}
