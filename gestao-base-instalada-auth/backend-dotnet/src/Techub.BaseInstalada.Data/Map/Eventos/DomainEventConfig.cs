// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Eventos;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Eventos;

/// <summary>Mapeamento de <c>domain_events</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class DomainEventConfig : EntityConfig<DomainEvent>
{
    protected override void Map(EntityTypeBuilder<DomainEvent> builder)
    {
        builder.ToTable("domain_events", t =>
        {
            t.HasCheckConstraint("CK_domain_events_actor_type", "[actor_type] IN (N'USER', N'SYSTEM', N'INTEGRATION', N'JOB')");
            t.HasCheckConstraint("CK_domain_events_source", "[source] IN (N'WEB_APP', N'API', N'SYSTEM_JOB', N'IMPORT', N'INTEGRATION')");
            t.HasCheckConstraint("CK_domain_events_status", "[status] IN (N'RECORDED', N'PROCESSED', N'IGNORED', N'ERROR')");
        });

        builder.HasKey(x => x.Id).HasName("PK_domain_events");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.EventId)
            .HasColumnName("event_id")
            .HasColumnType("nvarchar(36)")
            .HasMaxLength(36)
            .IsRequired();

        builder.Property(x => x.EventType)
            .HasColumnName("event_type")
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.SchemaVersion)
            .HasColumnName("schema_version")
            .HasColumnType("nvarchar(10)")
            .HasMaxLength(10)
            .IsRequired()
            .HasDefaultValue("1.0")
            .ValueGeneratedNever();

        builder.Property(x => x.AggregateType)
            .HasColumnName("aggregate_type")
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.AggregateId)
            .HasColumnName("aggregate_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.ClienteId)
            .HasColumnName("cliente_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.ProjetoId)
            .HasColumnName("projeto_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.ContratoId)
            .HasColumnName("contrato_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.AtivoId)
            .HasColumnName("ativo_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.CicloId)
            .HasColumnName("ciclo_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.LocalidadeId)
            .HasColumnName("localidade_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.ActorUserId)
            .HasColumnName("actor_user_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.ActorType)
            .HasColumnName("actor_type")
            .HasColumnType("nvarchar(11)")
            .HasMaxLength(11)
            .IsRequired()
            .HasDefaultValue("USER")
            .ValueGeneratedNever();

        builder.Property(x => x.Source)
            .HasColumnName("source")
            .HasColumnType("nvarchar(11)")
            .HasMaxLength(11)
            .IsRequired()
            .HasDefaultValue("WEB_APP")
            .ValueGeneratedNever();

        builder.Property(x => x.CorrelationId)
            .HasColumnName("correlation_id")
            .HasColumnType("nvarchar(36)")
            .HasMaxLength(36)
            .IsRequired(false);

        builder.Property(x => x.CausationId)
            .HasColumnName("causation_id")
            .HasColumnType("nvarchar(36)")
            .HasMaxLength(36)
            .IsRequired(false);

        builder.Property(x => x.PayloadJson)
            .HasColumnName("payload_json")
            .HasColumnType("nvarchar(max)")
            .IsRequired();

        builder.Property(x => x.MetadataJson)
            .HasColumnName("metadata_json")
            .HasColumnType("nvarchar(max)")
            .IsRequired();

        builder.Property(x => x.OccurredAt)
            .HasColumnName("occurred_at")
            .HasColumnType("datetime2(0)")
            .IsRequired()
            .HasDefaultValueSql("SYSDATETIME()");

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

        builder.Property(x => x.ProcessedAt)
            .HasColumnName("processed_at")
            .HasColumnType("datetime2(0)")
            .IsRequired(false);

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnType("nvarchar(9)")
            .HasMaxLength(9)
            .IsRequired()
            .HasDefaultValue("RECORDED")
            .ValueGeneratedNever();

        builder.Property(x => x.ErrorMessage)
            .HasColumnName("error_message")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.HasIndex(["ActorUserId"], "idx_de_actor");

        builder.HasIndex(["AggregateType", "AggregateId"], "idx_de_aggregate");

        builder.HasIndex(["AtivoId"], "idx_de_ativo");

        builder.HasIndex(["BusinessUnitId"], "idx_de_bu");

        builder.HasIndex(["BusinessUnitId", "AggregateType", "AggregateId"], "idx_de_bu_aggregate");

        builder.HasIndex(["BusinessUnitId", "CorrelationId"], "idx_de_bu_correlation");

        builder.HasIndex(["BusinessUnitId", "CreatedAt"], "idx_de_bu_created_at");

        builder.HasIndex(["BusinessUnitId", "EventType"], "idx_de_bu_event_type");

        builder.HasIndex(["CicloId"], "idx_de_ciclo");

        builder.HasIndex(["ContratoId"], "idx_de_contrato");

        builder.HasIndex(["CorrelationId"], "idx_de_correlation");

        builder.HasIndex(["EventType"], "idx_de_event_type");

        builder.HasIndex(["LocalidadeId"], "idx_de_localidade");

        builder.HasIndex(["OccurredAt"], "idx_de_occurred");

        builder.HasIndex(["ProjetoId"], "idx_de_projeto");

        builder.HasIndex(["Status"], "idx_de_status");

        builder.HasIndex(["EventId"], "ux_domain_events_event_id")
            .IsUnique()
            .HasFilter(null);

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("domain_events_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.SetNull);
    }
}
