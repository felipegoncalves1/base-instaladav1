using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Data.Map.SolicitacoesOe;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Integracoes;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.Integracoes;

/// <summary>
/// Mapeamento de <c>integracao_pendencias_ciencia</c> (bloco B15 — ABI-16): a ciência registrada de cada pendência de integração (uma por empresa,
/// origem e item — índice único filtrado pelos não excluídos), com o CHECK da origem e a FK do usuário que registrou. O item da origem não tem FK (são
/// três tabelas diferentes, conforme a aba).
/// </summary>
public sealed class IntegracaoPendenciaCienciaConfig : EntityConfig<IntegracaoPendenciaCiencia>
{
    public const string Table = "integracao_pendencias_ciencia";

    protected override void Map(EntityTypeBuilder<IntegracaoPendenciaCiencia> builder)
    {
        builder.ToTable(Table, t => t.HasCheckConstraint("CK_integracao_pendencias_ciencia_origem",
            SolicitacaoOeMap.In("origem", IntegracaoPendenciaOrigem.Todas)));

        SolicitacaoOeMap.Id(builder, Table);
        SolicitacaoOeMap.BusinessUnit(builder, Table);

        builder.Property(x => x.Origem).HasColumnName("origem").HasColumnType("nvarchar(15)").HasMaxLength(15).IsRequired();
        builder.Property(x => x.ReferenciaId).HasColumnName("referencia_id").HasColumnType("int").IsRequired();
        builder.Property(x => x.Observacao).HasColumnName("observacao").HasColumnType("nvarchar(1000)").HasMaxLength(1000).IsRequired();
        builder.Property(x => x.RegistradaPor).HasColumnName("registrada_por").HasColumnType("int").IsRequired();
        builder.Property(x => x.RegistradaEm).HasColumnName("registrada_em").HasColumnType("datetime2(0)").IsRequired();
        SolicitacaoOeMap.Timestamps(builder);

        builder.HasIndex(["BusinessUnitId", "Origem", "ReferenciaId"], "ux_integracao_pendencias_ciencia_item").IsUnique().HasFilter("[deleted_at] IS NULL");
        builder.HasIndex(["RegistradaPor"], "integracao_pendencias_ciencia_registrada_por_foreign");

        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.RegistradaPor)
            .HasConstraintName("integracao_pendencias_ciencia_registrada_por_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
