using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FactoryMind.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReportingAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AuditEntry",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Actor = table.Column<Guid>(type: "uuid", nullable: false),
                    Factory = table.Column<Guid>(type: "uuid", nullable: true),
                    Entity = table.Column<string>(type: "text", nullable: false),
                    EntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditEntry", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Notice",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Recipient = table.Column<Guid>(type: "uuid", nullable: false),
                    Factory = table.Column<Guid>(type: "uuid", nullable: false),
                    EventKey = table.Column<string>(type: "text", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    EntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Read = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notice", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEntry_Factory_Id",
                table: "AuditEntry",
                columns: new[] { "Factory", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Notice_Recipient_EventKey",
                table: "Notice",
                columns: new[] { "Recipient", "EventKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notice_Recipient_Id",
                table: "Notice",
                columns: new[] { "Recipient", "Id" });

            migrationBuilder.Sql("""
                CREATE FUNCTION prevent_audit_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Audit entries are immutable';
                END $$;
                CREATE TRIGGER immutable_audit BEFORE UPDATE OR DELETE OR TRUNCATE ON "AuditEntry"
                    FOR EACH STATEMENT EXECUTE FUNCTION prevent_audit_change();

                CREATE FUNCTION audit_ingestion() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    INSERT INTO "AuditEntry" ("Actor","Factory","Entity","EntityId","Action","At")
                    SELECT '00000000-0000-0000-0000-000000000000', "FactoryId", 'Ingestion', "Id", NEW.state, now()
                    FROM "DocumentVersion" WHERE "Id" = NEW.version_id;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER ingestion_result AFTER UPDATE OF state ON ingestion
                    FOR EACH ROW WHEN (OLD.state IS DISTINCT FROM NEW.state AND NEW.state IN ('FAILED','READY'))
                    EXECUTE FUNCTION audit_ingestion();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER ingestion_result ON ingestion;
                DROP FUNCTION audit_ingestion();
                DROP TRIGGER immutable_audit ON "AuditEntry";
                DROP FUNCTION prevent_audit_change();
                """);
            migrationBuilder.DropTable(
                name: "AuditEntry");

            migrationBuilder.DropTable(
                name: "Notice");
        }
    }
}
