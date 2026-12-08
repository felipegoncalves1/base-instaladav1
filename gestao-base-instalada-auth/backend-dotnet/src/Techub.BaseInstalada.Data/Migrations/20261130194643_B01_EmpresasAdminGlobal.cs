using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Techub.BaseInstalada.Data.Migrations
{
    /// <summary>
    /// Bloco B01 (Épico 1, EMP.1) — Empresa no modelo do Novo OE e administrador global:
    /// <list type="bullet">
    /// <item><b>AJ-USR-01:</b> <c>users.is_global_admin</c>; só a conta <c>master</c> recebe o privilégio (com o registro na trilha).</item>
    /// <item><b>EMP-01 a EMP-03:</b> colunas da Empresa em <c>business_units</c> (nome com 255, razão social, CNPJ único, descrição, vigência,
    /// administrador, situação e versão). As BUs existentes ficam Ativas.</item>
    /// <item><b>EMP-04:</b> o módulo <c>business_units</c> sai do catálogo de permissões (exclusão lógica do módulo e das linhas dos perfis).</item>
    /// <item><b>EMP-05:</b> a conversão das BUs em empresas — só se o relatório de tamanhos e formatos do código estiver vazio: código em maiúsculas,
    /// Data de Início de Vigência = data de cadastro da BU, Razão Social e CNPJ vazios, nenhum registro ligado à BU alterado, a trilha
    /// <c>conversao_business_unit</c> por empresa e a marca <c>EMPRESAS_CONVERSAO_BU</c> em <c>system_configs</c>. Com algum código no relatório,
    /// nada é convertido: o administrador global corrige o código na edição e aciona a conversão pela Api (<c>POST /api/v1/empresas/conversao</c>).
    /// BUs excluídas logicamente continuam excluídas, fora do relatório e da conversão.</item>
    /// </list>
    /// Caminho da recarga do MySQL: migrations até <c>20261129195149_AddCicloCodigoSequence</c> → ferramenta de carga → esta migration (README).
    /// </summary>
    public partial class B01_EmpresasAdminGlobal : Migration
    {
        /// <summary>Chave de <c>system_configs</c> gravada quando a conversão das BUs roda (valor: data e hora da conversão, horário do servidor).</summary>
        public const string ConversaoConfigKey = "EMPRESAS_CONVERSAO_BU";

        /// <summary>A conta <c>master</c> (login aparado, sem caixa) recebe o privilégio, com a concessão na trilha (sem autor: a migração).</summary>
        public const string MasterAdminGlobalSql = """
            DECLARE @agora datetime2(0) = SYSDATETIME();
            INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                            [old_values], [new_values], [created_at])
            SELECT NULL, NULL, u.[id], N'concessao_admin_global', N'users', u.[id], N'SUCCESS',
                   N'{"is_global_admin":false}', N'{"is_global_admin":true,"origem":"migracao_b01"}', @agora
            FROM [dbo].[users] u
            WHERE LOWER(LTRIM(RTRIM(u.[login]))) = N'master' AND u.[deleted_at] IS NULL AND u.[is_global_admin] = 0;
            UPDATE [dbo].[users] SET [is_global_admin] = 1
            WHERE LOWER(LTRIM(RTRIM([login]))) = N'master' AND [deleted_at] IS NULL;
            """;

        /// <summary>O módulo <c>business_units</c> sai do catálogo (EMP-04): exclusão lógica do módulo e das linhas dos perfis.</summary>
        public const string CatalogoSemBusinessUnitsSql = """
            DECLARE @agora datetime2(0) = SYSDATETIME();
            UPDATE rp SET rp.[deleted_at] = @agora
            FROM [dbo].[role_permissions] rp
            JOIN [dbo].[permissions] p ON p.[id] = rp.[permission_id]
            WHERE p.[module_name] = N'business_units' AND rp.[deleted_at] IS NULL;
            UPDATE [dbo].[permissions] SET [deleted_at] = @agora
            WHERE [module_name] = N'business_units' AND [deleted_at] IS NULL;
            """;

        /// <summary>
        /// Conversão das BUs (EMP-05), as mesmas regras do <c>EmpresaConversaoService</c>: relatório de tamanhos e formatos do código (mais de 10
        /// caracteres, caractere fora de A-Z/a-z/0-9, repetido sem diferenciar maiúsculas) sobre as BUs não excluídas; vazio → trilha por empresa,
        /// código em maiúsculas, início da vigência = data de cadastro (onde estiver vazio) e a marca em <c>system_configs</c>; com registro → nada.
        /// Já convertida (marca presente) → nada.
        /// </summary>
        public const string ConversaoSql = """
            IF NOT EXISTS (SELECT 1 FROM [dbo].[system_configs] WHERE [config_key] = N'EMPRESAS_CONVERSAO_BU')
               AND NOT EXISTS (
                   SELECT 1 FROM [dbo].[business_units] b
                   WHERE b.[deleted_at] IS NULL
                     AND (DATALENGTH(b.[code]) / 2 > 10
                          OR DATALENGTH(b.[code]) = 0
                          OR b.[code] COLLATE Latin1_General_BIN LIKE N'%[^A-Za-z0-9]%'
                          OR EXISTS (SELECT 1 FROM [dbo].[business_units] o
                                     WHERE o.[deleted_at] IS NULL AND o.[id] <> b.[id]
                                       AND UPPER(o.[code]) COLLATE Latin1_General_BIN = UPPER(b.[code]) COLLATE Latin1_General_BIN)))
            BEGIN
                DECLARE @agora datetime2(0) = SYSDATETIME();
                INSERT INTO [dbo].[audit_logs] ([actor_user_id], [business_unit_id], [target_user_id], [action], [entity], [record_id], [result],
                                                [old_values], [new_values], [created_at])
                SELECT NULL, NULL, NULL, N'conversao_business_unit', N'business_units', b.[id], N'SUCCESS',
                       (SELECT b.[code] AS [code], CONVERT(nvarchar(10), b.[data_inicio_vigencia], 23) AS [data_inicio_vigencia], b.[status] AS [status]
                        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                       (SELECT UPPER(b.[code]) AS [code],
                               CONVERT(nvarchar(10), ISNULL(b.[data_inicio_vigencia], CAST(b.[created_at] AS date)), 23) AS [data_inicio_vigencia],
                               b.[status] AS [status]
                        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES),
                       @agora
                FROM [dbo].[business_units] b
                WHERE b.[deleted_at] IS NULL
                  AND (b.[code] COLLATE Latin1_General_BIN <> UPPER(b.[code]) COLLATE Latin1_General_BIN OR b.[data_inicio_vigencia] IS NULL);

                UPDATE [dbo].[business_units]
                SET [code] = UPPER([code]),
                    [data_inicio_vigencia] = ISNULL([data_inicio_vigencia], CAST([created_at] AS date))
                WHERE [deleted_at] IS NULL
                  AND ([code] COLLATE Latin1_General_BIN <> UPPER([code]) COLLATE Latin1_General_BIN OR [data_inicio_vigencia] IS NULL);

                INSERT INTO [dbo].[system_configs] ([config_key], [config_value], [created_at], [updated_at])
                VALUES (N'EMPRESAS_CONVERSAO_BU', CONVERT(nvarchar(19), @agora, 126), @agora, @agora);
            END;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ── AJ-USR-01: privilégio de administrador global ──
            migrationBuilder.AddColumn<bool>(
                name: "is_global_admin",
                table: "users",
                type: "bit",
                nullable: false,
                defaultValue: false)
                .Annotation("Relational:DefaultConstraintName", "DF_users_is_global_admin");

            // ── EMP-01 a EMP-03: a Empresa do Novo OE em business_units ──
            migrationBuilder.AlterColumn<string>(
                name: "name",
                table: "business_units",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);

            migrationBuilder.AddColumn<int>(
                name: "administrador_user_id",
                table: "business_units",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cnpj",
                table: "business_units",
                type: "nvarchar(14)",
                maxLength: 14,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "data_fim_vigencia",
                table: "business_units",
                type: "date",
                nullable: true);

            // Vazia até a conversão (EMP-05), que grava a data de cadastro da BU; obrigatória no cadastro e na edição pela aplicação.
            migrationBuilder.AddColumn<DateTime>(
                name: "data_inicio_vigencia",
                table: "business_units",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "descricao",
                table: "business_units",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "razao_social",
                table: "business_units",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            // As BUs existentes continuam operando: Ativas (EMP-05 — "continua Ativa e operando").
            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "business_units",
                type: "nvarchar(9)",
                maxLength: 9,
                nullable: false,
                defaultValue: "ATIVA")
                .Annotation("Relational:DefaultConstraintName", "DF_business_units_status");

            migrationBuilder.AddColumn<int>(
                name: "version",
                table: "business_units",
                type: "int",
                nullable: false,
                defaultValue: 0)
                .Annotation("Relational:DefaultConstraintName", "DF_business_units_version");

            migrationBuilder.CreateIndex(
                name: "business_units_administrador_user_id_foreign",
                table: "business_units",
                column: "administrador_user_id");

            migrationBuilder.CreateIndex(
                name: "business_units_cnpj_unique",
                table: "business_units",
                column: "cnpj",
                unique: true,
                filter: "[cnpj] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "idx_business_units_status",
                table: "business_units",
                column: "status");

            migrationBuilder.AddCheckConstraint(
                name: "chk_business_units_vigencia",
                table: "business_units",
                sql: "(([data_fim_vigencia] is null) or ([data_inicio_vigencia] is null) or ([data_fim_vigencia] >= [data_inicio_vigencia]))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_business_units_status",
                table: "business_units",
                sql: "[status] IN (N'ATIVA', N'BLOQUEADA', N'INATIVA', N'ENCERRADA')");

            migrationBuilder.AddForeignKey(
                name: "business_units_administrador_user_id_foreign",
                table: "business_units",
                column: "administrador_user_id",
                principalTable: "users",
                principalColumn: "id");

            // ── Dados ──
            migrationBuilder.Sql(MasterAdminGlobalSql);
            migrationBuilder.Sql(CatalogoSemBusinessUnitsSql);
            migrationBuilder.Sql(ConversaoSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Os dados da conversão (códigos em maiúsculas, trilha) e a exclusão lógica do módulo no catálogo não são desfeitos; a marca sai.
            migrationBuilder.Sql("DELETE FROM [dbo].[system_configs] WHERE [config_key] = N'EMPRESAS_CONVERSAO_BU';");

            migrationBuilder.DropForeignKey(
                name: "business_units_administrador_user_id_foreign",
                table: "business_units");

            migrationBuilder.DropIndex(
                name: "business_units_administrador_user_id_foreign",
                table: "business_units");

            migrationBuilder.DropIndex(
                name: "business_units_cnpj_unique",
                table: "business_units");

            migrationBuilder.DropIndex(
                name: "idx_business_units_status",
                table: "business_units");

            migrationBuilder.DropCheckConstraint(
                name: "chk_business_units_vigencia",
                table: "business_units");

            migrationBuilder.DropCheckConstraint(
                name: "CK_business_units_status",
                table: "business_units");

            migrationBuilder.DropColumn(
                name: "is_global_admin",
                table: "users")
                .Annotation("Relational:DefaultConstraintName", "DF_users_is_global_admin");

            migrationBuilder.DropColumn(
                name: "administrador_user_id",
                table: "business_units");

            migrationBuilder.DropColumn(
                name: "cnpj",
                table: "business_units");

            migrationBuilder.DropColumn(
                name: "data_fim_vigencia",
                table: "business_units");

            migrationBuilder.DropColumn(
                name: "data_inicio_vigencia",
                table: "business_units");

            migrationBuilder.DropColumn(
                name: "descricao",
                table: "business_units");

            migrationBuilder.DropColumn(
                name: "razao_social",
                table: "business_units");

            migrationBuilder.DropColumn(
                name: "status",
                table: "business_units")
                .Annotation("Relational:DefaultConstraintName", "DF_business_units_status");

            migrationBuilder.DropColumn(
                name: "version",
                table: "business_units")
                .Annotation("Relational:DefaultConstraintName", "DF_business_units_version");

            migrationBuilder.AlterColumn<string>(
                name: "name",
                table: "business_units",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(255)",
                oldMaxLength: 255);
        }
    }
}
