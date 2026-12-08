// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Integracoes;

/// <summary>Mapeamento de <c>escopo_contratado_itens</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class EscopoContratadoItemConfig : EntityConfig<EscopoContratadoItem>
{
    protected override void Map(EntityTypeBuilder<EscopoContratadoItem> builder)
    {
        builder.ToTable("escopo_contratado_itens");

        builder.HasKey(x => x.Id).HasName("PK_escopo_contratado_itens");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.IntegrationImportId)
            .HasColumnName("integration_import_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.ExternalItemId)
            .HasColumnName("external_item_id")
            .HasColumnType("nvarchar(500)")
            .HasMaxLength(500)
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

        builder.Property(x => x.LocalidadeId)
            .HasColumnName("localidade_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.FabricanteId)
            .HasColumnName("fabricante_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.TecnologiaId)
            .HasColumnName("tecnologia_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.TipoAtivoId)
            .HasColumnName("tipo_ativo_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.ModeloAtivoId)
            .HasColumnName("modelo_ativo_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.PartNumber)
            .HasColumnName("part_number")
            .HasColumnType("nvarchar(200)")
            .HasMaxLength(200)
            .IsRequired(false);

        builder.Property(x => x.CodigoTerceirosModelo)
            .HasColumnName("codigo_terceiros_modelo")
            .HasColumnType("nvarchar(200)")
            .HasMaxLength(200)
            .IsRequired(false);

        builder.Property(x => x.QuantidadeContratada)
            .HasColumnName("quantidade_contratada")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(0)
            .ValueGeneratedNever();

        builder.Property(x => x.QuantidadeImplantada)
            .HasColumnName("quantidade_implantada")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(0)
            .ValueGeneratedNever();

        builder.Property(x => x.QuantidadePendente)
            .HasColumnName("quantidade_pendente")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(0)
            .ValueGeneratedNever();

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired()
            .HasDefaultValue("RECEBIDO")
            .ValueGeneratedNever();

        builder.Property(x => x.Observacao)
            .HasColumnName("observacao")
            .HasColumnType("nvarchar(max)")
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

        builder.Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("datetime2(0)")
            .IsRequired()
            .HasDefaultValueSql("SYSDATETIME()");

        builder.Property(x => x.DeletedAt)
            .HasColumnName("deleted_at")
            .HasColumnType("datetime2(0)")
            .IsRequired(false);

        builder.HasIndex(["BusinessUnitId", "ClienteId"], "idx_esc_bu_cliente");

        builder.HasIndex(["BusinessUnitId", "ContratoId"], "idx_esc_bu_contrato");

        builder.HasIndex(["BusinessUnitId", "IntegrationImportId"], "idx_esc_bu_import");

        builder.HasIndex(["BusinessUnitId", "LocalidadeId"], "idx_esc_bu_localidade");

        builder.HasIndex(["BusinessUnitId", "ModeloAtivoId"], "idx_esc_bu_modelo");

        builder.HasIndex(["BusinessUnitId", "ProjetoId", "Status"], "idx_esc_bu_proj_status");

        builder.HasIndex(["BusinessUnitId", "Status"], "idx_esc_bu_status");

        builder.HasIndex(["IntegrationImportId", "ExternalItemId"], "idx_esc_import_ext_item");

        builder.HasIndex(["ModeloAtivoId"], "idx_esc_modelo");
    }
}
