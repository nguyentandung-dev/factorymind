using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FactoryMind.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WorkExecution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkOrder_Assignment",
                table: "WorkOrder");

            migrationBuilder.AddColumn<string>(
                name: "Outcome",
                table: "WorkOrder",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Progress",
                table: "WorkOrder",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "RootCause",
                table: "WorkOrder",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Summary",
                table: "WorkOrder",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "OrderReceipt",
                columns: table => new
                {
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "text", nullable: false),
                    Fingerprint = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderReceipt", x => new { x.WorkOrderId, x.ActorId, x.Key });
                    table.ForeignKey(
                        name: "FK_OrderReceipt_AspNetUsers_ActorId",
                        column: x => x.ActorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrderReceipt_WorkOrder_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "WorkOrder",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WorkCheck",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Label = table.Column<string>(type: "text", nullable: false),
                    Required = table.Column<bool>(type: "boolean", nullable: false),
                    Done = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkCheck", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WorkCheck_WorkOrder_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "WorkOrder",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WorkInterval",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    End = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkInterval", x => x.Id);
                    table.CheckConstraint("CK_WorkInterval_Duration", " \"Kind\" IN ('labor','downtime') AND \"End\" > \"Start\" AND \"End\" - \"Start\" <= interval '24 hours' ");
                    table.ForeignKey(
                        name: "FK_WorkInterval_AspNetUsers_ActorId",
                        column: x => x.ActorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkInterval_WorkOrder_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "WorkOrder",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkOrder_Assignment",
                table: "WorkOrder",
                sql: "(\"Status\" NOT IN ('DRAFT','APPROVED')) = (\"TechnicianId\" IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_OrderReceipt_ActorId",
                table: "OrderReceipt",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkCheck_WorkOrderId_Label",
                table: "WorkCheck",
                columns: new[] { "WorkOrderId", "Label" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WorkInterval_ActorId_Kind_Start",
                table: "WorkInterval",
                columns: new[] { "ActorId", "Kind", "Start" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkInterval_WorkOrderId",
                table: "WorkInterval",
                column: "WorkOrderId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrderReceipt");

            migrationBuilder.DropTable(
                name: "WorkCheck");

            migrationBuilder.DropTable(
                name: "WorkInterval");

            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkOrder_Assignment",
                table: "WorkOrder");

            migrationBuilder.DropColumn(
                name: "Outcome",
                table: "WorkOrder");

            migrationBuilder.DropColumn(
                name: "Progress",
                table: "WorkOrder");

            migrationBuilder.DropColumn(
                name: "RootCause",
                table: "WorkOrder");

            migrationBuilder.DropColumn(
                name: "Summary",
                table: "WorkOrder");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkOrder_Assignment",
                table: "WorkOrder",
                sql: "(\"Status\" = 'ASSIGNED') = (\"TechnicianId\" IS NOT NULL)");
        }
    }
}
