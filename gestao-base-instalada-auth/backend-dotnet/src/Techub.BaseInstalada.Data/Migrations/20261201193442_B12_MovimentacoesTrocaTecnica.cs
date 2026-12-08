using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Techub.BaseInstalada.Data.Migrations
{
    /// <summary>
    /// Bloco B12 (Épico 5 — ABI-08, ABI-09, ABI-17): só esquema, sem conversão de dados e sem permissão nova no catálogo (as operações usam as ações de
    /// <c>base_instalada</c> que já existem).
    /// <list type="bullet">
    /// <item><b>Movimentação do ciclo (ABI-08/ABI-09):</b> <c>base_instalada_ciclos.ciclo_origem_id</c> (FK para o próprio <c>base_instalada_ciclos</c>,
    /// índice), <c>motivo_movimentacao</c> (nvarchar(20), CHECK com Troca de Endereço, devolução com ciclo novo, mudança de Contrato e mudança de Projeto)
    /// e <c>data_saida_localidade_origem</c> (date). As colunas nascem vazias: os ciclos atuais não têm origem (nada é inventado), e o CHECK vale para
    /// todas as linhas sem precisar de WITH NOCHECK.</item>
    /// <item><b>Troca técnica (ABI-17):</b> sem coluna nova — a referência ao ciclo substituído continua em <c>ciclo_substituto_id</c> (no ciclo novo) e o
    /// "Substituído pelo ciclo" é lido ao contrário (o ciclo novo não Cancelado que aponta para ele).</item>
    /// </list>
    /// Caminho da recarga do MySQL inalterado: migrations até <c>20261129195149_AddCicloCodigoSequence</c> → carga → B01 … B11 → esta.
    /// </summary>
    public partial class B12_MovimentacoesTrocaTecnica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ciclo_origem_id",
                table: "base_instalada_ciclos",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "data_saida_localidade_origem",
                table: "base_instalada_ciclos",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "motivo_movimentacao",
                table: "base_instalada_ciclos",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "idx_base_instalada_ciclos_ciclo_origem",
                table: "base_instalada_ciclos",
                column: "ciclo_origem_id");

            migrationBuilder.AddCheckConstraint(
                name: "CK_base_instalada_ciclos_motivo_movimentacao",
                table: "base_instalada_ciclos",
                sql: "[motivo_movimentacao] IN (N'TROCA_ENDERECO', N'DEVOLUCAO_CICLO_NOVO', N'MUDANCA_CONTRATO', N'MUDANCA_PROJETO')");

            migrationBuilder.AddForeignKey(
                name: "base_instalada_ciclos_ciclo_origem_id_foreign",
                table: "base_instalada_ciclos",
                column: "ciclo_origem_id",
                principalTable: "base_instalada_ciclos",
                principalColumn: "id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "base_instalada_ciclos_ciclo_origem_id_foreign",
                table: "base_instalada_ciclos");

            migrationBuilder.DropIndex(
                name: "idx_base_instalada_ciclos_ciclo_origem",
                table: "base_instalada_ciclos");

            migrationBuilder.DropCheckConstraint(
                name: "CK_base_instalada_ciclos_motivo_movimentacao",
                table: "base_instalada_ciclos");

            migrationBuilder.DropColumn(
                name: "ciclo_origem_id",
                table: "base_instalada_ciclos");

            migrationBuilder.DropColumn(
                name: "data_saida_localidade_origem",
                table: "base_instalada_ciclos");

            migrationBuilder.DropColumn(
                name: "motivo_movimentacao",
                table: "base_instalada_ciclos");
        }
    }
}
