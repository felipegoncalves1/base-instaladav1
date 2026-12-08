// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Webhooks;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Webhooks;

/// <summary>Mapeamento de <c>webhook_delivery_attempts</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class WebhookDeliveryAttemptConfig : EntityConfig<WebhookDeliveryAttempt>
{
    protected override void Map(EntityTypeBuilder<WebhookDeliveryAttempt> builder)
    {
        builder.ToTable("webhook_delivery_attempts");

        builder.HasKey(x => x.Id).HasName("PK_webhook_delivery_attempts");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.DeliveryId)
            .HasColumnName("delivery_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.AttemptNumber)
            .HasColumnName("attempt_number")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.RequestUrl)
            .HasColumnName("request_url")
            .HasColumnType("nvarchar(2000)")
            .HasMaxLength(2000)
            .IsRequired();

        builder.Property(x => x.RequestHeadersMasked)
            .HasColumnName("request_headers_masked")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.ResponseStatus)
            .HasColumnName("response_status")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.ResponseHeadersMasked)
            .HasColumnName("response_headers_masked")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.ResponseBodyTruncated)
            .HasColumnName("response_body_truncated")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.DurationMs)
            .HasColumnName("duration_ms")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.RetryAfterMs)
            .HasColumnName("retry_after_ms")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.ErrorMessage)
            .HasColumnName("error_message")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("datetime2(0)")
            .IsRequired()
            .HasDefaultValueSql("SYSDATETIME()");

        builder.HasIndex(["DeliveryId", "AttemptNumber"], "idx_watt_delivery_attempt");

        builder.HasIndex(["DeliveryId"], "idx_watt_delivery_id");
    }
}
