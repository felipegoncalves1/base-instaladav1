using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Techub.BaseInstalada.Data.Migrations
{
    /// <summary>
    /// SEQUENCE do número do código do ciclo (<c>BI-AAAA-NNNNNN</c>, sem reiniciar por ano — ADR-014/ADR-019). Se a tabela já
    /// tiver ciclos (carga feita antes desta migration), a SEQUENCE recomeça no maior sufixo numérico dos códigos "BI-…" + 1.
    /// Carga feita depois: rode <c>docs/carga-ciclo-codigo.sql</c>.
    /// </summary>
    public partial class AddCicloCodigoSequence : Migration
    {
        /// <summary>Reinicia a SEQUENCE no maior sufixo existente + 1 (nada a fazer com a tabela vazia).</summary>
        public const string RestartFromExistingCodesSql = """
            DECLARE @proximo bigint = (
                SELECT ISNULL(MAX(TRY_CAST(CASE WHEN CHARINDEX(N'-', [ciclo_codigo]) > 0
                                                THEN RIGHT([ciclo_codigo], CHARINDEX(N'-', REVERSE([ciclo_codigo])) - 1) END AS bigint)), 0) + 1
                FROM [dbo].[base_instalada_ciclos]
                WHERE [ciclo_codigo] LIKE N'BI-%-%');
            IF @proximo > 1
            BEGIN
                DECLARE @sql nvarchar(200) = N'ALTER SEQUENCE [dbo].[seq_base_instalada_ciclo_codigo] RESTART WITH ' + CAST(@proximo AS nvarchar(20)) + N';';
                EXEC sp_executesql @sql;
            END;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateSequence(
                name: "seq_base_instalada_ciclo_codigo",
                schema: "dbo");

            migrationBuilder.Sql(RestartFromExistingCodesSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropSequence(
                name: "seq_base_instalada_ciclo_codigo",
                schema: "dbo");
        }
    }
}
