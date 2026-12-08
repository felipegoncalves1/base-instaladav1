using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Techub.BaseInstalada.Data.Migrations
{
    /// <summary>
    /// Bloco B04 (Épico 1, EMP.2 — AJ-USR-02, CTX-01 a CTX-06, ADR-031): a sessão do servidor com o contexto de trabalho (<c>user_sessions</c>:
    /// empresa ativa, Projeto ativo e a situação da empresa vista pela sessão) e <c>refresh_tokens.session_id</c>. Só esquema: a tabela nasce vazia
    /// e os refresh tokens anteriores ficam sem sessão (a renovação cria uma). FKs NO ACTION (dois caminhos de cascata até <c>refresh_tokens</c>).
    /// </summary>
    public partial class B04_ContextoSessao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "session_id",
                table: "refresh_tokens",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "user_sessions",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    user_id = table.Column<int>(type: "int", nullable: false),
                    business_unit_id = table.Column<int>(type: "int", nullable: true),
                    projeto_id = table.Column<int>(type: "int", nullable: true),
                    business_unit_status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_sessions", x => x.id);
                    table.ForeignKey(
                        name: "user_sessions_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "user_sessions_projeto_id_foreign",
                        column: x => x.projeto_id,
                        principalTable: "projetos",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "user_sessions_user_id_foreign",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateIndex(
                name: "refresh_tokens_session_id_foreign",
                table: "refresh_tokens",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "user_sessions_business_unit_id_foreign",
                table: "user_sessions",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "user_sessions_projeto_id_foreign",
                table: "user_sessions",
                column: "projeto_id");

            migrationBuilder.CreateIndex(
                name: "user_sessions_user_id_foreign",
                table: "user_sessions",
                column: "user_id");

            migrationBuilder.AddForeignKey(
                name: "refresh_tokens_session_id_foreign",
                table: "refresh_tokens",
                column: "session_id",
                principalTable: "user_sessions",
                principalColumn: "id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "refresh_tokens_session_id_foreign",
                table: "refresh_tokens");

            migrationBuilder.DropTable(
                name: "user_sessions");

            migrationBuilder.DropIndex(
                name: "refresh_tokens_session_id_foreign",
                table: "refresh_tokens");

            migrationBuilder.DropColumn(
                name: "session_id",
                table: "refresh_tokens");
        }
    }
}
