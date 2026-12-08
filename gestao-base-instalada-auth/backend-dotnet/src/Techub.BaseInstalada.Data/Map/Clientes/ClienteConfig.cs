// Gerado a partir de catalog.json + generated/mssql.sql (tools/catalog-to-ef/generate.mjs) na fase 1 da migração.
// Código normal a partir daqui: pode editar. Regras de negócio ficam em arquivos parciais separados.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Clientes;

/// <summary>
/// Mapeamento de <c>clientes</c> (nomes, tipos, defaults, índices e FKs iguais ao <c>generated/mssql.sql</c>) mais a migration
/// <c>B06_ClienteLoja</c> (bloco B06 — CLI-01, CLI-08): Razão Social e Nome Fantasia com 255, o endereço em campos (<c>endereco</c> = logradouro,
/// número, complemento, bairro, cidade, UF e CEP), Tipo, Responsável, origem e as unicidades da CLI-01 — CNPJ + endereço só para o endereço em campos
/// (<c>numero</c> preenchido; o endereço numa linha só, anterior à CLI-01, fica fora até a edição ou a CLI-07) e Código de Terceiros só para o código
/// gravado pelas regras da CLI-01 (<c>codigo_terceiros_conferido</c>), os dois entre ativos, inativos e excluídos. A migration
/// <c>B08_ConversaoLocalidades</c> (CLI-07) acrescenta o "Código da loja na planilha", a Localidade de origem e a observação da conversão.
/// </summary>
public sealed class ClienteConfig : EntityConfig<Cliente>
{
    protected override void Map(EntityTypeBuilder<Cliente> builder)
    {
        builder.ToTable("clientes", t =>
        {
            t.HasCheckConstraint("CK_clientes_status", "[status] IN (N'ATIVO', N'INATIVO')");
            t.HasCheckConstraint("CK_clientes_origem", "[origem] IN (N'INTERNO', N'INTEGRACAO')");
            t.HasCheckConstraint("CK_clientes_tipo",
                "[tipo] IS NULL OR [tipo] IN (N'MATRIZ', N'FILIAL', N'CD', N'LOJA', N'ESCRITORIO', N'UNIDADE', N'OUTRO')");
        });

        builder.HasKey(x => x.Id).HasName("PK_clientes");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.RazaoSocial)
            .HasColumnName("razao_social")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(x => x.NomeFantasia)
            .HasColumnName("nome_fantasia")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired(false);

        builder.Property(x => x.Cnpj)
            .HasColumnName("cnpj")
            .HasColumnType("nvarchar(20)")
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.Endereco)
            .HasColumnName("endereco")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(x => x.Numero)
            .HasColumnName("numero")
            .HasColumnType("nvarchar(10)")
            .HasMaxLength(10)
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

        builder.Property(x => x.Uf)
            .HasColumnName("uf")
            .HasColumnType("nvarchar(2)")
            .HasMaxLength(2)
            .IsRequired(false);

        builder.Property(x => x.Cep)
            .HasColumnName("cep")
            .HasColumnType("nvarchar(9)")
            .HasMaxLength(9)
            .IsRequired(false);

        builder.Property(x => x.CodigoTerceiros)
            .HasColumnName("codigo_terceiros")
            .HasColumnType("nvarchar(80)")
            .HasMaxLength(80)
            .IsRequired(false);

        builder.Property(x => x.CodigoTerceirosConferido)
            .HasColumnName("codigo_terceiros_conferido")
            .HasColumnType("bit")
            .IsRequired()
            .HasDefaultValue(false)
            .ValueGeneratedNever();

        builder.Property(x => x.Tipo)
            .HasColumnName("tipo")
            .HasColumnType("nvarchar(10)")
            .HasMaxLength(10)
            .IsRequired(false);

        builder.Property(x => x.ResponsavelNome)
            .HasColumnName("responsavel_nome")
            .HasColumnType("nvarchar(150)")
            .HasMaxLength(150)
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

        builder.Property(x => x.Origem)
            .HasColumnName("origem")
            .HasColumnType("nvarchar(10)")
            .HasMaxLength(10)
            .IsRequired()
            .HasDefaultValue("INTERNO")
            .ValueGeneratedNever();

        // Bloco B08 (CLI-07): "Código da loja na planilha" (o codigo_localidade da Localidade convertida), a Localidade de origem e a observação
        // da conversão ("Convertido em lojas"), todos somente leitura.
        builder.Property(x => x.CodigoLojaPlanilha)
            .HasColumnName("codigo_loja_planilha")
            .HasColumnType("nvarchar(50)")
            .HasMaxLength(50)
            .IsRequired(false);

        builder.Property(x => x.LocalidadeOrigemId)
            .HasColumnName("localidade_origem_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.Observacao)
            .HasColumnName("observacao")
            .HasColumnType("nvarchar(255)")
            .HasMaxLength(255)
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

        builder.HasIndex(["BusinessUnitId"], "idx_clientes_bu");

        builder.HasIndex(["BusinessUnitId", "Cnpj"], "idx_clientes_bu_cnpj");

        builder.HasIndex(["BusinessUnitId", "CodigoTerceiros"], "idx_clientes_bu_codigo_terceiros");

        builder.HasIndex(["BusinessUnitId", "RazaoSocial"], "idx_clientes_bu_razao_social");

        builder.HasIndex(["BusinessUnitId", "Status"], "idx_clientes_bu_status");

        builder.HasIndex(["Cnpj"], "idx_clientes_cnpj");

        builder.HasIndex(["DeletedAt"], "idx_clientes_deleted_at");

        builder.HasIndex(["RazaoSocial"], "idx_clientes_razao_social");

        builder.HasIndex(["Status"], "idx_clientes_status");

        // CLI-01: CNPJ + endereço (logradouro, número, complemento e CEP; sem caixa e sem acento pela collation, sem espaços extras pela gravação
        // normalizada) únicos na empresa entre ativos, inativos e excluídos — só o endereço em campos (o numa linha só não é comparável).
        builder.HasIndex(["BusinessUnitId", "Cnpj", "Endereco", "Numero", "Complemento", "Cep"], "ux_clientes_bu_cnpj_endereco")
            .IsUnique()
            .HasFilter("[numero] IS NOT NULL");

        // CLI-01: Código de Terceiros único na empresa entre ativos, inativos e excluídos — o gravado pelas regras da CLI-01.
        builder.HasIndex(["BusinessUnitId", "CodigoTerceiros"], "ux_clientes_bu_codigo_terceiros")
            .IsUnique()
            .HasFilter("[codigo_terceiros_conferido] = 1");

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("clientes_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
