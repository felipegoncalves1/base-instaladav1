// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Cadastros;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Cadastros;

/// <summary>Mapeamento de <c>tecnologias</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class TecnologiaConfig : EntityConfig<Tecnologia>
{
    protected override void Map(EntityTypeBuilder<Tecnologia> builder)
    {
        builder.ToTable("tecnologias", t =>
        {
            t.HasCheckConstraint("CK_tecnologias_status", "[status] IN (N'ATIVO', N'INATIVO')");
        });

        builder.HasKey(x => x.Id).HasName("PK_tecnologias");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        // CAT-01: nome até 120 — a coluna passa de 160 a 120 na conversão da CAT-05 (o modelo descreve o estado convertido, como no B03).
        builder.Property(x => x.Nome)
            .HasColumnName("nome")
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
            .IsRequired();

        builder.Property(x => x.CodigoTerceiros)
            .HasColumnName("codigo_terceiros")
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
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

        // Forma normalizada do nome (CAT-01): sem os espaços das pontas e com os internos reduzidos a um; a comparação sem caixa e sem acento é a da
        // collation do banco. Criada pela migration B05; o índice único sobre ela, pela conversão da CAT-05.
        builder.Property<string?>(CatalogoMap.NomeNormalizado)
            .HasColumnName(CatalogoMap.NomeNormalizado)
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
            .HasComputedColumnSql(CatalogoMap.NomeNormalizadoSql, stored: true);

        builder.HasIndex(["BusinessUnitId"], "idx_tecnologias_bu");

        builder.HasIndex(["BusinessUnitId", "CodigoTerceiros"], "idx_tecnologias_bu_codigo_terceiros");

        builder.HasIndex(["BusinessUnitId", "Nome"], "idx_tecnologias_bu_nome");

        builder.HasIndex(["CodigoTerceiros"], "idx_tecnologias_codigo_terceiros");

        builder.HasIndex(["DeletedAt"], "idx_tecnologias_deleted_at");

        builder.HasIndex(["Status"], "idx_tecnologias_status");

        // Único na empresa pela forma normalizada, inclusive entre os Inativos (a inativação não exclui); o excluído que continua excluído pela
        // conversão da CAT-05 fica fora. Substitui o ux_tecnologias_bu_nome_active.
        builder.HasIndex(["BusinessUnitId", CatalogoMap.NomeNormalizado], "ux_tecnologias_bu_nome_normalizado")
            .IsUnique()
            .HasFilter("[deleted_at] IS NULL");

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("tecnologias_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
