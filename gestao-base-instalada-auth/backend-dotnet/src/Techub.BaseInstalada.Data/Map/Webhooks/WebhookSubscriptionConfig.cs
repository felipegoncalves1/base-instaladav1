// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Webhooks;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Webhooks;

/// <summary>Mapeamento de <c>webhook_subscriptions</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class WebhookSubscriptionConfig : EntityConfig<WebhookSubscription>
{
    protected override void Map(EntityTypeBuilder<WebhookSubscription> builder)
    {
        builder.ToTable("webhook_subscriptions");

        builder.HasKey(x => x.Id).HasName("PK_webhook_subscriptions");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.Name)
            .HasColumnName("name")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasColumnName("description")
            .HasColumnType("nvarchar(1000)")
            .HasMaxLength(1000)
            .IsRequired(false);

        builder.Property(x => x.EventType)
            .HasColumnName("event_type")
            .HasColumnType("nvarchar(200)")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(x => x.StatusFilter)
            .HasColumnName("status_filter")
            .HasColumnType("nvarchar(200)")
            .HasMaxLength(200)
            .IsRequired(false);

        builder.Property(x => x.FilterJson)
            .HasColumnName("filter_json")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.TargetUrl)
            .HasColumnName("target_url")
            .HasColumnType("nvarchar(2000)")
            .HasMaxLength(2000)
            .IsRequired();

        builder.Property(x => x.HttpMethod)
            .HasColumnName("http_method")
            .HasColumnType("nvarchar(10)")
            .HasMaxLength(10)
            .IsRequired()
            .HasDefaultValue("POST")
            .ValueGeneratedNever();

        builder.Property(x => x.HeadersJson)
            .HasColumnName("headers_json")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.SecretEncrypted)
            .HasColumnName("secret_encrypted")
            .HasColumnType("nvarchar(max)")
            .IsRequired();

        builder.Property(x => x.SignatureAlgorithm)
            .HasColumnName("signature_algorithm")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired()
            .HasDefaultValue("HMAC-SHA256")
            .ValueGeneratedNever();

        builder.Property(x => x.IsActive)
            .HasColumnName("is_active")
            .HasColumnType("bit")
            .IsRequired()
            .HasDefaultValue(true)
            .ValueGeneratedNever();

        builder.Property(x => x.TimeoutMs)
            .HasColumnName("timeout_ms")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(10000)
            .ValueGeneratedNever();

        builder.Property(x => x.MaxRetries)
            .HasColumnName("max_retries")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(5)
            .ValueGeneratedNever();

        builder.Property(x => x.RetryStrategyJson)
            .HasColumnName("retry_strategy_json")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.CreatedBy)
            .HasColumnName("created_by")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.UpdatedBy)
            .HasColumnName("updated_by")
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

        builder.Property(x => x.DeletedAt)
            .HasColumnName("deleted_at")
            .HasColumnType("datetime2(0)")
            .IsRequired(false);

        builder.HasIndex(["BusinessUnitId"], "idx_wsub_bu");

        builder.HasIndex(["BusinessUnitId", "EventType", "IsActive"], "idx_wsub_bu_event_active");

        builder.HasIndex(["EventType"], "idx_wsub_event_type");

        builder.HasIndex(["IsActive"], "idx_wsub_is_active");
    }
}
