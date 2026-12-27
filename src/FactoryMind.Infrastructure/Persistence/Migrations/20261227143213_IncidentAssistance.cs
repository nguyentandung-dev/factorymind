using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FactoryMind.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IncidentAssistance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PromptVersion",
                table: "ChatMessage",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "HandoverReport",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FactoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceCode = table.Column<string>(type: "text", nullable: false),
                    PromptVersion = table.Column<string>(type: "text", nullable: false),
                    Title = table.Column<string>(type: "text", nullable: false),
                    Body = table.Column<string>(type: "text", nullable: false),
                    ConfirmedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ConfirmedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HandoverReport", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HandoverReport_AspNetUsers_ConfirmedBy",
                        column: x => x.ConfirmedBy,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HandoverReport_Incident_FactoryId_AssetId_IncidentId",
                        columns: x => new { x.FactoryId, x.AssetId, x.IncidentId },
                        principalTable: "Incident",
                        principalColumns: new[] { "FactoryId", "AssetId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IncidentSuggestion",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FactoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false),
                    Category = table.Column<string>(type: "text", nullable: false),
                    Priority = table.Column<string>(type: "text", nullable: false),
                    Evidence = table.Column<string>(type: "text", nullable: false),
                    PromptVersion = table.Column<string>(type: "text", nullable: false),
                    GeneratedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    GeneratedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Decision = table.Column<string>(type: "text", nullable: false),
                    ReviewedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    FinalCategory = table.Column<string>(type: "text", nullable: true),
                    FinalPriority = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncidentSuggestion", x => x.Id);
                    table.CheckConstraint("CK_Suggestion_Review", "(\"Decision\" = 'Pending' AND \"ReviewedBy\" IS NULL AND \"ReviewedAt\" IS NULL AND \"Reason\" IS NULL)\nOR (\"Decision\" IN ('Accepted','Edited','Rejected') AND \"ReviewedBy\" IS NOT NULL\n    AND \"ReviewedAt\" IS NOT NULL AND \"Reason\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_IncidentSuggestion_AspNetUsers_GeneratedBy",
                        column: x => x.GeneratedBy,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IncidentSuggestion_AspNetUsers_ReviewedBy",
                        column: x => x.ReviewedBy,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IncidentSuggestion_Incident_FactoryId_AssetId_IncidentId",
                        columns: x => new { x.FactoryId, x.AssetId, x.IncidentId },
                        principalTable: "Incident",
                        principalColumns: new[] { "FactoryId", "AssetId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HandoverReport_ConfirmedBy",
                table: "HandoverReport",
                column: "ConfirmedBy");

            migrationBuilder.CreateIndex(
                name: "IX_HandoverReport_FactoryId_AssetId_IncidentId",
                table: "HandoverReport",
                columns: new[] { "FactoryId", "AssetId", "IncidentId" });

            migrationBuilder.CreateIndex(
                name: "IX_HandoverReport_IncidentId_Version",
                table: "HandoverReport",
                columns: new[] { "IncidentId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IncidentSuggestion_FactoryId_AssetId_IncidentId",
                table: "IncidentSuggestion",
                columns: new[] { "FactoryId", "AssetId", "IncidentId" });

            migrationBuilder.CreateIndex(
                name: "IX_IncidentSuggestion_GeneratedBy",
                table: "IncidentSuggestion",
                column: "GeneratedBy");

            migrationBuilder.CreateIndex(
                name: "IX_IncidentSuggestion_IncidentId_Version",
                table: "IncidentSuggestion",
                columns: new[] { "IncidentId", "Version" },
                unique: true,
                filter: "\"Decision\" = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_IncidentSuggestion_ReviewedBy",
                table: "IncidentSuggestion",
                column: "ReviewedBy");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HandoverReport");

            migrationBuilder.DropTable(
                name: "IncidentSuggestion");

            migrationBuilder.DropColumn(
                name: "PromptVersion",
                table: "ChatMessage");
        }
    }
}
