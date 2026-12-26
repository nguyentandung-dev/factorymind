using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FactoryMind.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IncidentManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Incident",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    FactoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetCode = table.Column<string>(type: "text", nullable: false),
                    AssetName = table.Column<string>(type: "text", nullable: false),
                    Location = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    DetectedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ProductionStopped = table.Column<bool>(type: "boolean", nullable: false),
                    ReporterId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reporter = table.Column<string>(type: "text", nullable: false),
                    ReportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Category = table.Column<string>(type: "text", nullable: true),
                    Priority = table.Column<string>(type: "text", nullable: true),
                    Notes = table.Column<string>(type: "text", nullable: true),
                    SlaTarget = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    OriginalId = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Incident", x => x.Id);
                    table.UniqueConstraint("AK_Incident_FactoryId_AssetId_Id", x => new { x.FactoryId, x.AssetId, x.Id });
                    table.CheckConstraint("CK_Incident_Original", "(\"Status\" = 'DUPLICATE') = (\"OriginalId\" IS NOT NULL) AND \"OriginalId\" IS DISTINCT FROM \"Id\" ");
                    table.ForeignKey(
                        name: "FK_Incident_AspNetUsers_ReporterId",
                        column: x => x.ReporterId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Incident_Asset_AssetId",
                        column: x => x.AssetId,
                        principalTable: "Asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Incident_Factory_FactoryId",
                        column: x => x.FactoryId,
                        principalTable: "Factory",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Incident_Incident_FactoryId_AssetId_OriginalId",
                        columns: x => new { x.FactoryId, x.AssetId, x.OriginalId },
                        principalTable: "Incident",
                        principalColumns: new[] { "FactoryId", "AssetId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IncidentHistory",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Action = table.Column<string>(type: "text", nullable: false),
                    From = table.Column<string>(type: "text", nullable: true),
                    To = table.Column<string>(type: "text", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncidentHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IncidentHistory_AspNetUsers_ActorId",
                        column: x => x.ActorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IncidentHistory_Incident_IncidentId",
                        column: x => x.IncidentId,
                        principalTable: "Incident",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IncidentPhoto",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Bytes = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncidentPhoto", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IncidentPhoto_Incident_IncidentId",
                        column: x => x.IncidentId,
                        principalTable: "Incident",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Incident_AssetId",
                table: "Incident",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_Incident_Code",
                table: "Incident",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Incident_FactoryId_AssetId_OriginalId",
                table: "Incident",
                columns: new[] { "FactoryId", "AssetId", "OriginalId" });

            migrationBuilder.CreateIndex(
                name: "IX_Incident_FactoryId_ReportedAt",
                table: "Incident",
                columns: new[] { "FactoryId", "ReportedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Incident_FactoryId_ReporterId_ReportedAt",
                table: "Incident",
                columns: new[] { "FactoryId", "ReporterId", "ReportedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Incident_ReporterId",
                table: "Incident",
                column: "ReporterId");

            migrationBuilder.CreateIndex(
                name: "IX_IncidentHistory_ActorId",
                table: "IncidentHistory",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_IncidentHistory_IncidentId_Id",
                table: "IncidentHistory",
                columns: new[] { "IncidentId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_IncidentPhoto_IncidentId",
                table: "IncidentPhoto",
                column: "IncidentId");

            migrationBuilder.Sql("""
                CREATE FUNCTION reject_incident_history_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Incident history is append-only';
                END;
                $$;
                CREATE TRIGGER incident_history_immutable BEFORE UPDATE OR DELETE OR TRUNCATE
                ON "IncidentHistory" FOR EACH STATEMENT EXECUTE FUNCTION reject_incident_history_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IncidentHistory");

            migrationBuilder.Sql("DROP FUNCTION reject_incident_history_change();");

            migrationBuilder.DropTable(
                name: "IncidentPhoto");

            migrationBuilder.DropTable(
                name: "Incident");
        }
    }
}
