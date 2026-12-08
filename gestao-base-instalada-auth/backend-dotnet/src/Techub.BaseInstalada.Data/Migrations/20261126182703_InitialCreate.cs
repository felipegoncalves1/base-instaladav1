using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Techub.BaseInstalada.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "business_units",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    code = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_business_units_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_business_units_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_units", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "email_logs",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    recipient = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    subject = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    template_name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    sent_status = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false),
                    error_message = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    sent_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_email_logs_sent_at")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_email_logs", x => x.id);
                    table.CheckConstraint("CK_email_logs_sent_status", "[sent_status] IN (N'SUCCESS', N'FAILED')");
                });

            migrationBuilder.CreateTable(
                name: "escopo_contratado_itens",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    integration_import_id = table.Column<int>(type: "int", nullable: false),
                    external_item_id = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    cliente_id = table.Column<int>(type: "int", nullable: true),
                    projeto_id = table.Column<int>(type: "int", nullable: true),
                    contrato_id = table.Column<int>(type: "int", nullable: true),
                    localidade_id = table.Column<int>(type: "int", nullable: true),
                    fabricante_id = table.Column<int>(type: "int", nullable: true),
                    tecnologia_id = table.Column<int>(type: "int", nullable: true),
                    tipo_ativo_id = table.Column<int>(type: "int", nullable: true),
                    modelo_ativo_id = table.Column<int>(type: "int", nullable: true),
                    part_number = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    codigo_terceiros_modelo = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    quantidade_contratada = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_escopo_contratado_itens_quantidade_contratada"),
                    quantidade_implantada = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_escopo_contratado_itens_quantidade_implantada"),
                    quantidade_pendente = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_escopo_contratado_itens_quantidade_pendente"),
                    status = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false, defaultValue: "RECEBIDO")
                        .Annotation("Relational:DefaultConstraintName", "DF_escopo_contratado_itens_status"),
                    observacao = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    error_message = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_escopo_contratado_itens_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_escopo_contratado_itens_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_escopo_contratado_itens", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "integration_imports",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    flow_type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    source_system = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    external_id = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    correlation_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    idempotency_key = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false, defaultValue: "RECEBIDO")
                        .Annotation("Relational:DefaultConstraintName", "DF_integration_imports_status"),
                    description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    total_items = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_integration_imports_total_items"),
                    processed_items = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_integration_imports_processed_items"),
                    failed_items = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_integration_imports_failed_items"),
                    requested_by = table.Column<int>(type: "int", nullable: true),
                    received_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    processed_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    raw_payload_json = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    result_json = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_integration_imports_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_integration_imports_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_integration_imports", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "integration_logs",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: true),
                    flow_type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    source_system = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    endpoint = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    method = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    request_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    correlation_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    idempotency_key = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    http_status = table.Column<int>(type: "int", nullable: true),
                    status = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false, defaultValue: "OK")
                        .Annotation("Relational:DefaultConstraintName", "DF_integration_logs_status"),
                    request_summary = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    response_summary = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    error_message = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    started_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    finished_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    duration_ms = table.Column<int>(type: "int", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_integration_logs_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_integration_logs_updated_at")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_integration_logs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "permissions",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    module_name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    description = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_permissions_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_permissions_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_permissions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "roles",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    description = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_roles_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_roles_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roles", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "system_configs",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    config_key = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    config_value = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_system_configs_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_system_configs_updated_at")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_system_configs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    email = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    login = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    password_hash = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    password_salt = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    auth_type = table.Column<string>(type: "nvarchar(5)", maxLength: 5, nullable: false, defaultValue: "local")
                        .Annotation("Relational:DefaultConstraintName", "DF_users_auth_type"),
                    status = table.Column<string>(type: "nvarchar(9)", maxLength: 9, nullable: false, defaultValue: "PENDENTE")
                        .Annotation("Relational:DefaultConstraintName", "DF_users_status"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_users_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_users_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    position = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    department = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    must_change_password = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
                        .Annotation("Relational:DefaultConstraintName", "DF_users_must_change_password")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.id);
                    table.CheckConstraint("CK_users_auth_type", "[auth_type] IN (N'local', N'ad')");
                    table.CheckConstraint("CK_users_status", "[status] IN (N'PENDENTE', N'ATIVO', N'BLOQUEADO', N'INATIVO')");
                });

            migrationBuilder.CreateTable(
                name: "webhook_deliveries",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    subscription_id = table.Column<int>(type: "int", nullable: false),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    domain_event_id = table.Column<int>(type: "int", nullable: false),
                    event_id = table.Column<string>(type: "nvarchar(36)", maxLength: 36, nullable: false),
                    event_type = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    payload_json = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    payload_schema_version = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false, defaultValue: "1.0")
                        .Annotation("Relational:DefaultConstraintName", "DF_webhook_deliveries_payload_schema_version"),
                    status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false, defaultValue: "PENDING")
                        .Annotation("Relational:DefaultConstraintName", "DF_webhook_deliveries_status"),
                    attempts_count = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_webhook_deliveries_attempts_count"),
                    next_retry_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    last_error = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    correlation_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    idempotency_key = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    dispatched_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_webhook_deliveries_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_webhook_deliveries_updated_at")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_webhook_deliveries", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "webhook_delivery_attempts",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    delivery_id = table.Column<int>(type: "int", nullable: false),
                    attempt_number = table.Column<int>(type: "int", nullable: false),
                    request_url = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    request_headers_masked = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    response_status = table.Column<int>(type: "int", nullable: true),
                    response_headers_masked = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    response_body_truncated = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    duration_ms = table.Column<int>(type: "int", nullable: true),
                    retry_after_ms = table.Column<int>(type: "int", nullable: true),
                    error_message = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_webhook_delivery_attempts_created_at")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_webhook_delivery_attempts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "webhook_subscriptions",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    name = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    event_type = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    status_filter = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    filter_json = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    target_url = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    http_method = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false, defaultValue: "POST")
                        .Annotation("Relational:DefaultConstraintName", "DF_webhook_subscriptions_http_method"),
                    headers_json = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    secret_encrypted = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    signature_algorithm = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false, defaultValue: "HMAC-SHA256")
                        .Annotation("Relational:DefaultConstraintName", "DF_webhook_subscriptions_signature_algorithm"),
                    is_active = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                        .Annotation("Relational:DefaultConstraintName", "DF_webhook_subscriptions_is_active"),
                    timeout_ms = table.Column<int>(type: "int", nullable: false, defaultValue: 10000)
                        .Annotation("Relational:DefaultConstraintName", "DF_webhook_subscriptions_timeout_ms"),
                    max_retries = table.Column<int>(type: "int", nullable: false, defaultValue: 5)
                        .Annotation("Relational:DefaultConstraintName", "DF_webhook_subscriptions_max_retries"),
                    retry_strategy_json = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    created_by = table.Column<int>(type: "int", nullable: true),
                    updated_by = table.Column<int>(type: "int", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_webhook_subscriptions_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_webhook_subscriptions_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_webhook_subscriptions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "audit_logs",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    actor_user_id = table.Column<int>(type: "int", nullable: true),
                    business_unit_id = table.Column<int>(type: "int", nullable: true),
                    target_user_id = table.Column<int>(type: "int", nullable: true),
                    action = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    entity = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    record_id = table.Column<int>(type: "int", nullable: true),
                    result = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false),
                    ip_address = table.Column<string>(type: "nvarchar(45)", maxLength: 45, nullable: true),
                    user_agent = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    request_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    correlation_id = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    old_values = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    new_values = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_audit_logs_created_at")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_logs", x => x.id);
                    table.CheckConstraint("CK_audit_logs_new_values_json", "ISJSON([new_values]) = 1");
                    table.CheckConstraint("CK_audit_logs_old_values_json", "ISJSON([old_values]) = 1");
                    table.CheckConstraint("CK_audit_logs_result", "[result] IN (N'SUCCESS', N'ERROR')");
                    table.ForeignKey(
                        name: "audit_logs_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "clientes",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    razao_social = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    nome_fantasia = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    cnpj = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    endereco = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    codigo_terceiros = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    status = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false, defaultValue: "ATIVO")
                        .Annotation("Relational:DefaultConstraintName", "DF_clientes_status"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_clientes_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_clientes_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    version = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_clientes_version"),
                    active_unique_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_clientes", x => x.id);
                    table.CheckConstraint("CK_clientes_status", "[status] IN (N'ATIVO', N'INATIVO')");
                    table.ForeignKey(
                        name: "clientes_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "domain_events",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    event_id = table.Column<string>(type: "nvarchar(36)", maxLength: 36, nullable: false),
                    event_type = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    schema_version = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false, defaultValue: "1.0")
                        .Annotation("Relational:DefaultConstraintName", "DF_domain_events_schema_version"),
                    aggregate_type = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    aggregate_id = table.Column<int>(type: "int", nullable: true),
                    business_unit_id = table.Column<int>(type: "int", nullable: true),
                    cliente_id = table.Column<int>(type: "int", nullable: true),
                    projeto_id = table.Column<int>(type: "int", nullable: true),
                    contrato_id = table.Column<int>(type: "int", nullable: true),
                    ativo_id = table.Column<int>(type: "int", nullable: true),
                    ciclo_id = table.Column<int>(type: "int", nullable: true),
                    localidade_id = table.Column<int>(type: "int", nullable: true),
                    actor_user_id = table.Column<int>(type: "int", nullable: true),
                    actor_type = table.Column<string>(type: "nvarchar(11)", maxLength: 11, nullable: false, defaultValue: "USER")
                        .Annotation("Relational:DefaultConstraintName", "DF_domain_events_actor_type"),
                    source = table.Column<string>(type: "nvarchar(11)", maxLength: 11, nullable: false, defaultValue: "WEB_APP")
                        .Annotation("Relational:DefaultConstraintName", "DF_domain_events_source"),
                    correlation_id = table.Column<string>(type: "nvarchar(36)", maxLength: 36, nullable: true),
                    causation_id = table.Column<string>(type: "nvarchar(36)", maxLength: 36, nullable: true),
                    payload_json = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    metadata_json = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_domain_events_occurred_at"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_domain_events_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_domain_events_updated_at"),
                    processed_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    status = table.Column<string>(type: "nvarchar(9)", maxLength: 9, nullable: false, defaultValue: "RECORDED")
                        .Annotation("Relational:DefaultConstraintName", "DF_domain_events_status"),
                    error_message = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_domain_events", x => x.id);
                    table.CheckConstraint("CK_domain_events_actor_type", "[actor_type] IN (N'USER', N'SYSTEM', N'INTEGRATION', N'JOB')");
                    table.CheckConstraint("CK_domain_events_source", "[source] IN (N'WEB_APP', N'API', N'SYSTEM_JOB', N'IMPORT', N'INTEGRATION')");
                    table.CheckConstraint("CK_domain_events_status", "[status] IN (N'RECORDED', N'PROCESSED', N'IGNORED', N'ERROR')");
                    table.ForeignKey(
                        name: "domain_events_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "fabricantes",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    nome = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    codigo_terceiros = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    status = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false, defaultValue: "ATIVO")
                        .Annotation("Relational:DefaultConstraintName", "DF_fabricantes_status"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_fabricantes_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_fabricantes_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    active_unique_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fabricantes", x => x.id);
                    table.CheckConstraint("CK_fabricantes_status", "[status] IN (N'ATIVO', N'INATIVO')");
                    table.ForeignKey(
                        name: "fabricantes_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "filiais",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    codigo = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    nome = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    codigo_terceiros = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    cnpj = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    inscricao_estadual = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    cidade = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    estado = table.Column<string>(type: "nvarchar(2)", maxLength: 2, nullable: true),
                    status = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false, defaultValue: "ATIVO")
                        .Annotation("Relational:DefaultConstraintName", "DF_filiais_status"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_filiais_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_filiais_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    version = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_filiais_version"),
                    active_unique_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_filiais", x => x.id);
                    table.CheckConstraint("CK_filiais_status", "[status] IN (N'ATIVO', N'INATIVO')");
                    table.ForeignKey(
                        name: "filiais_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "projetos",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    codigo_projeto = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    nome_projeto = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    descricao = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    segmento = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    data_inicio = table.Column<DateTime>(type: "date", nullable: true),
                    data_fim = table.Column<DateTime>(type: "date", nullable: true),
                    status = table.Column<string>(type: "nvarchar(9)", maxLength: 9, nullable: false, defaultValue: "ATIVO")
                        .Annotation("Relational:DefaultConstraintName", "DF_projetos_status"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_projetos_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_projetos_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    version = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_projetos_version"),
                    active_unique_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_projetos", x => x.id);
                    table.CheckConstraint("chk_projetos_data_fim_ge_inicio", "(([data_fim] is null) or ([data_inicio] is null) or ([data_fim] >= [data_inicio]))");
                    table.CheckConstraint("CK_projetos_status", "[status] IN (N'ATIVO', N'INATIVO', N'CONCLUIDO', N'CANCELADO')");
                    table.ForeignKey(
                        name: "projetos_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "tecnologias",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    nome = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    codigo_terceiros = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    status = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false, defaultValue: "ATIVO")
                        .Annotation("Relational:DefaultConstraintName", "DF_tecnologias_status"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_tecnologias_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_tecnologias_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    active_unique_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tecnologias", x => x.id);
                    table.CheckConstraint("CK_tecnologias_status", "[status] IN (N'ATIVO', N'INATIVO')");
                    table.ForeignKey(
                        name: "tecnologias_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "tipos_ativo",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    nome = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    codigo_terceiros = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    status = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false, defaultValue: "ATIVO")
                        .Annotation("Relational:DefaultConstraintName", "DF_tipos_ativo_status"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_tipos_ativo_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_tipos_ativo_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    active_unique_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tipos_ativo", x => x.id);
                    table.CheckConstraint("CK_tipos_ativo_status", "[status] IN (N'ATIVO', N'INATIVO')");
                    table.ForeignKey(
                        name: "tipos_ativo_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "role_permissions",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    role_id = table.Column<long>(type: "bigint", nullable: false),
                    permission_id = table.Column<int>(type: "int", nullable: false),
                    can_create = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
                        .Annotation("Relational:DefaultConstraintName", "DF_role_permissions_can_create"),
                    can_read = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
                        .Annotation("Relational:DefaultConstraintName", "DF_role_permissions_can_read"),
                    can_update = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
                        .Annotation("Relational:DefaultConstraintName", "DF_role_permissions_can_update"),
                    can_delete = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
                        .Annotation("Relational:DefaultConstraintName", "DF_role_permissions_can_delete"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_role_permissions_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_role_permissions_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    active_unique_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_role_permissions", x => x.id);
                    table.ForeignKey(
                        name: "role_permissions_permission_id_foreign",
                        column: x => x.permission_id,
                        principalTable: "permissions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "role_permissions_role_id_foreign",
                        column: x => x.role_id,
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "approval_requests",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    user_id = table.Column<int>(type: "int", nullable: false),
                    status = table.Column<string>(type: "nvarchar(9)", maxLength: 9, nullable: false, defaultValue: "PENDENTE")
                        .Annotation("Relational:DefaultConstraintName", "DF_approval_requests_status"),
                    requested_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_approval_requests_requested_at"),
                    actioned_by = table.Column<int>(type: "int", nullable: true),
                    actioned_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    rejection_reason = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_approval_requests", x => x.id);
                    table.CheckConstraint("CK_approval_requests_status", "[status] IN (N'PENDENTE', N'APROVADO', N'REJEITADO')");
                    table.ForeignKey(
                        name: "approval_requests_actioned_by_foreign",
                        column: x => x.actioned_by,
                        principalTable: "users",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "approval_requests_user_id_foreign",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "attachments",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    entity_type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    entity_id = table.Column<int>(type: "int", nullable: false),
                    category = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    file_name = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    original_file_name = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    mime_type = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    size_bytes = table.Column<int>(type: "int", nullable: false),
                    storage_path = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    file_url = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    checksum = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    uploaded_by = table.Column<int>(type: "int", nullable: false),
                    uploaded_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_attachments_uploaded_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attachments", x => x.id);
                    table.ForeignKey(
                        name: "attachments_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "attachments_uploaded_by_foreign",
                        column: x => x.uploaded_by,
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "password_reset_tokens",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    user_id = table.Column<int>(type: "int", nullable: false),
                    token = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    expires_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    used_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_password_reset_tokens", x => x.id);
                    table.ForeignKey(
                        name: "password_reset_tokens_user_id_foreign",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "refresh_tokens",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    user_id = table.Column<int>(type: "int", nullable: false),
                    token_hash = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    expires_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    ip_address = table.Column<string>(type: "nvarchar(45)", maxLength: 45, nullable: true),
                    user_agent = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_refresh_tokens_created_at")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_refresh_tokens", x => x.id);
                    table.ForeignKey(
                        name: "refresh_tokens_user_id_foreign",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_business_units",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    user_id = table.Column<int>(type: "int", nullable: false),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    role_id = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_business_units_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_business_units_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    active_unique_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_business_units", x => x.id);
                    table.ForeignKey(
                        name: "user_business_units_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "user_business_units_role_id_foreign",
                        column: x => x.role_id,
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "user_business_units_user_id_foreign",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_favorites",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    user_id = table.Column<int>(type: "int", nullable: false),
                    type = table.Column<string>(type: "nvarchar(6)", maxLength: 6, nullable: false, defaultValue: "MENU")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_favorites_type"),
                    key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    label = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    route = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    icon = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    module_name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    sort_order = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_user_favorites_sort_order"),
                    is_active = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                        .Annotation("Relational:DefaultConstraintName", "DF_user_favorites_is_active"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_favorites_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_favorites_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    active_fav_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL AND [is_active] = 1 THEN CAST(1 AS smallint) ELSE NULL END", stored: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_favorites", x => x.id);
                    table.CheckConstraint("CK_user_favorites_type", "[type] IN (N'MENU', N'ACTION', N'FILTER')");
                    table.ForeignKey(
                        name: "user_favorites_user_id_foreign",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_preferences",
                columns: table => new
                {
                    user_id = table.Column<int>(type: "int", nullable: false),
                    menu_layout = table.Column<string>(type: "nvarchar(4)", maxLength: 4, nullable: false, defaultValue: "side")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_preferences_menu_layout"),
                    theme = table.Column<string>(type: "nvarchar(6)", maxLength: 6, nullable: false, defaultValue: "light")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_preferences_theme"),
                    menu_color = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "verde")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_preferences_menu_color"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_preferences_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_preferences_updated_at")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_preferences", x => x.user_id);
                    table.CheckConstraint("CK_user_preferences_menu_layout", "[menu_layout] IN (N'side', N'top')");
                    table.CheckConstraint("CK_user_preferences_theme", "[theme] IN (N'light', N'dark', N'system')");
                    table.ForeignKey(
                        name: "user_preferences_user_id_foreign",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_profile_photos",
                columns: table => new
                {
                    user_id = table.Column<int>(type: "int", nullable: false),
                    mime_type = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    content = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    size_bytes = table.Column<int>(type: "int", nullable: false),
                    version = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_profile_photos_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_profile_photos_updated_at")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_profile_photos", x => x.user_id);
                    table.ForeignKey(
                        name: "user_profile_photos_user_id_foreign",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_saved_filters",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    user_id = table.Column<int>(type: "int", nullable: false),
                    screen_key = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    name_key = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    query = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    is_default = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
                        .Annotation("Relational:DefaultConstraintName", "DF_user_saved_filters_is_default"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_saved_filters_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_saved_filters_updated_at")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_saved_filters", x => x.id);
                    table.ForeignKey(
                        name: "user_saved_filters_user_id_foreign",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_table_preferences",
                columns: table => new
                {
                    user_id = table.Column<int>(type: "int", nullable: false),
                    table_key = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    hidden_columns = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    density = table.Column<string>(type: "nvarchar(11)", maxLength: 11, nullable: false, defaultValue: "comfortable")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_table_preferences_density"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_table_preferences_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_table_preferences_updated_at")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_table_preferences", x => new { x.user_id, x.table_key });
                    table.CheckConstraint("CK_user_table_preferences_density", "[density] IN (N'comfortable', N'compact')");
                    table.ForeignKey(
                        name: "user_table_preferences_user_id_foreign",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "localidades",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    cliente_id = table.Column<int>(type: "int", nullable: false),
                    codigo_localidade = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    nome = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    tipo_localidade = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false, defaultValue: "UNIDADE")
                        .Annotation("Relational:DefaultConstraintName", "DF_localidades_tipo_localidade"),
                    cnpj_unidade = table.Column<string>(type: "nvarchar(18)", maxLength: 18, nullable: true),
                    endereco = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    numero = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    complemento = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    bairro = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    cidade = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    estado = table.Column<string>(type: "nvarchar(2)", maxLength: 2, nullable: true),
                    cep = table.Column<string>(type: "nvarchar(9)", maxLength: 9, nullable: true),
                    responsavel_nome = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    codigo_terceiros = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    responsavel_email = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    responsavel_telefone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    status = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false, defaultValue: "ATIVO")
                        .Annotation("Relational:DefaultConstraintName", "DF_localidades_status"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_localidades_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_localidades_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    version = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_localidades_version"),
                    active_loc_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END", stored: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_localidades", x => x.id);
                    table.CheckConstraint("CK_localidades_status", "[status] IN (N'ATIVO', N'INATIVO')");
                    table.CheckConstraint("CK_localidades_tipo_localidade", "[tipo_localidade] IN (N'MATRIZ', N'FILIAL', N'CD', N'LOJA', N'ESCRITORIO', N'UNIDADE', N'OUTRO')");
                    table.ForeignKey(
                        name: "localidades_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "localidades_cliente_id_foreign",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "cliente_projetos",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    cliente_id = table.Column<int>(type: "int", nullable: false),
                    projeto_id = table.Column<int>(type: "int", nullable: false),
                    ativo = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                        .Annotation("Relational:DefaultConstraintName", "DF_cliente_projetos_ativo"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_cliente_projetos_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_cliente_projetos_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    active_link_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL AND [ativo] = 1 THEN CAST(1 AS smallint) ELSE NULL END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cliente_projetos", x => x.id);
                    table.ForeignKey(
                        name: "cliente_projetos_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "cliente_projetos_cliente_id_foreign",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "cliente_projetos_projeto_id_foreign",
                        column: x => x.projeto_id,
                        principalTable: "projetos",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "contratos",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    projeto_id = table.Column<int>(type: "int", nullable: false),
                    numero_contrato = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    tipo = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false, defaultValue: "CONTRATO")
                        .Annotation("Relational:DefaultConstraintName", "DF_contratos_tipo"),
                    descricao = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    data_inicio = table.Column<DateTime>(type: "date", nullable: true),
                    data_fim = table.Column<DateTime>(type: "date", nullable: true),
                    status = table.Column<string>(type: "nvarchar(9)", maxLength: 9, nullable: false, defaultValue: "ATIVO")
                        .Annotation("Relational:DefaultConstraintName", "DF_contratos_status"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_contratos_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_contratos_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    version = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_contratos_version"),
                    active_unique_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contratos", x => x.id);
                    table.CheckConstraint("chk_contratos_data_fim_ge_inicio", "(([data_fim] is null) or ([data_inicio] is null) or ([data_fim] >= [data_inicio]))");
                    table.CheckConstraint("CK_contratos_status", "[status] IN (N'ATIVO', N'INATIVO', N'ENCERRADO', N'CANCELADO')");
                    table.CheckConstraint("CK_contratos_tipo", "[tipo] IN (N'CONTRATO', N'ADITIVO')");
                    table.ForeignKey(
                        name: "contratos_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "contratos_projeto_id_foreign",
                        column: x => x.projeto_id,
                        principalTable: "projetos",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "user_project_access",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    user_id = table.Column<int>(type: "int", nullable: false),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    projeto_id = table.Column<int>(type: "int", nullable: true),
                    access_type = table.Column<string>(type: "nvarchar(18)", maxLength: 18, nullable: false),
                    ativo = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                        .Annotation("Relational:DefaultConstraintName", "DF_user_project_access_ativo"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_project_access_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_user_project_access_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    active_link_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL AND [ativo] = 1 THEN CAST(1 AS smallint) ELSE NULL END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_project_access", x => x.id);
                    table.CheckConstraint("chk_user_project_access_scope", "((([access_type] = N'GLOBAL_BU') and ([projeto_id] is null)) or (([access_type] = N'PROJECT_RESTRICTED') and ([projeto_id] is not null)))");
                    table.CheckConstraint("CK_user_project_access_access_type", "[access_type] IN (N'GLOBAL_BU', N'PROJECT_RESTRICTED')");
                    table.ForeignKey(
                        name: "user_project_access_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "user_project_access_projeto_id_foreign",
                        column: x => x.projeto_id,
                        principalTable: "projetos",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "user_project_access_user_id_foreign",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "modelos_ativo",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    fabricante_id = table.Column<int>(type: "int", nullable: false),
                    tecnologia_id = table.Column<int>(type: "int", nullable: true),
                    tipo_ativo_id = table.Column<int>(type: "int", nullable: false),
                    nome = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    part_number = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    codigo_terceiros = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    descricao = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    status = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false, defaultValue: "ATIVO")
                        .Annotation("Relational:DefaultConstraintName", "DF_modelos_ativo_status"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_modelos_ativo_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_modelos_ativo_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    active_unique_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_modelos_ativo", x => x.id);
                    table.CheckConstraint("CK_modelos_ativo_status", "[status] IN (N'ATIVO', N'INATIVO')");
                    table.ForeignKey(
                        name: "modelos_ativo_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "modelos_ativo_fabricante_id_foreign",
                        column: x => x.fabricante_id,
                        principalTable: "fabricantes",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "modelos_ativo_tecnologia_id_foreign",
                        column: x => x.tecnologia_id,
                        principalTable: "tecnologias",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "modelos_ativo_tipo_ativo_id_foreign",
                        column: x => x.tipo_ativo_id,
                        principalTable: "tipos_ativo",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "approval_tokens",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    request_id = table.Column<int>(type: "int", nullable: false),
                    token = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    expires_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false),
                    used_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_approval_tokens", x => x.id);
                    table.ForeignKey(
                        name: "approval_tokens_request_id_foreign",
                        column: x => x.request_id,
                        principalTable: "approval_requests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cliente_contratos",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    cliente_id = table.Column<int>(type: "int", nullable: false),
                    contrato_id = table.Column<int>(type: "int", nullable: false),
                    ativo = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                        .Annotation("Relational:DefaultConstraintName", "DF_cliente_contratos_ativo"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_cliente_contratos_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_cliente_contratos_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    active_link_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL AND [ativo] = 1 THEN CAST(1 AS smallint) ELSE NULL END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cliente_contratos", x => x.id);
                    table.ForeignKey(
                        name: "cliente_contratos_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "cliente_contratos_cliente_id_foreign",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "cliente_contratos_contrato_id_foreign",
                        column: x => x.contrato_id,
                        principalTable: "contratos",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "ativos",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    codigo_terceiros = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    descricao = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    numero_serie = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    numero_serie_logico = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    patrimonio = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    fabricante_id = table.Column<int>(type: "int", nullable: true),
                    tecnologia_id = table.Column<int>(type: "int", nullable: true),
                    modelo_id = table.Column<int>(type: "int", nullable: true),
                    tipo_ativo_id = table.Column<int>(type: "int", nullable: true),
                    status = table.Column<string>(type: "nvarchar(13)", maxLength: 13, nullable: false, defaultValue: "ATIVO")
                        .Annotation("Relational:DefaultConstraintName", "DF_ativos_status"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_ativos_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_ativos_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    escopo_contratado_item_id = table.Column<int>(type: "int", nullable: true),
                    integration_import_id = table.Column<int>(type: "int", nullable: true),
                    origem_integracao = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    version = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_ativos_version"),
                    active_unique_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL THEN CAST(1 AS smallint) ELSE NULL END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ativos", x => x.id);
                    table.CheckConstraint("CK_ativos_status", "[status] IN (N'ATIVO', N'BAIXADO', N'INATIVO', N'EM_MANUTENCAO', N'DESCARTADO')");
                    table.ForeignKey(
                        name: "ativos_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "ativos_fabricante_id_foreign",
                        column: x => x.fabricante_id,
                        principalTable: "fabricantes",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "ativos_modelo_id_foreign",
                        column: x => x.modelo_id,
                        principalTable: "modelos_ativo",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "ativos_tecnologia_id_foreign",
                        column: x => x.tecnologia_id,
                        principalTable: "tecnologias",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "ativos_tipo_ativo_id_foreign",
                        column: x => x.tipo_ativo_id,
                        principalTable: "tipos_ativo",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "base_instalada_ciclos",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    ciclo_codigo = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    ativo_id = table.Column<int>(type: "int", nullable: false),
                    cliente_id = table.Column<int>(type: "int", nullable: true),
                    projeto_id = table.Column<int>(type: "int", nullable: true),
                    contrato_id = table.Column<int>(type: "int", nullable: true),
                    localidade_id = table.Column<int>(type: "int", nullable: true),
                    id_pricing = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    numero_serial_logico = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    status = table.Column<string>(type: "nvarchar(21)", maxLength: 21, nullable: false, defaultValue: "PENDENTE")
                        .Annotation("Relational:DefaultConstraintName", "DF_base_instalada_ciclos_status"),
                    status_operacional = table.Column<string>(type: "nvarchar(13)", maxLength: 13, nullable: true),
                    monitoramento = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
                        .Annotation("Relational:DefaultConstraintName", "DF_base_instalada_ciclos_monitoramento"),
                    motivo_monitoramento = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    nf_saida = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    nf_saida_serie = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    filial_saida_id = table.Column<int>(type: "int", nullable: true),
                    data_nf_saida = table.Column<DateTime>(type: "date", nullable: true),
                    chave_acesso_nf_saida = table.Column<string>(type: "nvarchar(44)", maxLength: 44, nullable: true),
                    observacao_fiscal = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    xml_nf = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    nf_devolucao = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    nf_devolucao_numero = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    nf_devolucao_serie = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    nf_devolucao_data_emissao = table.Column<DateTime>(type: "date", nullable: true),
                    nf_devolucao_chave_acesso = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    nf_devolucao_xml = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    nf_devolucao_filial_entrada_id = table.Column<int>(type: "int", nullable: true),
                    nf_devolucao_observacao = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    troca_tecnica = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
                        .Annotation("Relational:DefaultConstraintName", "DF_base_instalada_ciclos_troca_tecnica"),
                    ciclo_substituto_id = table.Column<int>(type: "int", nullable: true),
                    observacao = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    localizacao = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    valor_amortizacao = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: true),
                    parcela_total = table.Column<int>(type: "int", nullable: true),
                    parcela_atual = table.Column<int>(type: "int", nullable: true),
                    saldo_residual = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: true),
                    data_inicio = table.Column<DateTime>(type: "date", nullable: false),
                    data_ativacao = table.Column<DateTime>(type: "date", nullable: true),
                    data_prevista_implantacao = table.Column<DateTime>(type: "date", nullable: true),
                    data_solicitacao_devolucao = table.Column<DateTime>(type: "date", nullable: true),
                    data_devolucao = table.Column<DateTime>(type: "date", nullable: true),
                    data_cancelamento = table.Column<DateTime>(type: "date", nullable: true),
                    data_encerramento = table.Column<DateTime>(type: "date", nullable: true),
                    motivo_devolucao = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    motivo_cancelamento = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    motivo_encerramento = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    justificativa_transicao = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ultimo_status_em = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    ultimo_status_por = table.Column<int>(type: "int", nullable: true),
                    data_fim = table.Column<DateTime>(type: "date", nullable: true),
                    situacao = table.Column<string>(type: "nvarchar(9)", maxLength: 9, nullable: false, defaultValue: "ATIVO")
                        .Annotation("Relational:DefaultConstraintName", "DF_base_instalada_ciclos_situacao"),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_base_instalada_ciclos_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_base_instalada_ciclos_updated_at"),
                    deleted_at = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    escopo_contratado_item_id = table.Column<int>(type: "int", nullable: true),
                    integration_import_id = table.Column<int>(type: "int", nullable: true),
                    origem_integracao = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    version = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                        .Annotation("Relational:DefaultConstraintName", "DF_base_instalada_ciclos_version"),
                    single_active_cycle_key = table.Column<short>(type: "smallint", nullable: true, computedColumnSql: "CASE WHEN [deleted_at] IS NULL AND [situacao] = N'ATIVO' THEN CAST(1 AS smallint) ELSE NULL END", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_base_instalada_ciclos", x => x.id);
                    table.CheckConstraint("chk_base_instalada_data_fim_ge_inicio", "(([data_fim] is null) or ([data_fim] >= [data_inicio]))");
                    table.CheckConstraint("CK_base_instalada_ciclos_situacao", "[situacao] IN (N'ATIVO', N'ENCERRADO')");
                    table.CheckConstraint("CK_base_instalada_ciclos_status", "[status] IN (N'PENDENTE', N'EM_IMPLANTACAO', N'ATIVO', N'EM_PROCESSO_DEVOLUCAO', N'DEVOLVIDO', N'INATIVO', N'CANCELADO', N'ENCERRADO')");
                    table.CheckConstraint("CK_base_instalada_ciclos_status_operacional", "[status_operacional] IN (N'BACKUP', N'EM_MANUTENCAO', N'ALOCADO')");
                    table.ForeignKey(
                        name: "base_instalada_ciclos_ativo_id_foreign",
                        column: x => x.ativo_id,
                        principalTable: "ativos",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "base_instalada_ciclos_business_unit_id_foreign",
                        column: x => x.business_unit_id,
                        principalTable: "business_units",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "base_instalada_ciclos_ciclo_substituto_id_foreign",
                        column: x => x.ciclo_substituto_id,
                        principalTable: "base_instalada_ciclos",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "base_instalada_ciclos_cliente_id_foreign",
                        column: x => x.cliente_id,
                        principalTable: "clientes",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "base_instalada_ciclos_contrato_id_foreign",
                        column: x => x.contrato_id,
                        principalTable: "contratos",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "base_instalada_ciclos_filial_saida_id_foreign",
                        column: x => x.filial_saida_id,
                        principalTable: "filiais",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "base_instalada_ciclos_localidade_id_foreign",
                        column: x => x.localidade_id,
                        principalTable: "localidades",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "base_instalada_ciclos_projeto_id_foreign",
                        column: x => x.projeto_id,
                        principalTable: "projetos",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "ciclo_status_history",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ciclo_id = table.Column<int>(type: "int", nullable: false),
                    business_unit_id = table.Column<int>(type: "int", nullable: false),
                    status_anterior = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    status_novo = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    motivo = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    justificativa = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    changed_by = table.Column<int>(type: "int", nullable: true),
                    changed_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_ciclo_status_history_changed_at"),
                    metadata_json = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_ciclo_status_history_created_at"),
                    updated_at = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSDATETIME()")
                        .Annotation("Relational:DefaultConstraintName", "DF_ciclo_status_history_updated_at")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ciclo_status_history", x => x.id);
                    table.CheckConstraint("CK_ciclo_status_history_metadata_json_json", "ISJSON([metadata_json]) = 1");
                    table.ForeignKey(
                        name: "ciclo_status_history_ciclo_id_foreign",
                        column: x => x.ciclo_id,
                        principalTable: "base_instalada_ciclos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "approval_requests_actioned_by_foreign",
                table: "approval_requests",
                column: "actioned_by");

            migrationBuilder.CreateIndex(
                name: "approval_requests_user_id_foreign",
                table: "approval_requests",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "approval_tokens_request_id_foreign",
                table: "approval_tokens",
                column: "request_id");

            migrationBuilder.CreateIndex(
                name: "approval_tokens_token_unique",
                table: "approval_tokens",
                column: "token",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ativos_fabricante_id_foreign",
                table: "ativos",
                column: "fabricante_id");

            migrationBuilder.CreateIndex(
                name: "ativos_modelo_id_foreign",
                table: "ativos",
                column: "modelo_id");

            migrationBuilder.CreateIndex(
                name: "ativos_tecnologia_id_foreign",
                table: "ativos",
                column: "tecnologia_id");

            migrationBuilder.CreateIndex(
                name: "ativos_tipo_ativo_id_foreign",
                table: "ativos",
                column: "tipo_ativo_id");

            migrationBuilder.CreateIndex(
                name: "idx_ativos_bu",
                table: "ativos",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_ativos_bu_codigo_terceiros",
                table: "ativos",
                columns: new[] { "business_unit_id", "codigo_terceiros" });

            migrationBuilder.CreateIndex(
                name: "idx_ativos_bu_created_at",
                table: "ativos",
                columns: new[] { "business_unit_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "idx_ativos_bu_modelo",
                table: "ativos",
                columns: new[] { "business_unit_id", "modelo_id" });

            migrationBuilder.CreateIndex(
                name: "idx_ativos_bu_numero_serie",
                table: "ativos",
                columns: new[] { "business_unit_id", "numero_serie" });

            migrationBuilder.CreateIndex(
                name: "idx_ativos_bu_numero_serie_logico",
                table: "ativos",
                columns: new[] { "business_unit_id", "numero_serie_logico" });

            migrationBuilder.CreateIndex(
                name: "idx_ativos_bu_patrimonio",
                table: "ativos",
                columns: new[] { "business_unit_id", "patrimonio" });

            migrationBuilder.CreateIndex(
                name: "idx_ativos_bu_status",
                table: "ativos",
                columns: new[] { "business_unit_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_ativos_deleted_at",
                table: "ativos",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "idx_ativos_descricao",
                table: "ativos",
                column: "descricao");

            migrationBuilder.CreateIndex(
                name: "idx_ativos_escopo_item",
                table: "ativos",
                columns: new[] { "business_unit_id", "escopo_contratado_item_id" });

            migrationBuilder.CreateIndex(
                name: "idx_ativos_numero_serie",
                table: "ativos",
                column: "numero_serie");

            migrationBuilder.CreateIndex(
                name: "idx_ativos_numero_serie_logico",
                table: "ativos",
                column: "numero_serie_logico");

            migrationBuilder.CreateIndex(
                name: "idx_ativos_patrimonio",
                table: "ativos",
                column: "patrimonio");

            migrationBuilder.CreateIndex(
                name: "idx_ativos_status",
                table: "ativos",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ux_ativos_bu_numero_serie_active",
                table: "ativos",
                columns: new[] { "business_unit_id", "numero_serie" },
                unique: true,
                filter: "[numero_serie] IS NOT NULL AND [deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_ativos_bu_patrimonio_active",
                table: "ativos",
                columns: new[] { "business_unit_id", "patrimonio" },
                unique: true,
                filter: "[patrimonio] IS NOT NULL AND [deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "attachments_uploaded_by_foreign",
                table: "attachments",
                column: "uploaded_by");

            migrationBuilder.CreateIndex(
                name: "idx_att_bu",
                table: "attachments",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_att_category",
                table: "attachments",
                column: "category");

            migrationBuilder.CreateIndex(
                name: "idx_att_deleted",
                table: "attachments",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "idx_att_entity",
                table: "attachments",
                columns: new[] { "entity_type", "entity_id" });

            migrationBuilder.CreateIndex(
                name: "idx_audit_logs_actor",
                table: "audit_logs",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "idx_audit_logs_bu",
                table: "audit_logs",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_audit_logs_bu_action",
                table: "audit_logs",
                columns: new[] { "business_unit_id", "action" });

            migrationBuilder.CreateIndex(
                name: "idx_audit_logs_bu_correlation",
                table: "audit_logs",
                columns: new[] { "business_unit_id", "correlation_id" });

            migrationBuilder.CreateIndex(
                name: "idx_audit_logs_bu_created_at",
                table: "audit_logs",
                columns: new[] { "business_unit_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "idx_audit_logs_bu_entity",
                table: "audit_logs",
                columns: new[] { "business_unit_id", "entity" });

            migrationBuilder.CreateIndex(
                name: "idx_audit_logs_bu_entity_record",
                table: "audit_logs",
                columns: new[] { "business_unit_id", "entity", "record_id" });

            migrationBuilder.CreateIndex(
                name: "idx_audit_logs_bu_user",
                table: "audit_logs",
                columns: new[] { "business_unit_id", "actor_user_id" });

            migrationBuilder.CreateIndex(
                name: "idx_audit_logs_created_at",
                table: "audit_logs",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "idx_audit_logs_entity_record",
                table: "audit_logs",
                columns: new[] { "entity", "record_id" });

            migrationBuilder.CreateIndex(
                name: "base_instalada_ciclos_ciclo_codigo_unique",
                table: "base_instalada_ciclos",
                column: "ciclo_codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "base_instalada_ciclos_ciclo_substituto_id_foreign",
                table: "base_instalada_ciclos",
                column: "ciclo_substituto_id");

            migrationBuilder.CreateIndex(
                name: "idx_base_instalada_ciclos_ativo",
                table: "base_instalada_ciclos",
                column: "ativo_id");

            migrationBuilder.CreateIndex(
                name: "idx_base_instalada_ciclos_bu",
                table: "base_instalada_ciclos",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_base_instalada_ciclos_cliente",
                table: "base_instalada_ciclos",
                column: "cliente_id");

            migrationBuilder.CreateIndex(
                name: "idx_base_instalada_ciclos_contrato",
                table: "base_instalada_ciclos",
                column: "contrato_id");

            migrationBuilder.CreateIndex(
                name: "idx_base_instalada_ciclos_deleted_at",
                table: "base_instalada_ciclos",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "idx_base_instalada_ciclos_projeto",
                table: "base_instalada_ciclos",
                column: "projeto_id");

            migrationBuilder.CreateIndex(
                name: "idx_base_instalada_ciclos_situacao",
                table: "base_instalada_ciclos",
                column: "situacao");

            migrationBuilder.CreateIndex(
                name: "idx_base_instalada_ciclos_status",
                table: "base_instalada_ciclos",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "idx_base_instalada_ciclos_status_operacional",
                table: "base_instalada_ciclos",
                column: "status_operacional");

            migrationBuilder.CreateIndex(
                name: "idx_bic_chave_acesso",
                table: "base_instalada_ciclos",
                column: "chave_acesso_nf_saida");

            migrationBuilder.CreateIndex(
                name: "idx_bic_ciclo_codigo",
                table: "base_instalada_ciclos",
                column: "ciclo_codigo");

            migrationBuilder.CreateIndex(
                name: "idx_bic_data_inicio",
                table: "base_instalada_ciclos",
                column: "data_inicio");

            migrationBuilder.CreateIndex(
                name: "idx_bic_data_nf_saida",
                table: "base_instalada_ciclos",
                column: "data_nf_saida");

            migrationBuilder.CreateIndex(
                name: "idx_bic_filial_saida_id",
                table: "base_instalada_ciclos",
                column: "filial_saida_id");

            migrationBuilder.CreateIndex(
                name: "idx_bic_nf_saida",
                table: "base_instalada_ciclos",
                column: "nf_saida");

            migrationBuilder.CreateIndex(
                name: "idx_bic_nf_saida_serie",
                table: "base_instalada_ciclos",
                column: "nf_saida_serie");

            migrationBuilder.CreateIndex(
                name: "idx_ciclos_bu_ativo",
                table: "base_instalada_ciclos",
                columns: new[] { "business_unit_id", "ativo_id" });

            migrationBuilder.CreateIndex(
                name: "idx_ciclos_bu_ativo_status",
                table: "base_instalada_ciclos",
                columns: new[] { "business_unit_id", "ativo_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_ciclos_bu_cliente",
                table: "base_instalada_ciclos",
                columns: new[] { "business_unit_id", "cliente_id" });

            migrationBuilder.CreateIndex(
                name: "idx_ciclos_bu_cliente_status",
                table: "base_instalada_ciclos",
                columns: new[] { "business_unit_id", "cliente_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_ciclos_bu_contrato",
                table: "base_instalada_ciclos",
                columns: new[] { "business_unit_id", "contrato_id" });

            migrationBuilder.CreateIndex(
                name: "idx_ciclos_bu_contrato_status",
                table: "base_instalada_ciclos",
                columns: new[] { "business_unit_id", "contrato_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_ciclos_bu_created_at",
                table: "base_instalada_ciclos",
                columns: new[] { "business_unit_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "idx_ciclos_bu_data_fim",
                table: "base_instalada_ciclos",
                columns: new[] { "business_unit_id", "data_fim" });

            migrationBuilder.CreateIndex(
                name: "idx_ciclos_bu_data_inicio",
                table: "base_instalada_ciclos",
                columns: new[] { "business_unit_id", "data_inicio" });

            migrationBuilder.CreateIndex(
                name: "idx_ciclos_bu_integration_import",
                table: "base_instalada_ciclos",
                columns: new[] { "business_unit_id", "integration_import_id" });

            migrationBuilder.CreateIndex(
                name: "idx_ciclos_bu_localidade",
                table: "base_instalada_ciclos",
                columns: new[] { "business_unit_id", "localidade_id" });

            migrationBuilder.CreateIndex(
                name: "idx_ciclos_bu_projeto",
                table: "base_instalada_ciclos",
                columns: new[] { "business_unit_id", "projeto_id" });

            migrationBuilder.CreateIndex(
                name: "idx_ciclos_bu_projeto_status",
                table: "base_instalada_ciclos",
                columns: new[] { "business_unit_id", "projeto_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_ciclos_bu_status",
                table: "base_instalada_ciclos",
                columns: new[] { "business_unit_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_ciclos_escopo_item",
                table: "base_instalada_ciclos",
                columns: new[] { "business_unit_id", "escopo_contratado_item_id" });

            migrationBuilder.CreateIndex(
                name: "idx_ciclos_localidade",
                table: "base_instalada_ciclos",
                column: "localidade_id");

            migrationBuilder.CreateIndex(
                name: "ux_base_instalada_single_active_cycle",
                table: "base_instalada_ciclos",
                column: "ativo_id",
                unique: true,
                filter: "[deleted_at] IS NULL AND [situacao] = N'ATIVO'");

            migrationBuilder.CreateIndex(
                name: "business_units_code_unique",
                table: "business_units",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ciclo_status_history_ciclo_id_foreign",
                table: "ciclo_status_history",
                column: "ciclo_id");

            migrationBuilder.CreateIndex(
                name: "idx_cliente_contratos_bu",
                table: "cliente_contratos",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_cliente_contratos_cliente",
                table: "cliente_contratos",
                column: "cliente_id");

            migrationBuilder.CreateIndex(
                name: "idx_cliente_contratos_contrato",
                table: "cliente_contratos",
                column: "contrato_id");

            migrationBuilder.CreateIndex(
                name: "idx_cliente_contratos_deleted_at",
                table: "cliente_contratos",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "ux_cliente_contratos_active",
                table: "cliente_contratos",
                columns: new[] { "business_unit_id", "cliente_id", "contrato_id" },
                unique: true,
                filter: "[deleted_at] IS NULL AND [ativo] = 1");

            migrationBuilder.CreateIndex(
                name: "idx_cliente_projetos_bu",
                table: "cliente_projetos",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_cliente_projetos_cliente",
                table: "cliente_projetos",
                column: "cliente_id");

            migrationBuilder.CreateIndex(
                name: "idx_cliente_projetos_deleted_at",
                table: "cliente_projetos",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "idx_cliente_projetos_projeto",
                table: "cliente_projetos",
                column: "projeto_id");

            migrationBuilder.CreateIndex(
                name: "idx_cp_bu_ativo",
                table: "cliente_projetos",
                columns: new[] { "business_unit_id", "ativo" });

            migrationBuilder.CreateIndex(
                name: "idx_cp_bu_cliente",
                table: "cliente_projetos",
                columns: new[] { "business_unit_id", "cliente_id" });

            migrationBuilder.CreateIndex(
                name: "idx_cp_bu_projeto",
                table: "cliente_projetos",
                columns: new[] { "business_unit_id", "projeto_id" });

            migrationBuilder.CreateIndex(
                name: "ux_cliente_projetos_active",
                table: "cliente_projetos",
                columns: new[] { "business_unit_id", "cliente_id", "projeto_id" },
                unique: true,
                filter: "[deleted_at] IS NULL AND [ativo] = 1");

            migrationBuilder.CreateIndex(
                name: "idx_clientes_bu",
                table: "clientes",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_clientes_bu_cnpj",
                table: "clientes",
                columns: new[] { "business_unit_id", "cnpj" });

            migrationBuilder.CreateIndex(
                name: "idx_clientes_bu_codigo_terceiros",
                table: "clientes",
                columns: new[] { "business_unit_id", "codigo_terceiros" });

            migrationBuilder.CreateIndex(
                name: "idx_clientes_bu_razao_social",
                table: "clientes",
                columns: new[] { "business_unit_id", "razao_social" });

            migrationBuilder.CreateIndex(
                name: "idx_clientes_bu_status",
                table: "clientes",
                columns: new[] { "business_unit_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_clientes_cnpj",
                table: "clientes",
                column: "cnpj");

            migrationBuilder.CreateIndex(
                name: "idx_clientes_deleted_at",
                table: "clientes",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "idx_clientes_razao_social",
                table: "clientes",
                column: "razao_social");

            migrationBuilder.CreateIndex(
                name: "idx_clientes_status",
                table: "clientes",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ux_clientes_bu_cnpj_endereco_active",
                table: "clientes",
                columns: new[] { "business_unit_id", "cnpj", "endereco" },
                unique: true,
                filter: "[deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "idx_contratos_bu",
                table: "contratos",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_contratos_bu_data_fim",
                table: "contratos",
                columns: new[] { "business_unit_id", "data_fim" });

            migrationBuilder.CreateIndex(
                name: "idx_contratos_bu_data_inicio",
                table: "contratos",
                columns: new[] { "business_unit_id", "data_inicio" });

            migrationBuilder.CreateIndex(
                name: "idx_contratos_bu_numero",
                table: "contratos",
                columns: new[] { "business_unit_id", "numero_contrato" });

            migrationBuilder.CreateIndex(
                name: "idx_contratos_bu_projeto",
                table: "contratos",
                columns: new[] { "business_unit_id", "projeto_id" });

            migrationBuilder.CreateIndex(
                name: "idx_contratos_bu_status",
                table: "contratos",
                columns: new[] { "business_unit_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_contratos_bu_tipo",
                table: "contratos",
                columns: new[] { "business_unit_id", "tipo" });

            migrationBuilder.CreateIndex(
                name: "idx_contratos_deleted_at",
                table: "contratos",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "idx_contratos_numero",
                table: "contratos",
                column: "numero_contrato");

            migrationBuilder.CreateIndex(
                name: "idx_contratos_projeto",
                table: "contratos",
                column: "projeto_id");

            migrationBuilder.CreateIndex(
                name: "idx_contratos_status",
                table: "contratos",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ux_contratos_bu_projeto_numero_active",
                table: "contratos",
                columns: new[] { "business_unit_id", "projeto_id", "numero_contrato" },
                unique: true,
                filter: "[deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "idx_de_actor",
                table: "domain_events",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "idx_de_aggregate",
                table: "domain_events",
                columns: new[] { "aggregate_type", "aggregate_id" });

            migrationBuilder.CreateIndex(
                name: "idx_de_ativo",
                table: "domain_events",
                column: "ativo_id");

            migrationBuilder.CreateIndex(
                name: "idx_de_bu",
                table: "domain_events",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_de_bu_aggregate",
                table: "domain_events",
                columns: new[] { "business_unit_id", "aggregate_type", "aggregate_id" });

            migrationBuilder.CreateIndex(
                name: "idx_de_bu_correlation",
                table: "domain_events",
                columns: new[] { "business_unit_id", "correlation_id" });

            migrationBuilder.CreateIndex(
                name: "idx_de_bu_created_at",
                table: "domain_events",
                columns: new[] { "business_unit_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "idx_de_bu_event_type",
                table: "domain_events",
                columns: new[] { "business_unit_id", "event_type" });

            migrationBuilder.CreateIndex(
                name: "idx_de_ciclo",
                table: "domain_events",
                column: "ciclo_id");

            migrationBuilder.CreateIndex(
                name: "idx_de_contrato",
                table: "domain_events",
                column: "contrato_id");

            migrationBuilder.CreateIndex(
                name: "idx_de_correlation",
                table: "domain_events",
                column: "correlation_id");

            migrationBuilder.CreateIndex(
                name: "idx_de_event_type",
                table: "domain_events",
                column: "event_type");

            migrationBuilder.CreateIndex(
                name: "idx_de_localidade",
                table: "domain_events",
                column: "localidade_id");

            migrationBuilder.CreateIndex(
                name: "idx_de_occurred",
                table: "domain_events",
                column: "occurred_at");

            migrationBuilder.CreateIndex(
                name: "idx_de_projeto",
                table: "domain_events",
                column: "projeto_id");

            migrationBuilder.CreateIndex(
                name: "idx_de_status",
                table: "domain_events",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ux_domain_events_event_id",
                table: "domain_events",
                column: "event_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_esc_bu_cliente",
                table: "escopo_contratado_itens",
                columns: new[] { "business_unit_id", "cliente_id" });

            migrationBuilder.CreateIndex(
                name: "idx_esc_bu_contrato",
                table: "escopo_contratado_itens",
                columns: new[] { "business_unit_id", "contrato_id" });

            migrationBuilder.CreateIndex(
                name: "idx_esc_bu_import",
                table: "escopo_contratado_itens",
                columns: new[] { "business_unit_id", "integration_import_id" });

            migrationBuilder.CreateIndex(
                name: "idx_esc_bu_localidade",
                table: "escopo_contratado_itens",
                columns: new[] { "business_unit_id", "localidade_id" });

            migrationBuilder.CreateIndex(
                name: "idx_esc_bu_modelo",
                table: "escopo_contratado_itens",
                columns: new[] { "business_unit_id", "modelo_ativo_id" });

            migrationBuilder.CreateIndex(
                name: "idx_esc_bu_proj_status",
                table: "escopo_contratado_itens",
                columns: new[] { "business_unit_id", "projeto_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_esc_bu_status",
                table: "escopo_contratado_itens",
                columns: new[] { "business_unit_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_esc_import_ext_item",
                table: "escopo_contratado_itens",
                columns: new[] { "integration_import_id", "external_item_id" });

            migrationBuilder.CreateIndex(
                name: "idx_esc_modelo",
                table: "escopo_contratado_itens",
                column: "modelo_ativo_id");

            migrationBuilder.CreateIndex(
                name: "idx_fabricantes_bu",
                table: "fabricantes",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_fabricantes_bu_codigo_terceiros",
                table: "fabricantes",
                columns: new[] { "business_unit_id", "codigo_terceiros" });

            migrationBuilder.CreateIndex(
                name: "idx_fabricantes_bu_nome",
                table: "fabricantes",
                columns: new[] { "business_unit_id", "nome" });

            migrationBuilder.CreateIndex(
                name: "idx_fabricantes_codigo_terceiros",
                table: "fabricantes",
                column: "codigo_terceiros");

            migrationBuilder.CreateIndex(
                name: "idx_fabricantes_deleted_at",
                table: "fabricantes",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "idx_fabricantes_status",
                table: "fabricantes",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ux_fabricantes_bu_nome_active",
                table: "fabricantes",
                columns: new[] { "business_unit_id", "nome" },
                unique: true,
                filter: "[deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "idx_filiais_bu_status",
                table: "filiais",
                columns: new[] { "business_unit_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_filiais_deleted_at",
                table: "filiais",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "ux_filiais_bu_codigo",
                table: "filiais",
                columns: new[] { "business_unit_id", "codigo" },
                unique: true,
                filter: "[deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "idx_imports_bu",
                table: "integration_imports",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_imports_bu_created_at",
                table: "integration_imports",
                columns: new[] { "business_unit_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "idx_imports_bu_flow_status",
                table: "integration_imports",
                columns: new[] { "business_unit_id", "flow_type", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_imports_bu_requested_by",
                table: "integration_imports",
                columns: new[] { "business_unit_id", "requested_by" });

            migrationBuilder.CreateIndex(
                name: "idx_imports_bu_status",
                table: "integration_imports",
                columns: new[] { "business_unit_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_imports_idempotency",
                table: "integration_imports",
                column: "idempotency_key");

            migrationBuilder.CreateIndex(
                name: "idx_imports_source_external",
                table: "integration_imports",
                columns: new[] { "source_system", "external_id" });

            migrationBuilder.CreateIndex(
                name: "idx_intlog_bu",
                table: "integration_logs",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_intlog_bu_correlation",
                table: "integration_logs",
                columns: new[] { "business_unit_id", "correlation_id" });

            migrationBuilder.CreateIndex(
                name: "idx_intlog_bu_created_at",
                table: "integration_logs",
                columns: new[] { "business_unit_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "idx_intlog_bu_flow",
                table: "integration_logs",
                columns: new[] { "business_unit_id", "flow_type" });

            migrationBuilder.CreateIndex(
                name: "idx_intlog_bu_status",
                table: "integration_logs",
                columns: new[] { "business_unit_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_intlog_started",
                table: "integration_logs",
                column: "started_at");

            migrationBuilder.CreateIndex(
                name: "idx_localidades_bu",
                table: "localidades",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_localidades_bu_cidade_estado",
                table: "localidades",
                columns: new[] { "business_unit_id", "cidade", "estado" });

            migrationBuilder.CreateIndex(
                name: "idx_localidades_bu_cliente",
                table: "localidades",
                columns: new[] { "business_unit_id", "cliente_id" });

            migrationBuilder.CreateIndex(
                name: "idx_localidades_bu_codigo",
                table: "localidades",
                columns: new[] { "business_unit_id", "codigo_localidade" });

            migrationBuilder.CreateIndex(
                name: "idx_localidades_bu_codigo_terceiros",
                table: "localidades",
                columns: new[] { "business_unit_id", "codigo_terceiros" });

            migrationBuilder.CreateIndex(
                name: "idx_localidades_bu_status",
                table: "localidades",
                columns: new[] { "business_unit_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_localidades_cidade",
                table: "localidades",
                column: "cidade");

            migrationBuilder.CreateIndex(
                name: "idx_localidades_cliente",
                table: "localidades",
                column: "cliente_id");

            migrationBuilder.CreateIndex(
                name: "idx_localidades_codigo_terceiros",
                table: "localidades",
                columns: new[] { "business_unit_id", "codigo_terceiros" });

            migrationBuilder.CreateIndex(
                name: "idx_localidades_deleted",
                table: "localidades",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "idx_localidades_estado",
                table: "localidades",
                column: "estado");

            migrationBuilder.CreateIndex(
                name: "idx_localidades_status",
                table: "localidades",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ux_localidades_codigo_cliente_bu",
                table: "localidades",
                columns: new[] { "business_unit_id", "cliente_id", "codigo_localidade" },
                unique: true,
                filter: "[codigo_localidade] IS NOT NULL AND [deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "idx_modelos_ativo_bu",
                table: "modelos_ativo",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_modelos_ativo_codigo_terceiros",
                table: "modelos_ativo",
                column: "codigo_terceiros");

            migrationBuilder.CreateIndex(
                name: "idx_modelos_ativo_deleted_at",
                table: "modelos_ativo",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "idx_modelos_ativo_fabricante",
                table: "modelos_ativo",
                column: "fabricante_id");

            migrationBuilder.CreateIndex(
                name: "idx_modelos_ativo_part_number",
                table: "modelos_ativo",
                column: "part_number");

            migrationBuilder.CreateIndex(
                name: "idx_modelos_ativo_status",
                table: "modelos_ativo",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "idx_modelos_ativo_tecnologia",
                table: "modelos_ativo",
                column: "tecnologia_id");

            migrationBuilder.CreateIndex(
                name: "idx_modelos_ativo_tipo",
                table: "modelos_ativo",
                column: "tipo_ativo_id");

            migrationBuilder.CreateIndex(
                name: "idx_modelos_bu_codigo_terceiros",
                table: "modelos_ativo",
                columns: new[] { "business_unit_id", "codigo_terceiros" });

            migrationBuilder.CreateIndex(
                name: "idx_modelos_bu_fabricante",
                table: "modelos_ativo",
                columns: new[] { "business_unit_id", "fabricante_id" });

            migrationBuilder.CreateIndex(
                name: "idx_modelos_bu_nome",
                table: "modelos_ativo",
                columns: new[] { "business_unit_id", "nome" });

            migrationBuilder.CreateIndex(
                name: "idx_modelos_bu_part_number",
                table: "modelos_ativo",
                columns: new[] { "business_unit_id", "part_number" });

            migrationBuilder.CreateIndex(
                name: "idx_modelos_bu_tecnologia",
                table: "modelos_ativo",
                columns: new[] { "business_unit_id", "tecnologia_id" });

            migrationBuilder.CreateIndex(
                name: "idx_modelos_bu_tipo",
                table: "modelos_ativo",
                columns: new[] { "business_unit_id", "tipo_ativo_id" });

            migrationBuilder.CreateIndex(
                name: "ux_modelos_ativo_bu_nome_active",
                table: "modelos_ativo",
                columns: new[] { "business_unit_id", "nome" },
                unique: true,
                filter: "[deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "password_reset_tokens_token_unique",
                table: "password_reset_tokens",
                column: "token",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "password_reset_tokens_user_id_foreign",
                table: "password_reset_tokens",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "permissions_module_name_unique",
                table: "permissions",
                column: "module_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_projetos_bu",
                table: "projetos",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_projetos_bu_codigo_projeto",
                table: "projetos",
                columns: new[] { "business_unit_id", "codigo_projeto" });

            migrationBuilder.CreateIndex(
                name: "idx_projetos_bu_data_inicio",
                table: "projetos",
                columns: new[] { "business_unit_id", "data_inicio" });

            migrationBuilder.CreateIndex(
                name: "idx_projetos_bu_nome",
                table: "projetos",
                columns: new[] { "business_unit_id", "nome_projeto" });

            migrationBuilder.CreateIndex(
                name: "idx_projetos_bu_status",
                table: "projetos",
                columns: new[] { "business_unit_id", "status" });

            migrationBuilder.CreateIndex(
                name: "idx_projetos_codigo",
                table: "projetos",
                column: "codigo_projeto");

            migrationBuilder.CreateIndex(
                name: "idx_projetos_deleted_at",
                table: "projetos",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "idx_projetos_nome",
                table: "projetos",
                column: "nome_projeto");

            migrationBuilder.CreateIndex(
                name: "idx_projetos_status",
                table: "projetos",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ux_projetos_bu_codigo_active",
                table: "projetos",
                columns: new[] { "business_unit_id", "codigo_projeto" },
                unique: true,
                filter: "[deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "refresh_tokens_token_hash_unique",
                table: "refresh_tokens",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "refresh_tokens_user_id_foreign",
                table: "refresh_tokens",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "role_permissions_permission_id_foreign",
                table: "role_permissions",
                column: "permission_id");

            migrationBuilder.CreateIndex(
                name: "ux_role_permissions_role_permission_active",
                table: "role_permissions",
                columns: new[] { "role_id", "permission_id" },
                unique: true,
                filter: "[deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "roles_name_unique",
                table: "roles",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "system_configs_config_key_unique",
                table: "system_configs",
                column: "config_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_tecnologias_bu",
                table: "tecnologias",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_tecnologias_bu_codigo_terceiros",
                table: "tecnologias",
                columns: new[] { "business_unit_id", "codigo_terceiros" });

            migrationBuilder.CreateIndex(
                name: "idx_tecnologias_bu_nome",
                table: "tecnologias",
                columns: new[] { "business_unit_id", "nome" });

            migrationBuilder.CreateIndex(
                name: "idx_tecnologias_codigo_terceiros",
                table: "tecnologias",
                column: "codigo_terceiros");

            migrationBuilder.CreateIndex(
                name: "idx_tecnologias_deleted_at",
                table: "tecnologias",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "idx_tecnologias_status",
                table: "tecnologias",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ux_tecnologias_bu_nome_active",
                table: "tecnologias",
                columns: new[] { "business_unit_id", "nome" },
                unique: true,
                filter: "[deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "idx_tipos_ativo_bu",
                table: "tipos_ativo",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_tipos_ativo_bu_codigo_terceiros",
                table: "tipos_ativo",
                columns: new[] { "business_unit_id", "codigo_terceiros" });

            migrationBuilder.CreateIndex(
                name: "idx_tipos_ativo_bu_nome",
                table: "tipos_ativo",
                columns: new[] { "business_unit_id", "nome" });

            migrationBuilder.CreateIndex(
                name: "idx_tipos_ativo_codigo_terceiros",
                table: "tipos_ativo",
                column: "codigo_terceiros");

            migrationBuilder.CreateIndex(
                name: "idx_tipos_ativo_deleted_at",
                table: "tipos_ativo",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "idx_tipos_ativo_status",
                table: "tipos_ativo",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ux_tipos_ativo_bu_nome_active",
                table: "tipos_ativo",
                columns: new[] { "business_unit_id", "nome" },
                unique: true,
                filter: "[deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "user_business_units_business_unit_id_foreign",
                table: "user_business_units",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "user_business_units_role_id_foreign",
                table: "user_business_units",
                column: "role_id");

            migrationBuilder.CreateIndex(
                name: "ux_user_business_units_user_bu_active",
                table: "user_business_units",
                columns: new[] { "user_id", "business_unit_id" },
                unique: true,
                filter: "[deleted_at] IS NULL");

            migrationBuilder.CreateIndex(
                name: "idx_user_favorites_lookup",
                table: "user_favorites",
                columns: new[] { "user_id", "type", "key" });

            migrationBuilder.CreateIndex(
                name: "idx_user_favorites_user",
                table: "user_favorites",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ux_user_favorites_active",
                table: "user_favorites",
                columns: new[] { "user_id", "type", "key" },
                unique: true,
                filter: "[deleted_at] IS NULL AND [is_active] = 1");

            migrationBuilder.CreateIndex(
                name: "idx_user_project_access_access_type",
                table: "user_project_access",
                column: "access_type");

            migrationBuilder.CreateIndex(
                name: "idx_user_project_access_bu",
                table: "user_project_access",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_user_project_access_deleted_at",
                table: "user_project_access",
                column: "deleted_at");

            migrationBuilder.CreateIndex(
                name: "idx_user_project_access_projeto",
                table: "user_project_access",
                column: "projeto_id");

            migrationBuilder.CreateIndex(
                name: "idx_user_project_access_user",
                table: "user_project_access",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ux_user_project_access_active",
                table: "user_project_access",
                columns: new[] { "user_id", "business_unit_id", "projeto_id", "access_type" },
                unique: true,
                filter: "[projeto_id] IS NOT NULL AND [deleted_at] IS NULL AND [ativo] = 1");

            migrationBuilder.CreateIndex(
                name: "idx_saved_filters_user_screen",
                table: "user_saved_filters",
                columns: new[] { "user_id", "screen_key" });

            migrationBuilder.CreateIndex(
                name: "uq_saved_filters_user_screen_name",
                table: "user_saved_filters",
                columns: new[] { "user_id", "screen_key", "name_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "users_email_unique",
                table: "users",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "users_login_unique",
                table: "users",
                column: "login",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_wdel_bu",
                table: "webhook_deliveries",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_wdel_event_id",
                table: "webhook_deliveries",
                column: "event_id");

            migrationBuilder.CreateIndex(
                name: "idx_wdel_event_type",
                table: "webhook_deliveries",
                column: "event_type");

            migrationBuilder.CreateIndex(
                name: "idx_wdel_idempotency",
                table: "webhook_deliveries",
                column: "idempotency_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_wdel_next_retry",
                table: "webhook_deliveries",
                column: "next_retry_at");

            migrationBuilder.CreateIndex(
                name: "idx_wdel_status",
                table: "webhook_deliveries",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "idx_wdel_subscription",
                table: "webhook_deliveries",
                column: "subscription_id");

            migrationBuilder.CreateIndex(
                name: "idx_watt_delivery_attempt",
                table: "webhook_delivery_attempts",
                columns: new[] { "delivery_id", "attempt_number" });

            migrationBuilder.CreateIndex(
                name: "idx_watt_delivery_id",
                table: "webhook_delivery_attempts",
                column: "delivery_id");

            migrationBuilder.CreateIndex(
                name: "idx_wsub_bu",
                table: "webhook_subscriptions",
                column: "business_unit_id");

            migrationBuilder.CreateIndex(
                name: "idx_wsub_bu_event_active",
                table: "webhook_subscriptions",
                columns: new[] { "business_unit_id", "event_type", "is_active" });

            migrationBuilder.CreateIndex(
                name: "idx_wsub_event_type",
                table: "webhook_subscriptions",
                column: "event_type");

            migrationBuilder.CreateIndex(
                name: "idx_wsub_is_active",
                table: "webhook_subscriptions",
                column: "is_active");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "approval_tokens");

            migrationBuilder.DropTable(
                name: "attachments");

            migrationBuilder.DropTable(
                name: "audit_logs");

            migrationBuilder.DropTable(
                name: "ciclo_status_history");

            migrationBuilder.DropTable(
                name: "cliente_contratos");

            migrationBuilder.DropTable(
                name: "cliente_projetos");

            migrationBuilder.DropTable(
                name: "domain_events");

            migrationBuilder.DropTable(
                name: "email_logs");

            migrationBuilder.DropTable(
                name: "escopo_contratado_itens");

            migrationBuilder.DropTable(
                name: "integration_imports");

            migrationBuilder.DropTable(
                name: "integration_logs");

            migrationBuilder.DropTable(
                name: "password_reset_tokens");

            migrationBuilder.DropTable(
                name: "refresh_tokens");

            migrationBuilder.DropTable(
                name: "role_permissions");

            migrationBuilder.DropTable(
                name: "system_configs");

            migrationBuilder.DropTable(
                name: "user_business_units");

            migrationBuilder.DropTable(
                name: "user_favorites");

            migrationBuilder.DropTable(
                name: "user_preferences");

            migrationBuilder.DropTable(
                name: "user_profile_photos");

            migrationBuilder.DropTable(
                name: "user_project_access");

            migrationBuilder.DropTable(
                name: "user_saved_filters");

            migrationBuilder.DropTable(
                name: "user_table_preferences");

            migrationBuilder.DropTable(
                name: "webhook_deliveries");

            migrationBuilder.DropTable(
                name: "webhook_delivery_attempts");

            migrationBuilder.DropTable(
                name: "webhook_subscriptions");

            migrationBuilder.DropTable(
                name: "approval_requests");

            migrationBuilder.DropTable(
                name: "base_instalada_ciclos");

            migrationBuilder.DropTable(
                name: "permissions");

            migrationBuilder.DropTable(
                name: "roles");

            migrationBuilder.DropTable(
                name: "users");

            migrationBuilder.DropTable(
                name: "ativos");

            migrationBuilder.DropTable(
                name: "contratos");

            migrationBuilder.DropTable(
                name: "filiais");

            migrationBuilder.DropTable(
                name: "localidades");

            migrationBuilder.DropTable(
                name: "modelos_ativo");

            migrationBuilder.DropTable(
                name: "projetos");

            migrationBuilder.DropTable(
                name: "clientes");

            migrationBuilder.DropTable(
                name: "fabricantes");

            migrationBuilder.DropTable(
                name: "tecnologias");

            migrationBuilder.DropTable(
                name: "tipos_ativo");

            migrationBuilder.DropTable(
                name: "business_units");
        }
    }
}
