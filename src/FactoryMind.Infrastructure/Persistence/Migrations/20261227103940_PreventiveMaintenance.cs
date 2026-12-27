using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FactoryMind.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PreventiveMaintenance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MaintenancePlan",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FactoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Asset = table.Column<string>(type: "text", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "text", nullable: false),
                    Frequency = table.Column<string>(type: "text", nullable: false),
                    Interval = table.Column<int>(type: "integer", nullable: false),
                    Start = table.Column<DateOnly>(type: "date", nullable: false),
                    TimeZone = table.Column<string>(type: "text", nullable: false),
                    DueDays = table.Column<int>(type: "integer", nullable: false),
                    Checklist = table.Column<string[]>(type: "text[]", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    Next = table.Column<DateOnly>(type: "date", nullable: false),
                    Last = table.Column<DateOnly>(type: "date", nullable: true),
                    ResumedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    AvailableAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    Claim = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MaintenancePlan", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MaintenanceOccurrence",
                columns: table => new
                {
                    PlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScheduledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DueAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Snapshot = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MaintenanceOccurrence", x => new { x.PlanId, x.Day });
                    table.ForeignKey(
                        name: "FK_MaintenanceOccurrence_MaintenancePlan_PlanId",
                        column: x => x.PlanId,
                        principalTable: "MaintenancePlan",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlanRevision",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Snapshot = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanRevision", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlanRevision_MaintenancePlan_PlanId",
                        column: x => x.PlanId,
                        principalTable: "MaintenancePlan",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MaintenanceOccurrence_OrderId",
                table: "MaintenanceOccurrence",
                column: "OrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MaintenancePlan_Active_AvailableAt",
                table: "MaintenancePlan",
                columns: new[] { "Active", "AvailableAt" });

            migrationBuilder.CreateIndex(
                name: "IX_MaintenancePlan_FactoryId_AssetId",
                table: "MaintenancePlan",
                columns: new[] { "FactoryId", "AssetId" });

            migrationBuilder.CreateIndex(
                name: "IX_PlanRevision_PlanId_Id",
                table: "PlanRevision",
                columns: new[] { "PlanId", "Id" });

            migrationBuilder.Sql("""
                CREATE FUNCTION reject_maintenance_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Maintenance history is append-only'; END;
                $$;
                CREATE TRIGGER immutable_revision BEFORE UPDATE OR DELETE OR TRUNCATE
                    ON "PlanRevision" FOR EACH STATEMENT EXECUTE FUNCTION reject_maintenance_change();
                CREATE TRIGGER immutable_occurrence BEFORE UPDATE OR DELETE OR TRUNCATE
                    ON "MaintenanceOccurrence" FOR EACH STATEMENT EXECUTE FUNCTION reject_maintenance_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MaintenanceOccurrence");

            migrationBuilder.DropTable(
                name: "PlanRevision");

            migrationBuilder.DropTable(
                name: "MaintenancePlan");
            migrationBuilder.Sql("DROP FUNCTION reject_maintenance_change();");
        }
    }
}
