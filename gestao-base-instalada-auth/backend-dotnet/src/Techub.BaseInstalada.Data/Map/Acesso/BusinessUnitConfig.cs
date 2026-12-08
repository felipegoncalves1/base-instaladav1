// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Acesso;

/// <summary>
/// Mapeamento de <c>business_units</c>: as colunas da base (iguais ao <c>generated/mssql.sql</c> do Node) e, desde a migration
/// <c>B01_EmpresasAdminGlobal</c>, as da Empresa do Novo OE (nome com 255, razão social, CNPJ único, descrição, vigência, administrador,
/// situação e versão).
/// </summary>
public sealed class BusinessUnitConfig : EntityConfig<BusinessUnit>
{
    protected override void Map(EntityTypeBuilder<BusinessUnit> builder)
    {
        builder.ToTable("business_units", t =>
        {
            t.HasCheckConstraint("CK_business_units_status", "[status] IN (N'ATIVA', N'BLOQUEADA', N'INATIVA', N'ENCERRADA')");
            t.HasCheckConstraint("chk_business_units_vigencia", "(([data_fim_vigencia] is null) or ([data_inicio_vigencia] is null) or ([data_fim_vigencia] >= [data_inicio_vigencia]))");
        });

        builder.HasKey(x => x.Id).HasName("PK_business_units");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.Name)
            .HasColumnName("name")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(x => x.Code)
            .HasColumnName("code")
            .HasColumnType("nvarchar(20)")
            .HasMaxLength(20)
            .IsRequired();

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

        // ── Bloco B01 (Empresa no modelo do Novo OE: EMP-01 a EMP-05) ──

        builder.Property(x => x.RazaoSocial)
            .HasColumnName("razao_social")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired(false);

        builder.Property(x => x.Cnpj)
            .HasColumnName("cnpj")
            .HasColumnType("nvarchar(14)")
            .HasMaxLength(14)
            .IsRequired(false);

        builder.Property(x => x.Descricao)
            .HasColumnName("descricao")
            .HasColumnType("nvarchar(1000)")
            .HasMaxLength(1000)
            .IsRequired(false);

        builder.Property(x => x.DataInicioVigencia)
            .HasColumnName("data_inicio_vigencia")
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.DataFimVigencia)
            .HasColumnName("data_fim_vigencia")
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.AdministradorUserId)
            .HasColumnName("administrador_user_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnType("nvarchar(9)")
            .HasMaxLength(9)
            .IsRequired()
            .HasDefaultValue("ATIVA")
            .ValueGeneratedNever();

        builder.Property(x => x.Version)
            .HasColumnName("version")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(0)
            .ValueGeneratedNever()
            .IsConcurrencyToken();

        builder.HasIndex(["Code"], "business_units_code_unique")
            .IsUnique()
            .HasFilter(null);

        // CNPJ único em todo o sistema, em qualquer situação (as convertidas ficam sem CNPJ até completar o cadastro).
        builder.HasIndex(["Cnpj"], "business_units_cnpj_unique")
            .IsUnique()
            .HasFilter("[cnpj] IS NOT NULL");

        builder.HasIndex(["Status"], "idx_business_units_status");

        builder.HasIndex(["AdministradorUserId"], "business_units_administrador_user_id_foreign");

        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.AdministradorUserId)
            .HasConstraintName("business_units_administrador_user_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
