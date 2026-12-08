// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Localidades;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Localidades;

/// <summary>Mapeamento de <c>localidades</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>).</summary>
public sealed class LocalidadeConfig : EntityConfig<Localidade>
{
    protected override void Map(EntityTypeBuilder<Localidade> builder)
    {
        builder.ToTable("localidades", t =>
        {
            t.HasCheckConstraint("CK_localidades_tipo_localidade", "[tipo_localidade] IN (N'MATRIZ', N'FILIAL', N'CD', N'LOJA', N'ESCRITORIO', N'UNIDADE', N'OUTRO')");
            t.HasCheckConstraint("CK_localidades_status", "[status] IN (N'ATIVO', N'INATIVO')");
        });

        builder.HasKey(x => x.Id).HasName("PK_localidades");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.ClienteId)
            .HasColumnName("cliente_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.CodigoLocalidade)
            .HasColumnName("codigo_localidade")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired(false);

        builder.Property(x => x.Nome)
            .HasColumnName("nome")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(x => x.TipoLocalidade)
            .HasColumnName("tipo_localidade")
            .HasColumnType("nvarchar(10)")
            .HasMaxLength(10)
            .IsRequired()
            .HasDefaultValue("UNIDADE")
            .ValueGeneratedNever();

        builder.Property(x => x.CnpjUnidade)
            .HasColumnName("cnpj_unidade")
            .HasColumnType("nvarchar(18)")
            .HasMaxLength(18)
            .IsRequired(false);

        builder.Property(x => x.Endereco)
            .HasColumnName("endereco")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired(false);

        builder.Property(x => x.Numero)
            .HasColumnName("numero")
            .HasColumnType("nvarchar(20)")
            .HasMaxLength(20)
            .IsRequired(false);

        builder.Property(x => x.Complemento)
            .HasColumnName("complemento")
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100)
            .IsRequired(false);

        builder.Property(x => x.Bairro)
            .HasColumnName("bairro")
            .HasColumnType("nvarchar(100)")
            .HasMaxLength(100)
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

        builder.Property(x => x.Cep)
            .HasColumnName("cep")
            .HasColumnType("nvarchar(9)")
            .HasMaxLength(9)
            .IsRequired(false);

        builder.Property(x => x.ResponsavelNome)
            .HasColumnName("responsavel_nome")
            .HasColumnType("nvarchar(150)")
            .HasMaxLength(150)
            .IsRequired(false);

        builder.Property(x => x.CodigoTerceiros)
            .HasColumnName("codigo_terceiros")
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
            .IsRequired(false);

        builder.Property(x => x.ResponsavelEmail)
            .HasColumnName("responsavel_email")
            .HasColumnType("nvarchar(150)")
            .HasMaxLength(150)
            .IsRequired(false);

        builder.Property(x => x.ResponsavelTelefone)
            .HasColumnName("responsavel_telefone")
            .HasColumnType("nvarchar(20)")
            .HasMaxLength(20)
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

        builder.Property<short?>("active_loc_key")
            .HasColumnName("active_loc_key")
            .HasColumnType("smallint")
            .HasComputedColumnSql("CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END", stored: false);

        builder.Property(x => x.Version)
            .HasColumnName("version")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(0)
            .ValueGeneratedNever()
            .IsConcurrencyToken();

        builder.HasIndex(["BusinessUnitId"], "idx_localidades_bu");

        builder.HasIndex(["BusinessUnitId", "Cidade", "Estado"], "idx_localidades_bu_cidade_estado");

        builder.HasIndex(["BusinessUnitId", "ClienteId"], "idx_localidades_bu_cliente");

        builder.HasIndex(["BusinessUnitId", "CodigoLocalidade"], "idx_localidades_bu_codigo");

        builder.HasIndex(["BusinessUnitId", "CodigoTerceiros"], "idx_localidades_bu_codigo_terceiros");

        builder.HasIndex(["BusinessUnitId", "Status"], "idx_localidades_bu_status");

        builder.HasIndex(["Cidade"], "idx_localidades_cidade");

        builder.HasIndex(["ClienteId"], "idx_localidades_cliente");

        builder.HasIndex(["BusinessUnitId", "CodigoTerceiros"], "idx_localidades_codigo_terceiros");

        builder.HasIndex(["DeletedAt"], "idx_localidades_deleted");

        builder.HasIndex(["Estado"], "idx_localidades_estado");

        builder.HasIndex(["Status"], "idx_localidades_status");

        builder.HasIndex(["BusinessUnitId", "ClienteId", "CodigoLocalidade"], "ux_localidades_codigo_cliente_bu")
            .IsUnique()
            .HasFilter("[codigo_localidade] IS NOT NULL AND [deleted_at] IS NULL");

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("localidades_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Cliente>().WithMany()
            .HasForeignKey(x => x.ClienteId)
            .HasConstraintName("localidades_cliente_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
