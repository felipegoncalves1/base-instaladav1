using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Techub.BaseInstalada.Data.Migrations
{
    /// <summary>
    /// Bloco B14 (Épico 5, ABI.1 — ABI-03 e ABI-04): a decisão das Solicitações de Conciliação do Novo OE. Só esquema em <c>oe_solicitacoes</c> (as
    /// colunas da decisão, do conflito e da resposta que o B13 já criou continuam): a decisão gravada (<c>decisao</c>, CHECK Confirmada/Recusada — o
    /// conflito Conciliado volta a ela), o estado operacional enviado ao OE (<c>decisao_estado_json</c>), a data da entrega ao OE confirmada pelo
    /// middleware (<c>resposta_entregue_em</c>, com o índice pelo evento da resposta), o resultado da conciliação (versão vigente no OE, campos
    /// divergentes, último resultado aplicado e quando mudou) e a regularização (quem — FK para <c>users</c> —, quando e a justificativa). Colunas novas
    /// e vazias: o CHECK vale para todas as linhas (sem WITH NOCHECK). Dados: a decisão das solicitações já Confirmadas ou Recusadas (nenhuma no
    /// <c>dev</c>: a decisão nasce nesta história). Sem permissão nova no catálogo: <c>solicitacoes_oe</c> alterar já está no módulo do B13 (o
    /// Administrador recebeu todas as ações). Sem DDL pela aplicação; caminho da recarga do MySQL inalterado (tabela que o MySQL não tem).
    /// </summary>
    public partial class B14_DecisaoSolicitacoesOe : Migration
    {
        /// <summary>A decisão das solicitações já decididas antes da coluna existir (idempotente).</summary>
        public const string DecisaoDasDecididasSql = """
            UPDATE [dbo].[oe_solicitacoes] SET [decisao] = [situacao]
            WHERE [decisao] IS NULL AND [situacao] IN (N'CONFIRMADA', N'RECUSADA');
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "conflito_atualizado_em",
                table: "oe_solicitacoes",
                type: "datetime2(0)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "conflito_divergencias_json",
                table: "oe_solicitacoes",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "conflito_resultado_json",
                table: "oe_solicitacoes",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "conflito_versao_oe",
                table: "oe_solicitacoes",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "decisao",
                table: "oe_solicitacoes",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "decisao_estado_json",
                table: "oe_solicitacoes",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "regularizacao_justificativa",
                table: "oe_solicitacoes",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "regularizada_em",
                table: "oe_solicitacoes",
                type: "datetime2(0)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "regularizada_por",
                table: "oe_solicitacoes",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "resposta_entregue_em",
                table: "oe_solicitacoes",
                type: "datetime2(0)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "idx_oe_solicitacoes_resposta_evento",
                table: "oe_solicitacoes",
                column: "resposta_evento_id");

            migrationBuilder.CreateIndex(
                name: "oe_solicitacoes_regularizada_por_foreign",
                table: "oe_solicitacoes",
                column: "regularizada_por");

            migrationBuilder.AddCheckConstraint(
                name: "CK_oe_solicitacoes_decisao",
                table: "oe_solicitacoes",
                sql: "[decisao] IS NULL OR [decisao] IN (N'CONFIRMADA', N'RECUSADA')");

            migrationBuilder.AddForeignKey(
                name: "oe_solicitacoes_regularizada_por_foreign",
                table: "oe_solicitacoes",
                column: "regularizada_por",
                principalTable: "users",
                principalColumn: "id");

            migrationBuilder.Sql(DecisaoDasDecididasSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "oe_solicitacoes_regularizada_por_foreign",
                table: "oe_solicitacoes");

            migrationBuilder.DropIndex(
                name: "idx_oe_solicitacoes_resposta_evento",
                table: "oe_solicitacoes");

            migrationBuilder.DropIndex(
                name: "oe_solicitacoes_regularizada_por_foreign",
                table: "oe_solicitacoes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_oe_solicitacoes_decisao",
                table: "oe_solicitacoes");

            migrationBuilder.DropColumn(
                name: "conflito_atualizado_em",
                table: "oe_solicitacoes");

            migrationBuilder.DropColumn(
                name: "conflito_divergencias_json",
                table: "oe_solicitacoes");

            migrationBuilder.DropColumn(
                name: "conflito_resultado_json",
                table: "oe_solicitacoes");

            migrationBuilder.DropColumn(
                name: "conflito_versao_oe",
                table: "oe_solicitacoes");

            migrationBuilder.DropColumn(
                name: "decisao",
                table: "oe_solicitacoes");

            migrationBuilder.DropColumn(
                name: "decisao_estado_json",
                table: "oe_solicitacoes");

            migrationBuilder.DropColumn(
                name: "regularizacao_justificativa",
                table: "oe_solicitacoes");

            migrationBuilder.DropColumn(
                name: "regularizada_em",
                table: "oe_solicitacoes");

            migrationBuilder.DropColumn(
                name: "regularizada_por",
                table: "oe_solicitacoes");

            migrationBuilder.DropColumn(
                name: "resposta_entregue_em",
                table: "oe_solicitacoes");
        }
    }
}
