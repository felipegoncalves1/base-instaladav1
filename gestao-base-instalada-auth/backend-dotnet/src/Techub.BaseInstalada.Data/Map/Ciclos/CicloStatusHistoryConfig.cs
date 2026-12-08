// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Ciclos;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Ciclos;

/// <summary>Mapeamento de <c>ciclo_status_history</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class CicloStatusHistoryConfig : EntityConfig<CicloStatusHistory>
{
    protected override void Map(EntityTypeBuilder<CicloStatusHistory> builder)
    {
        builder.ToTable("ciclo_status_history", t =>
        {
            t.HasCheckConstraint("CK_ciclo_status_history_metadata_json_json", "ISJSON([metadata_json]) = 1");
        });

        builder.HasKey(x => x.Id).HasName("PK_ciclo_status_history");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.CicloId)
            .HasColumnName("ciclo_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.StatusAnterior)
            .HasColumnName("status_anterior")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired(false);

        builder.Property(x => x.StatusNovo)
            .HasColumnName("status_novo")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.Motivo)
            .HasColumnName("motivo")
            .HasColumnType("nvarchar(500)")
            .HasMaxLength(500)
            .IsRequired(false);

        builder.Property(x => x.Justificativa)
            .HasColumnName("justificativa")
            .HasColumnType("nvarchar(max)")
            .IsRequired(false);

        builder.Property(x => x.ChangedBy)
            .HasColumnName("changed_by")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.ChangedAt)
            .HasColumnName("changed_at")
            .HasColumnType("datetime2(0)")
            .IsRequired()
            .HasDefaultValueSql("SYSDATETIME()");

        builder.Property(x => x.MetadataJson)
            .HasColumnName("metadata_json")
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

        builder.HasIndex(["CicloId"], "ciclo_status_history_ciclo_id_foreign");

        builder.HasOne<BaseInstaladaCiclo>().WithMany()
            .HasForeignKey(x => x.CicloId)
            .HasConstraintName("ciclo_status_history_ciclo_id_foreign")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
