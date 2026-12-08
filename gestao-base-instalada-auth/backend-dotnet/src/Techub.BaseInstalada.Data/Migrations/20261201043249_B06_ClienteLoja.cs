using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Techub.BaseInstalada.Data.Migrations
{
    /// <summary>
    /// Bloco B06 (Épico 4, CLI.1) — Cliente (loja) no modelo do Novo OE (CLI-01, CLI-02, CLI-03, CLI-08). Só esquema e catálogo; nenhuma conversão de
    /// dados (a das Localidades e dos vínculos é da CLI-07) e <b>nenhuma regra que dependa dos dados atuais</b> — tudo o que entra no banco cabe em
    /// qualquer base, então a migration nunca falha por dado antigo e nada precisa de DDL depois, pela aplicação:
    /// <list type="bullet">
    /// <item><b>Colunas:</b> Razão Social e Nome Fantasia com 255 (por SQL: aumentar um nvarchar indexado fora de PK não refaz os índices); o endereço em
    /// campos — <c>endereco</c> continua sendo o Endereço (logradouro), e entram <c>numero</c> (10), <c>complemento</c> (100), <c>bairro</c> (100),
    /// <c>cidade</c> (100), <c>uf</c> (2) e <c>cep</c> (9) —, <c>tipo</c> (CHECK com os valores do tipo da Localidade, nulo aceito), o Responsável
    /// (<c>responsavel_nome</c>/<c>_email</c> 150, <c>_telefone</c> 20), <c>origem</c> (INTERNO/INTEGRACAO, padrão INTERNO: os clientes atuais ficam
    /// Interno — CLI-08) e <c>codigo_terceiros_conferido</c> (bit, padrão 0). Todas anuláveis ou com padrão: os clientes atuais não mudam.</item>
    /// <item><b>Unicidade de CNPJ e endereço (CLI-01):</b> sai <c>ux_clientes_bu_cnpj_endereco_active</c> (CNPJ + endereço numa linha, só não
    /// excluídos — recusaria o mesmo CNPJ na mesma rua com outro número) e entra <c>ux_clientes_bu_cnpj_endereco</c> (empresa, CNPJ, logradouro, número,
    /// complemento e CEP, sem caixa e sem acento pela collation; os espaços extras saem na gravação) filtrado por <c>[numero] IS NOT NULL</c>: vale
    /// para todo cliente com o endereço em campos, ativo, inativo ou excluído; o endereço numa linha só (anterior à CLI-01) não é comparável e fica
    /// fora até ser completado na edição ou convertido pela CLI-07. Nenhum cliente atual tem número → o índice nasce sem conflito.</item>
    /// <item><b>Unicidade do Código de Terceiros (CLI-01):</b> <c>ux_clientes_bu_codigo_terceiros</c> (empresa + código) filtrado por
    /// <c>[codigo_terceiros_conferido] = 1</c>: vale para todo código gravado pelas regras da CLI-01 (formato <c>CCCCCC/LL</c> conferido e unicidade
    /// conferida contra todos os clientes, inclusive os códigos antigos, pela aplicação). Os códigos atuais (formato livre, possivelmente repetidos)
    /// ficam fora até serem alterados ou convertidos pela CLI-07, que marca os convertidos depois do relatório sem pendência — só DML.</item>
    /// <item><b>Catálogo de permissões:</b> o módulo <c>clientes</c> (incluir, consultar, alterar e excluir) garantido — já existe; nenhum perfil recebe
    /// permissão nova (as ações que as histórias entregam são as atuais do módulo).</item>
    /// </list>
    /// Caminho da recarga do MySQL: migrations até <c>20261129195149_AddCicloCodigoSequence</c> → ferramenta de carga → B01 → B02 → B03 → B04 → B05 →
    /// esta migration.
    /// </summary>
    public partial class B06_ClienteLoja : Migration
    {
        /// <summary>Razão Social e Nome Fantasia com 255 (CLI-01). Por SQL: o <c>AlterColumn</c> do EF refaria os índices da coluna.</summary>
        public const string TamanhosSql = """
            ALTER TABLE [dbo].[clientes] ALTER COLUMN [razao_social] nvarchar(255) NOT NULL;
            ALTER TABLE [dbo].[clientes] ALTER COLUMN [nome_fantasia] nvarchar(255) NULL;
            """;

        /// <summary>O módulo <c>clientes</c> no catálogo de permissões (já existe: garantido e não excluído), sem conceder a nenhum perfil.</summary>
        public const string CatalogoClientesSql = """
            IF NOT EXISTS (SELECT 1 FROM [dbo].[permissions] WHERE [module_name] = N'clientes')
                INSERT INTO [dbo].[permissions] ([module_name], [description], [created_at], [updated_at])
                VALUES (N'clientes', N'Permissoes de acesso ao modulo clientes', SYSDATETIME(), SYSDATETIME());
            ELSE
                UPDATE [dbo].[permissions] SET [deleted_at] = NULL, [updated_at] = SYSDATETIME()
                WHERE [module_name] = N'clientes' AND [deleted_at] IS NOT NULL;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_clientes_bu_cnpj_endereco_active",
                table: "clientes");

            migrationBuilder.Sql(TamanhosSql);

            migrationBuilder.AddColumn<string>(
                name: "bairro",
                table: "clientes",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cep",
                table: "clientes",
                type: "nvarchar(9)",
                maxLength: 9,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cidade",
                table: "clientes",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "codigo_terceiros_conferido",
                table: "clientes",
                type: "bit",
                nullable: false,
                defaultValue: false)
                .Annotation("Relational:DefaultConstraintName", "DF_clientes_codigo_terceiros_conferido");

            migrationBuilder.AddColumn<string>(
                name: "complemento",
                table: "clientes",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "numero",
                table: "clientes",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "origem",
                table: "clientes",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "INTERNO")
                .Annotation("Relational:DefaultConstraintName", "DF_clientes_origem");

            migrationBuilder.AddColumn<string>(
                name: "responsavel_email",
                table: "clientes",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "responsavel_nome",
                table: "clientes",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "responsavel_telefone",
                table: "clientes",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo",
                table: "clientes",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "uf",
                table: "clientes",
                type: "nvarchar(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_clientes_bu_cnpj_endereco",
                table: "clientes",
                columns: new[] { "business_unit_id", "cnpj", "endereco", "numero", "complemento", "cep" },
                unique: true,
                filter: "[numero] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_clientes_bu_codigo_terceiros",
                table: "clientes",
                columns: new[] { "business_unit_id", "codigo_terceiros" },
                unique: true,
                filter: "[codigo_terceiros_conferido] = 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_clientes_origem",
                table: "clientes",
                sql: "[origem] IN (N'INTERNO', N'INTEGRACAO')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_clientes_tipo",
                table: "clientes",
                sql: "[tipo] IS NULL OR [tipo] IN (N'MATRIZ', N'FILIAL', N'CD', N'LOJA', N'ESCRITORIO', N'UNIDADE', N'OUTRO')");

            migrationBuilder.Sql(CatalogoClientesSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // O módulo no catálogo não é desfeito. Voltar a 200 caracteres falha se já houver Razão Social ou Nome Fantasia maiores (nada é cortado).
            migrationBuilder.DropIndex(
                name: "ux_clientes_bu_cnpj_endereco",
                table: "clientes");

            migrationBuilder.DropIndex(
                name: "ux_clientes_bu_codigo_terceiros",
                table: "clientes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_clientes_origem",
                table: "clientes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_clientes_tipo",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "bairro",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "cep",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "cidade",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "codigo_terceiros_conferido",
                table: "clientes")
                .Annotation("Relational:DefaultConstraintName", "DF_clientes_codigo_terceiros_conferido");

            migrationBuilder.DropColumn(
                name: "complemento",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "numero",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "origem",
                table: "clientes")
                .Annotation("Relational:DefaultConstraintName", "DF_clientes_origem");

            migrationBuilder.DropColumn(
                name: "responsavel_email",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "responsavel_nome",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "responsavel_telefone",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "tipo",
                table: "clientes");

            migrationBuilder.DropColumn(
                name: "uf",
                table: "clientes");

            migrationBuilder.AlterColumn<string>(
                name: "razao_social",
                table: "clientes",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(255)",
                oldMaxLength: 255);

            migrationBuilder.AlterColumn<string>(
                name: "nome_fantasia",
                table: "clientes",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(255)",
                oldMaxLength: 255,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_clientes_bu_cnpj_endereco_active",
                table: "clientes",
                columns: new[] { "business_unit_id", "cnpj", "endereco" },
                unique: true,
                filter: "[deleted_at] IS NULL");
        }
    }
}
