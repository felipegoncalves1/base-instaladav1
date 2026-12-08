using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Techub.BaseInstalada.Data.Migrations
{
    /// <summary>
    /// Bloco B07 (Épico 4, CLI.2) — Vínculo de Cliente (CLI-04, CLI-05) e inativação/reativação do Cliente (CLI-06):
    /// <list type="bullet">
    /// <item><b>Esquema:</b> a tabela <c>vinculos_clientes</c> (loja, Projeto, Contrato opcional, Vigência Inicial/Final em <c>date</c>, situação
    /// Ativo/Encerrado, a marca "Encerrado antes do início", justificativa até 500, <c>version</c>; FKs NO ACTION; CHECK da situação e de Final ≥ Inicial)
    /// e a tabela <c>vinculos_clientes_cobertura</c> (uma linha por loja com a versão da cobertura dos ciclos — o token das operações simultâneas da
    /// CLI-05). A duplicidade (vigências que se cruzam) é da aplicação: não há índice que a expresse. Nenhum DDL pela aplicação depois.</item>
    /// <item><b>Catálogo de permissões:</b> o módulo novo <c>vinculos_clientes</c> (consultar, incluir, alterar) e o papel Administrador com todas as
    /// ações nele, como o seed próprio do Node para os módulos novos (<c>20260616000001_webhook_permissions_seed.ts</c>), com a concessão na trilha.
    /// Nenhum outro perfil recebe nada (o módulo não entra nas listas do Operador e do Visualizador).</item>
    /// <item><b>Clientes inativados antes da CLI-06:</b> os com exclusão lógica (<c>deleted_at</c>) voltam a aparecer como Inativos (situação
    /// INATIVO, <c>deleted_at</c> nulo), com a trilha <c>conversao_cliente</c>. Nenhuma unicidade depende de <c>deleted_at</c> desde o B06 (os índices
    /// únicos da CLI-01 já valem para excluídos), então a volta não conflita.</item>
    /// </list>
    /// A conversão das Localidades e dos vínculos antigos (<c>cliente_projetos</c>/<c>cliente_contratos</c>) para esta tabela é da CLI-07: as tabelas
    /// antigas continuam como estão. Caminho da recarga do MySQL: migrations até <c>20261129195149_AddCicloCodigoSequence</c> → ferramenta de carga → B01
    /// → B02 → B03 → B04 → B05 → B06 → esta migration (as tabelas novas nascem vazias; a carga não as conhece).
    /// </summary>
    public partial class B07_VinculoCliente : Migration
    {
        /// <summary>O módulo <c>vinculos_clientes</c> no catálogo e o papel Administrador com todas as ações nele (trilha <c>alteracao_papel_permissao</c>).</summary>
        public const string CatalogoVinculosSql = """
            IF NOT EXISTS (SELECT 1 FROM [dbo].[permissions] WHERE [module_name] = N'vinculos_clientes')
                INSERT INTO [dbo].[permissions] ([module_name], [description], [created_at], [updated_at])
                VALUES (N'vinculos_clientes', N'Permissoes de acesso ao modulo vinculos_clientes', SYSDATETIME(), SYSDATETIME());
            ELSE
                UPDATE [dbo].[permissions] SET [deleted_at] = NULL, [updated_at] = SYSDATETIME()
                WHERE [module_name] = N'vinculos_clientes' AND [deleted_at] IS NOT NULL;

            DECLARE @permissao int = (SELECT TOP 1 [id] FROM [dbo].[permissions] WHERE [module_name] = N'vinculos_clientes' ORDER BY [id]);
            DECLARE @administrador bigint = (SELECT TOP 1 [id] FROM [dbo].[roles] WHERE [name] = N'Administrador' AND [deleted_at] IS NULL ORDER BY [id]);
            IF @administrador IS NOT NULL AND @permissao IS NOT NULL
            BEGIN
                IF EXISTS (SELECT 1 FROM [dbo].[role_permissions]
                           WHERE [role_id] = @administrador AND [permission_id] = @permissao AND [deleted_at] IS NULL)
                    UPDATE [dbo].[role_permissions]
                    SET [can_create] = 1, [can_read] = 1, [can_update] = 1, [can_delete] = 1, [updated_at] = SYSDATETIME()
                    WHERE [role_id] = @administrador AND [permission_id] = @permissao AND [deleted_at] IS NULL;
                ELSE
                    INSERT INTO [dbo].[role_permissions] ([role_id], [permission_id], [can_create], [can_read], [can_update], [can_delete], [created_at], [updated_at])
                    VALUES (@administrador, @permissao, 1, 1, 1, 1, SYSDATETIME(), SYSDATETIME());

                INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                                [old_values], [new_values], [created_at])
                VALUES (NULL, NULL, NULL, N'alteracao_papel_permissao', N'role_permissions', CAST(@administrador AS int), N'SUCCESS', NULL,
                        N'{"module_name":"vinculos_clientes","can_create":true,"can_read":true,"can_update":true,"can_delete":true,"origem":"migracao_b07"}',
                        SYSDATETIME());
            END
            """;

        /// <summary>
        /// CLI-06: o cliente inativado antes desta história com exclusão lógica volta a aparecer como Inativo (situação INATIVO, sem <c>deleted_at</c>),
        /// com a trilha <c>conversao_cliente</c> (situação e exclusão anteriores). Idempotente: depois de rodar, não sobra cliente excluído.
        /// </summary>
        public const string InativadosAntesSql = """
            DECLARE @agora datetime2(0) = SYSDATETIME();
            INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                            [old_values], [new_values], [created_at])
            SELECT NULL, c.[business_unit_id], NULL, N'conversao_cliente', N'clientes', c.[id], N'SUCCESS',
                   (SELECT c.[status] AS [status], CONVERT(nvarchar(19), c.[deleted_at], 126) AS [deleted_at]
                    FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                   (SELECT N'INATIVO' AS [status], NULL AS [deleted_at],
                           N'Conversão CLI-06: cliente inativado com exclusão lógica volta à lista como Inativo.' AS [justificativa]
                    FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                   @agora
            FROM [dbo].[clientes] c
            WHERE c.[deleted_at] IS NOT NULL;

            UPDATE [dbo].[clientes]
            SET [status] = N'INATIVO', [deleted_at] = NULL, [version] = [version] + 1, [updated_at] = @agora
            WHERE [deleted_at] IS NOT NULL;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "vinculos_clientes",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    cliente_id = table.Column<int>(type: "int", nullable: false),
                    projeto_id = table.Column<int>(type: "int", nullable: false),
                    contrato_id = table.Column<int>(type: "int", nullable: true),
                    vigencia_inicial = table.Column<DateTime>(type: "date", nullable: false),
                    vigencia_final = table.Column<DateTime>(type: "date", nullable: true),
                    status = table.Column<string>(type: "nvarchar(9)", maxLength: 9, nullable: false, defaultValue: "ATIVO")
                        .Annotation("Relational:DefaultConstraintName", "DF_vinculos_clientes_status"),
                    encerrado_antes_do_inicio = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
                        .Annotation("Relational:DefaultConstraintName", "DF_vinculos_clientes_encerrado_antes_do_inicio"),
                    justificativa = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_vinculos_clientes_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_vinculos_clientes_updated_at"),
                    version = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_vinculos_clientes_version")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vinculos_clientes", x => x.id);
                    table.CheckConstraint("CK_vinculos_clientes_status", "[status] IN (N'ATIVO', N'ENCERRADO')");
                    table.CheckConstraint("CK_vinculos_clientes_vigencia", "[vigencia_final] IS NULL OR [vigencia_final] >= [vigencia_inicial]");
                    table.ForeignKey(
                        name: "vinculos_clientes_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "vinculos_clientes_cliente_id_foreign",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "vinculos_clientes_contrato_id_foreign",
                        column: x => x.contrato_id,
                        principalTable: "contratos",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "vinculos_clientes_projeto_id_foreign",
                        column: x => x.projeto_id,
                        principalTable: "projetos",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "vinculos_clientes_cobertura",
                columns: table => new
                {
                    cliente_id = table.Column<int>(type: "int", nullable: false),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    version = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_vinculos_clientes_cobertura_version"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_vinculos_clientes_cobertura_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_vinculos_clientes_cobertura_updated_at")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vinculos_clientes_cobertura", x => x.cliente_id);
                    table.ForeignKey(
                        name: "vinculos_clientes_cobertura_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "vinculos_clientes_cobertura_cliente_id_foreign",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id");
                });

            migrationBuilder.CreateIndex(
                name: "idx_vinculos_clientes_bu_cliente",
                table: "vinculos_clientes",
                columns: new[] { "business_unit_id", "cliente_id" });

            migrationBuilder.CreateIndex(
                name: "idx_vinculos_clientes_bu_projeto_status",
                table: "vinculos_clientes",
                columns: new[] { "business_unit_id", "projeto_id", "status" });

            migrationBuilder.CreateIndex(
                name: "vinculos_clientes_cliente_id_foreign",
                table: "vinculos_clientes",
                column: "cliente_id");

            migrationBuilder.CreateIndex(
                name: "vinculos_clientes_contrato_id_foreign",
                table: "vinculos_clientes",
                column: "contrato_id");

            migrationBuilder.CreateIndex(
                name: "vinculos_clientes_projeto_id_foreign",
                table: "vinculos_clientes",
                column: "projeto_id");

            migrationBuilder.CreateIndex(
                name: "vinculos_clientes_cobertura_business_unit_id_foreign",
                table: "vinculos_clientes_cobertura",
                column: "business_unit_id");

            migrationBuilder.Sql(CatalogoVinculosSql);
            migrationBuilder.Sql(InativadosAntesSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // O catálogo de permissões e a volta dos clientes inativados não são desfeitos (os dados da trilha continuam).
            migrationBuilder.DropTable(
                name: "vinculos_clientes");

            migrationBuilder.DropTable(
                name: "vinculos_clientes_cobertura");
        }
    }
}
