// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Filiais;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Filiais;

/// <summary>Mapeamento de <c>filiais</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class FilialConfig : EntityConfig<Filial>
{
    protected override void Map(EntityTypeBuilder<Filial> builder)
    {
        builder.ToTable("filiais", t =>
        {
            t.HasCheckConstraint("CK_filiais_status", "[status] IN (N'ATIVO', N'INATIVO')");
        });

        builder.HasKey(x => x.Id).HasName("PK_filiais");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.Codigo)
            .HasColumnName("codigo")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.Nome)
            .HasColumnName("nome")
            .HasColumnType("nvarchar(200)")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(x => x.CodigoTerceiros)
            .HasColumnName("codigo_terceiros")
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100)
            .IsRequired(false);

        builder.Property(x => x.Cnpj)
            .HasColumnName("cnpj")
            .HasColumnType("nvarchar(20)")
            .HasMaxLength(20)
            .IsRequired(false);

        builder.Property(x => x.InscricaoEstadual)
            .HasColumnName("inscricao_estadual")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired(false);

        builder.Property(x => x.Cidade)
            .HasColumnName("cidade")
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100)
            .IsRequired(false);

        builder.Property(x => x.Estado)
            .HasColumnName("estado")
            .HasColumnType("nvarchar(2)")
            .HasMaxLength(2)
            .IsRequired(false);

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnType("nvarchar(7)")
            .HasMaxLength(7)
            .IsRequired()
            .HasDefaultValue("ATIVO")
            .ValueGeneratedNever();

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

        builder.Property<short?>("active_unique_key")
            .HasColumnName("active_unique_key")
            .HasColumnType("smallint")
            .HasComputedColumnSql("CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END", stored: true);

        builder.Property(x => x.Version)
            .HasColumnName("version")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(0)
            .ValueGeneratedNever()
            .IsConcurrencyToken();

        builder.HasIndex(["BusinessUnitId", "Status"], "idx_filiais_bu_status");

        builder.HasIndex(["DeletedAt"], "idx_filiais_deleted_at");

        builder.HasIndex(["BusinessUnitId", "Codigo"], "ux_filiais_bu_codigo")
            .IsUnique()
            .HasFilter("[deleted_at] IS NULL");

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("filiais_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
