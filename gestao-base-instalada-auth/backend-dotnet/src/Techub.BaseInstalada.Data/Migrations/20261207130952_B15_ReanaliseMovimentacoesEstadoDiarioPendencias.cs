using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Techub.BaseInstalada.Data.Migrations
{
    /// <summary>
    /// Bloco B15 (Épico 5 — ABI-05, ABI-06, ABI-15 e ABI-16), só esquema: em <c>oe_solicitacoes</c>, o último pedido de correção ao OE (a inconsistência,
    /// o que corrigir, os campos afetados, quem — FK para <c>users</c> — e quando) e o indicador "Nova versão após correção" (ABI-05; a ABI-06 não tem
    /// esquema: usa as operações do B12); <c>oe_estado_execucoes</c> e <c>oe_estado_lotes</c> (ABI-15: as execuções do estado diário, da execução manual e
    /// da carga inicial, uma Em andamento por empresa pelo índice único filtrado, e os lotes com o evento e a entrega — índice único execução + lote, a
    /// chave de idempotência); <c>integracao_pendencias_ciencia</c> (ABI-16: a ciência de cada pendência, uma por empresa, origem e item). Tabelas novas
    /// e colunas novas anuláveis (ou com padrão): os CHECKs valem para todas as linhas, sem WITH NOCHECK, e nada a converter. Sem permissão nova no
    /// catálogo: as histórias usam módulos que já existem (<c>solicitacoes_oe</c>, <c>integracoes</c>, <c>webhook_events</c>, <c>eventos_dominio</c>). Sem
    /// DDL pela aplicação; caminho da recarga do MySQL inalterado (tabelas e colunas que o MySQL não tem).
    /// </summary>
    public partial class B15_ReanaliseMovimentacoesEstadoDiarioPendencias : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "correcao_campos_json",
                table: "oe_solicitacoes",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "correcao_inconsistencia",
                table: "oe_solicitacoes",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "correcao_o_que_corrigir",
                table: "oe_solicitacoes",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "correcao_solicitada_em",
                table: "oe_solicitacoes",
                type: "datetime2(0)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "correcao_solicitada_por",
                table: "oe_solicitacoes",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "nova_versao_apos_correcao",
                table: "oe_solicitacoes",
                type: "bit",
                nullable: false,
                defaultValue: false)
                .Annotation("Relational:DefaultConstraintName", "DF_oe_solicitacoes_nova_versao_apos_correcao");

            migrationBuilder.CreateTable(
                name: "integracao_pendencias_ciencia",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    origem = table.Column<string>(type: "nvarchar(15)", maxLength: 15, nullable: false),
                    referencia_id = table.Column<int>(type: "int", nullable: false),
                    observacao = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    registrada_por = table.Column<int>(type: "int", nullable: false),
                    registrada_em = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_integracao_pendencias_ciencia_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_integracao_pendencias_ciencia_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_integracao_pendencias_ciencia", x => x.id);
                    table.CheckConstraint("CK_integracao_pendencias_ciencia_origem", "[origem] IN (N'ENTREGA', N'EVENTO', N'RECEBIMENTO_OE')");
                    table.ForeignKey(
                        name: "integracao_pendencias_ciencia_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "integracao_pendencias_ciencia_registrada_por_foreign",
                        column: x => x.registrada_por,
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "oe_estado_execucoes",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    tipo = table.Column<string>(type: "nvarchar(15)", maxLength: 15, nullable: false),
                    situacao = table.Column<string>(type: "nvarchar(22)", maxLength: 22, nullable: false, defaultValue: "EM_ANDAMENTO")
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_estado_execucoes_situacao"),
                    iniciada_em = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    concluida_em = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    base_em = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    encerrados_desde = table.Column<DateTime>(type: "date", nullable: true),
                    ciclos_enviados = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_estado_execucoes_ciclos_enviados"),
                    total_lotes = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_estado_execucoes_total_lotes"),
                    lotes_com_falha = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_estado_execucoes_lotes_com_falha"),
                    usuario_id = table.Column<int>(type: "int", nullable: true),
                    mensagem = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_estado_execucoes_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_estado_execucoes_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_oe_estado_execucoes", x => x.id);
                    table.CheckConstraint("CK_oe_estado_execucoes_situacao", "[situacao] IN (N'EM_ANDAMENTO', N'CONCLUIDA', N'CONCLUIDA_COM_FALHAS', N'FALHOU')");
                    table.CheckConstraint("CK_oe_estado_execucoes_tipo", "[tipo] IN (N'DIARIA', N'MANUAL', N'CARGA_INICIAL')");
                    table.ForeignKey(
                        name: "oe_estado_execucoes_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "oe_estado_execucoes_usuario_id_foreign",
                        column: x => x.usuario_id,
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "oe_estado_lotes",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    execucao_id = table.Column<int>(type: "int", nullable: false),
                    lote = table.Column<int>(type: "int", nullable: false),
                    total_lotes = table.Column<int>(type: "int", nullable: false),
                    event_id = table.Column<string>(type: "nvarchar(36)", maxLength: 36, nullable: false),
                    quantidade_ciclos = table.Column<int>(type: "int", nullable: false),
                    ciclo_ids_json = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    situacao_entrega = table.Column<string>(type: "nvarchar(18)", maxLength: 18, nullable: false, defaultValue: "AGUARDANDO_ENTREGA")
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_estado_lotes_situacao_entrega"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_estado_lotes_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_oe_estado_lotes_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_oe_estado_lotes", x => x.id);
                    table.CheckConstraint("CK_oe_estado_lotes_lote", "[lote] >= 1 AND [lote] <= [total_lotes]");
                    table.CheckConstraint("CK_oe_estado_lotes_situacao_entrega", "[situacao_entrega] IN (N'AGUARDANDO_ENTREGA', N'ENTREGUE', N'FALHA_ENTREGA')");
                    table.ForeignKey(
                        name: "oe_estado_lotes_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "oe_estado_lotes_execucao_id_foreign",
                        column: x => x.execucao_id,
                        principalTable: "oe_estado_execucoes",
                        principalColumn: "id");
                });

            migrationBuilder.CreateIndex(
                name: "oe_solicitacoes_correcao_solicitada_por_foreign",
                table: "oe_solicitacoes",
                column: "correcao_solicitada_por");

            migrationBuilder.CreateIndex(
                name: "integracao_pendencias_ciencia_registrada_por_foreign",
                table: "integracao_pendencias_ciencia",
                column: "registrada_por");

            migrationBuilder.CreateIndex(
                name: "ux_integracao_pendencias_ciencia_item",
                table: "integracao_pendencias_ciencia",
                columns: new[] { "business_unit_id", "origem", "referencia_id" },
                unique: true,
                filter: "[deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "idx_oe_estado_execucoes_bu_iniciada",
                table: "oe_estado_execucoes",
                columns: new[] { "business_unit_id", "iniciada_em" });

            migrationBuilder.CreateIndex(
                name: "oe_estado_execucoes_usuario_id_foreign",
                table: "oe_estado_execucoes",
                column: "usuario_id");

            migrationBuilder.CreateIndex(
                name: "ux_oe_estado_execucoes_em_andamento",
                table: "oe_estado_execucoes",
                column: "business_unit_id",
                unique: true,
                filter: "[situacao] = N'EM_ANDAMENTO' AND [deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "idx_oe_estado_lotes_bu_situacao",
                table: "oe_estado_lotes",
                columns: new[] { "business_unit_id", "situacao_entrega" });

            migrationBuilder.CreateIndex(
                name: "idx_oe_estado_lotes_evento",
                table: "oe_estado_lotes",
                column: "event_id");

            migrationBuilder.CreateIndex(
                name: "ux_oe_estado_lotes_execucao_lote",
                table: "oe_estado_lotes",
                columns: new[] { "execucao_id", "lote" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "oe_solicitacoes_correcao_solicitada_por_foreign",
                table: "oe_solicitacoes",
                column: "correcao_solicitada_por",
                principalTable: "users",
                principalColumn: "id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "oe_solicitacoes_correcao_solicitada_por_foreign",
                table: "oe_solicitacoes");

            migrationBuilder.DropTable(
                name: "integracao_pendencias_ciencia");

            migrationBuilder.DropTable(
                name: "oe_estado_lotes");

            migrationBuilder.DropTable(
                name: "oe_estado_execucoes");

            migrationBuilder.DropIndex(
                name: "oe_solicitacoes_correcao_solicitada_por_foreign",
                table: "oe_solicitacoes");

            migrationBuilder.DropColumn(
                name: "correcao_campos_json",
                table: "oe_solicitacoes");

            migrationBuilder.DropColumn(
                name: "correcao_inconsistencia",
                table: "oe_solicitacoes");

            migrationBuilder.DropColumn(
                name: "correcao_o_que_corrigir",
                table: "oe_solicitacoes");

            migrationBuilder.DropColumn(
                name: "correcao_solicitada_em",
                table: "oe_solicitacoes");

            migrationBuilder.DropColumn(
                name: "correcao_solicitada_por",
                table: "oe_solicitacoes");

            migrationBuilder.DropColumn(
                name: "nova_versao_apos_correcao",
                table: "oe_solicitacoes")
                .Annotation("Relational:DefaultConstraintName", "DF_oe_solicitacoes_nova_versao_apos_correcao");
        }
    }
}
