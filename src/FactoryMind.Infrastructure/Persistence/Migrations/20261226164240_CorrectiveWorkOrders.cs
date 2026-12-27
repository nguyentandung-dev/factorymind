using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FactoryMind.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CorrectiveWorkOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "WorkOrderCode",
                table: "IncidentHistory",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WorkOrderId",
                table: "IncidentHistory",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Asset_FactoryId_Id",
                table: "Asset",
                columns: new[] { "FactoryId", "Id" });

            migrationBuilder.CreateTable(
                name: "WorkOrder",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    FactoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestKey = table.Column<string>(type: "text", nullable: false),
                    RequestPayload = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetCode = table.Column<string>(type: "text", nullable: false),
                    AssetName = table.Column<string>(type: "text", nullable: false),
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: true),
                    IncidentCode = table.Column<string>(type: "text", nullable: true),
                    Title = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    Priority = table.Column<string>(type: "text", nullable: false),
                    DueAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    TechnicianId = table.Column<Guid>(type: "uuid", nullable: true),
                    Technician = table.Column<string>(type: "text", nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkOrder", x => x.Id);
                    table.CheckConstraint("CK_WorkOrder_Assignment", "(\"Status\" = 'ASSIGNED') = (\"TechnicianId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_WorkOrder_AspNetUsers_CreatorId",
                        column: x => x.CreatorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkOrder_AspNetUsers_TechnicianId",
                        column: x => x.TechnicianId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkOrder_Asset_FactoryId_AssetId",
                        columns: x => new { x.FactoryId, x.AssetId },
                        principalTable: "Asset",
                        principalColumns: new[] { "FactoryId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkOrder_Incident_FactoryId_AssetId_IncidentId",
                        columns: x => new { x.FactoryId, x.AssetId, x.IncidentId },
                        principalTable: "Incident",
                        principalColumns: new[] { "FactoryId", "AssetId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WorkOrderHistory",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    From = table.Column<string>(type: "text", nullable: true),
                    To = table.Column<string>(type: "text", nullable: false),
                    PreviousId = table.Column<Guid>(type: "uuid", nullable: true),
                    Previous = table.Column<string>(type: "text", nullable: true),
                    TechnicianId = table.Column<Guid>(type: "uuid", nullable: true),
                    Technician = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkOrderHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WorkOrderHistory_AspNetUsers_ActorId",
                        column: x => x.ActorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkOrderHistory_WorkOrder_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "WorkOrder",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IncidentHistory_WorkOrderId",
                table: "IncidentHistory",
                column: "WorkOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrder_Code",
                table: "WorkOrder",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrder_CreatorId",
                table: "WorkOrder",
                column: "CreatorId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrder_FactoryId_AssetId_IncidentId",
                table: "WorkOrder",
                columns: new[] { "FactoryId", "AssetId", "IncidentId" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrder_FactoryId_CreatorId_RequestKey",
                table: "WorkOrder",
                columns: new[] { "FactoryId", "CreatorId", "RequestKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrder_FactoryId_TechnicianId_DueAt",
                table: "WorkOrder",
                columns: new[] { "FactoryId", "TechnicianId", "DueAt" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrder_TechnicianId",
                table: "WorkOrder",
                column: "TechnicianId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrderHistory_ActorId",
                table: "WorkOrderHistory",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrderHistory_WorkOrderId_Id",
                table: "WorkOrderHistory",
                columns: new[] { "WorkOrderId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_IncidentHistory_WorkOrder_WorkOrderId",
                table: "IncidentHistory",
                column: "WorkOrderId",
                principalTable: "WorkOrder",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                CREATE FUNCTION reject_order_history_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Work order history is append-only';
                END;
                $$;
                CREATE TRIGGER order_history_immutable BEFORE UPDATE OR DELETE OR TRUNCATE
                ON "WorkOrderHistory" FOR EACH STATEMENT EXECUTE FUNCTION reject_order_history_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_IncidentHistory_WorkOrder_WorkOrderId",
                table: "IncidentHistory");

            migrationBuilder.DropTable(
                name: "WorkOrderHistory");

            migrationBuilder.Sql("DROP FUNCTION reject_order_history_change();");

            migrationBuilder.DropTable(
                name: "WorkOrder");

            migrationBuilder.DropIndex(
                name: "IX_IncidentHistory_WorkOrderId",
                table: "IncidentHistory");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Asset_FactoryId_Id",
                table: "Asset");

            migrationBuilder.DropColumn(
                name: "WorkOrderCode",
                table: "IncidentHistory");

            migrationBuilder.DropColumn(
                name: "WorkOrderId",
                table: "IncidentHistory");
        }
    }
}
