using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Techub.BaseInstalada.Data.Map.SolicitacoesOe;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.EstadoDiario;
using Techub.Core.Data.Map;

namespace Techub.BaseInstalada.Data.Map.EstadoDiario;

/// <summary>
/// Mapeamento de <c>oe_estado_execucoes</c> (bloco B15 — ABI-15, migration <c>B15_ReanaliseMovimentacoesEstadoDiarioPendencias</c>): as execuções do estado
/// diário, da execução manual e da carga inicial por empresa. CHECKs do tipo e da situação; o índice único filtrado pela situação Em andamento garante
/// uma execução por vez em cada empresa ("Já há execução em andamento").
/// </summary>
public sealed class EstadoDiarioExecucaoConfig : EntityConfig<EstadoDiarioExecucao>
{
    public const string Table = "oe_estado_execucoes";

    protected override void Map(EntityTypeBuilder<EstadoDiarioExecucao> builder)
    {
        builder.ToTable(Table, t =>
        {
            t.HasCheckConstraint("CK_oe_estado_execucoes_tipo", SolicitacaoOeMap.In("tipo", EstadoDiarioTipo.Todos));
            t.HasCheckConstraint("CK_oe_estado_execucoes_situacao", SolicitacaoOeMap.In("situacao", EstadoDiarioSituacao.Todas));
        });

        SolicitacaoOeMap.Id(builder, Table);
        SolicitacaoOeMap.BusinessUnit(builder, Table);

        builder.Property(x => x.Tipo).HasColumnName("tipo").HasColumnType("nvarchar(15)").HasMaxLength(15).IsRequired();
        builder.Property(x => x.Situacao).HasColumnName("situacao").HasColumnType("nvarchar(22)").HasMaxLength(22).IsRequired()
            .HasDefaultValue(EstadoDiarioSituacao.EmAndamento).ValueGeneratedNever();
        builder.Property(x => x.IniciadaEm).HasColumnName("iniciada_em").HasColumnType("datetime2(0)").IsRequired();
        builder.Property(x => x.ConcluidaEm).HasColumnName("concluida_em").HasColumnType("datetime2(0)").IsRequired(false);
        builder.Property(x => x.BaseEm).HasColumnName("base_em").HasColumnType("datetime2(0)").IsRequired(false);
        builder.Property(x => x.EncerradosDesde).HasColumnName("encerrados_desde").HasColumnType("date").IsRequired(false);
        builder.Property(x => x.CiclosEnviados).HasColumnName("ciclos_enviados").HasColumnType("int").IsRequired().HasDefaultValue(0).ValueGeneratedNever();
        builder.Property(x => x.TotalLotes).HasColumnName("total_lotes").HasColumnType("int").IsRequired().HasDefaultValue(0).ValueGeneratedNever();
        builder.Property(x => x.LotesComFalha).HasColumnName("lotes_com_falha").HasColumnType("int").IsRequired().HasDefaultValue(0).ValueGeneratedNever();
        builder.Property(x => x.UsuarioId).HasColumnName("usuario_id").HasColumnType("int").IsRequired(false);
        builder.Property(x => x.Mensagem).HasColumnName("mensagem").HasColumnType("nvarchar(1000)").HasMaxLength(1000).IsRequired(false);
        SolicitacaoOeMap.Timestamps(builder);

        builder.HasIndex(["BusinessUnitId", "IniciadaEm"], "idx_oe_estado_execucoes_bu_iniciada");
        builder.HasIndex(["BusinessUnitId"], "ux_oe_estado_execucoes_em_andamento").IsUnique()
            .HasFilter("[situacao] = N'EM_ANDAMENTO' AND [deleted_at] IS NULL");
        builder.HasIndex(["UsuarioId"], "oe_estado_execucoes_usuario_id_foreign");

        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.UsuarioId)
            .HasConstraintName("oe_estado_execucoes_usuario_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}

/// <summary>
/// Mapeamento de <c>oe_estado_lotes</c> (bloco B15 — ABI-15): os lotes de cada execução, com o evento do lote e a situação da entrega. Índice único da
/// chave de idempotência (execução + lote) e o índice pelo evento (o despachante procura o lote pela entrega).
/// </summary>
public sealed class EstadoDiarioLoteConfig : EntityConfig<EstadoDiarioLote>
{
    public const string Table = "oe_estado_lotes";

    protected override void Map(EntityTypeBuilder<EstadoDiarioLote> builder)
    {
        builder.ToTable(Table, t =>
        {
            t.HasCheckConstraint("CK_oe_estado_lotes_situacao_entrega", SolicitacaoOeMap.In("situacao_entrega", EstadoDiarioEntrega.Todas));
            t.HasCheckConstraint("CK_oe_estado_lotes_lote", "[lote] >= 1 AND [lote] <= [total_lotes]");
        });

        SolicitacaoOeMap.Id(builder, Table);
        SolicitacaoOeMap.BusinessUnit(builder, Table);

        builder.Property(x => x.ExecucaoId).HasColumnName("execucao_id").HasColumnType("int").IsRequired();
        builder.Property(x => x.Lote).HasColumnName("lote").HasColumnType("int").IsRequired();
        builder.Property(x => x.TotalLotes).HasColumnName("total_lotes").HasColumnType("int").IsRequired();
        builder.Property(x => x.EventId).HasColumnName("event_id").HasColumnType("nvarchar(36)").HasMaxLength(36).IsRequired();
        builder.Property(x => x.QuantidadeCiclos).HasColumnName("quantidade_ciclos").HasColumnType("int").IsRequired();
        builder.Property(x => x.CicloIdsJson).HasColumnName("ciclo_ids_json").HasColumnType("nvarchar(max)").IsRequired();
        builder.Property(x => x.SituacaoEntrega).HasColumnName("situacao_entrega").HasColumnType("nvarchar(18)").HasMaxLength(18).IsRequired()
            .HasDefaultValue(EstadoDiarioEntrega.AguardandoEntrega).ValueGeneratedNever();
        SolicitacaoOeMap.Timestamps(builder);

        builder.HasIndex(["ExecucaoId", "Lote"], "ux_oe_estado_lotes_execucao_lote").IsUnique();
        builder.HasIndex(["EventId"], "idx_oe_estado_lotes_evento");
        builder.HasIndex(["BusinessUnitId", "SituacaoEntrega"], "idx_oe_estado_lotes_bu_situacao");

        builder.HasOne<EstadoDiarioExecucao>().WithMany()
            .HasForeignKey(x => x.ExecucaoId)
            .HasConstraintName("oe_estado_lotes_execucao_id_foreign")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
