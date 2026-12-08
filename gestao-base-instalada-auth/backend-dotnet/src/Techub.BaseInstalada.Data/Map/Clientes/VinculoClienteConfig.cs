using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Clientes;
using Techub.BaseInstalada.Domain.Contratos;
using Techub.BaseInstalada.Domain.Projetos;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Clientes;

/// <summary>
/// Mapeamento de <c>vinculos_clientes</c> (bloco B07 — CLI-04, migration <c>B07_VinculoCliente</c>): a loja ligada ao Projeto e, opcionalmente, ao
/// Contrato, com a vigência (datas), a situação (Ativo/Encerrado), a marca "Encerrado antes do início" e a justificativa. Sem exclusão lógica (não há
/// exclusão de vínculo). FKs NO ACTION (clientes, projetos e contratos só são excluídos logicamente). A duplicidade (vigências que se cruzam) é
/// conferida pela aplicação dentro da operação que lê a cobertura da loja (<c>vinculos_clientes_cobertura</c>): não há índice que expresse
/// "períodos que se cruzam".
/// </summary>
public sealed class VinculoClienteConfig : EntityConfig<VinculoCliente>
{
    protected override void Map(EntityTypeBuilder<VinculoCliente> builder)
    {
        builder.ToTable("vinculos_clientes", t =>
        {
            t.HasCheckConstraint("CK_vinculos_clientes_status", "[status] IN (N'ATIVO', N'ENCERRADO')");
            t.HasCheckConstraint("CK_vinculos_clientes_vigencia", "[vigencia_final] IS NULL OR [vigencia_final] >= [vigencia_inicial]");
        });

        builder.HasKey(x => x.Id).HasName("PK_vinculos_clientes");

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

        builder.Property(x => x.ProjetoId)
            .HasColumnName("projeto_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.ContratoId)
            .HasColumnName("contrato_id")
            .HasColumnType("int")
            .IsRequired(false);

        builder.Property(x => x.VigenciaInicial)
            .HasColumnName("vigencia_inicial")
            .HasColumnType("date")
            .IsRequired();

        builder.Property(x => x.VigenciaFinal)
            .HasColumnName("vigencia_final")
            .HasColumnType("date")
            .IsRequired(false);

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasColumnType("nvarchar(9)")
            .HasMaxLength(9)
            .IsRequired()
            .HasDefaultValue(VinculoClienteStatus.Ativo)
            .ValueGeneratedNever();

        builder.Property(x => x.EncerradoAntesDoInicio)
            .HasColumnName("encerrado_antes_do_inicio")
            .HasColumnType("bit")
            .IsRequired()
            .HasDefaultValue(false)
            .ValueGeneratedNever();

        builder.Property(x => x.Justificativa)
            .HasColumnName("justificativa")
            .HasColumnType("nvarchar(500)")
            .HasMaxLength(500)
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

        builder.Property(x => x.Version)
            .HasColumnName("version")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(0)
            .ValueGeneratedNever()
            .IsConcurrencyToken();

        builder.HasIndex(["BusinessUnitId", "ClienteId"], "idx_vinculos_clientes_bu_cliente");
        builder.HasIndex(["BusinessUnitId", "ProjetoId", "Status"], "idx_vinculos_clientes_bu_projeto_status");
        builder.HasIndex(["ClienteId"], "vinculos_clientes_cliente_id_foreign");
        builder.HasIndex(["ProjetoId"], "vinculos_clientes_projeto_id_foreign");
        builder.HasIndex(["ContratoId"], "vinculos_clientes_contrato_id_foreign");

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("vinculos_clientes_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Cliente>().WithMany()
            .HasForeignKey(x => x.ClienteId)
            .HasConstraintName("vinculos_clientes_cliente_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Projeto>().WithMany()
            .HasForeignKey(x => x.ProjetoId)
            .HasConstraintName("vinculos_clientes_projeto_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Contrato>().WithMany()
            .HasForeignKey(x => x.ContratoId)
            .HasConstraintName("vinculos_clientes_contrato_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}

/// <summary>
/// Mapeamento de <c>vinculos_clientes_cobertura</c> (bloco B07 — CLI-05, operações simultâneas [proposta]): uma linha por loja, com a versão da
/// cobertura dos ciclos (token de concorrência otimista, somado pelo interceptor de versão a cada operação que depende da cobertura). Chave = a loja.
/// </summary>
public sealed class VinculoClienteCoberturaConfig : EntityConfig<VinculoClienteCobertura>
{
    protected override void Map(EntityTypeBuilder<VinculoClienteCobertura> builder)
    {
        builder.ToTable("vinculos_clientes_cobertura");

        builder.HasKey(x => x.ClienteId).HasName("PK_vinculos_clientes_cobertura");

        builder.Property(x => x.ClienteId)
            .HasColumnName("cliente_id")
            .HasColumnType("int")
            .IsRequired()
            .ValueGeneratedNever();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.Version)
            .HasColumnName("version")
            .HasColumnType("int")
            .IsRequired()
            .HasDefaultValue(0)
            .ValueGeneratedNever()
            .IsConcurrencyToken();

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

        builder.HasIndex(["BusinessUnitId"], "vinculos_clientes_cobertura_business_unit_id_foreign");

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("vinculos_clientes_cobertura_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Cliente>().WithMany()
            .HasForeignKey(x => x.ClienteId)
            .HasConstraintName("vinculos_clientes_cobertura_cliente_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}

/// <summary>
/// Mapeamento de <c>vinculos_clientes_origens</c> (bloco B08 — CLI-07, migration <c>B08_ConversaoLocalidades</c>): a ligação antiga
/// (<c>cliente_projetos</c> ou <c>cliente_contratos</c>, sem FK — as tabelas antigas ficam preservadas, sem uso pela aplicação) que deu origem a cada
/// Vínculo de Cliente convertido. Única por vínculo, tabela e registro.
/// </summary>
public sealed class VinculoClienteOrigemConfig : EntityConfig<VinculoClienteOrigem>
{
    protected override void Map(EntityTypeBuilder<VinculoClienteOrigem> builder)
    {
        builder.ToTable("vinculos_clientes_origens", t =>
            t.HasCheckConstraint("CK_vinculos_clientes_origens_tabela", "[tabela_origem] IN (N'cliente_projetos', N'cliente_contratos')"));

        builder.HasKey(x => x.Id).HasName("PK_vinculos_clientes_origens");

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int")
            .IsRequired()
            .UseIdentityColumn();

        builder.Property(x => x.BusinessUnitId)
            .HasColumnName("business_unit_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.VinculoClienteId)
            .HasColumnName("vinculo_cliente_id")
            .HasColumnType("int")
            .IsRequired();

        builder.Property(x => x.TabelaOrigem)
            .HasColumnName("tabela_origem")
            .HasColumnType("nvarchar(20)")
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.RegistroOrigemId)
            .HasColumnName("registro_origem_id")
            .HasColumnType("int")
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

        builder.HasIndex(["VinculoClienteId", "TabelaOrigem", "RegistroOrigemId"], "ux_vinculos_clientes_origens").IsUnique();
        builder.HasIndex(["BusinessUnitId"], "vinculos_clientes_origens_business_unit_id_foreign");
        builder.HasIndex(["TabelaOrigem", "RegistroOrigemId"], "idx_vinculos_clientes_origens_registro");

        builder.HasOne<BusinessUnit>().WithMany()
            .HasForeignKey(x => x.BusinessUnitId)
            .HasConstraintName("vinculos_clientes_origens_business_unit_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<VinculoCliente>().WithMany()
            .HasForeignKey(x => x.VinculoClienteId)
            .HasConstraintName("vinculos_clientes_origens_vinculo_cliente_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
