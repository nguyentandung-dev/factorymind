using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FactoryMind.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DocumentLibrary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DocumentVersion",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FactoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "text", nullable: false),
                    Sha256 = table.Column<string>(type: "text", nullable: false),
                    Pages = table.Column<int>(type: "integer", nullable: false),
                    State = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentVersion", x => x.Id);
                    table.UniqueConstraint("AK_DocumentVersion_FactoryId_Id", x => new { x.FactoryId, x.Id });
                    table.ForeignKey(
                        name: "FK_DocumentVersion_Factory_FactoryId",
                        column: x => x.FactoryId,
                        principalTable: "Factory",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DocumentAudit",
                columns: table => new
                {
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "text", nullable: false),
                    Actor = table.Column<Guid>(type: "uuid", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentAudit", x => new { x.VersionId, x.Action });
                    table.ForeignKey(
                        name: "FK_DocumentAudit_DocumentVersion_VersionId",
                        column: x => x.VersionId,
                        principalTable: "DocumentVersion",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DocumentChunk",
                columns: table => new
                {
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Page = table.Column<int>(type: "integer", nullable: false),
                    Text = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentChunk", x => new { x.VersionId, x.Ordinal });
                    table.ForeignKey(
                        name: "FK_DocumentChunk_DocumentVersion_VersionId",
                        column: x => x.VersionId,
                        principalTable: "DocumentVersion",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DocumentFile",
                columns: table => new
                {
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Bytes = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentFile", x => x.VersionId);
                    table.ForeignKey(
                        name: "FK_DocumentFile_DocumentVersion_VersionId",
                        column: x => x.VersionId,
                        principalTable: "DocumentVersion",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DocumentModel",
                columns: table => new
                {
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ModelId = table.Column<Guid>(type: "uuid", nullable: false),
                    FactoryId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentModel", x => new { x.VersionId, x.ModelId });
                    table.ForeignKey(
                        name: "FK_DocumentModel_CatalogEntry_FactoryId_ModelId",
                        columns: x => new { x.FactoryId, x.ModelId },
                        principalTable: "CatalogEntry",
                        principalColumns: new[] { "FactoryId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DocumentModel_DocumentVersion_FactoryId_VersionId",
                        columns: x => new { x.FactoryId, x.VersionId },
                        principalTable: "DocumentVersion",
                        principalColumns: new[] { "FactoryId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentModel_FactoryId_ModelId",
                table: "DocumentModel",
                columns: new[] { "FactoryId", "ModelId" });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentModel_FactoryId_VersionId",
                table: "DocumentModel",
                columns: new[] { "FactoryId", "VersionId" });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentVersion_DocumentId_FactoryId",
                table: "DocumentVersion",
                columns: new[] { "DocumentId", "FactoryId" },
                unique: true,
                filter: "\"State\" IN ('Pending','Reviewed')");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentVersion_FactoryId_DocumentId",
                table: "DocumentVersion",
                columns: new[] { "FactoryId", "DocumentId" },
                unique: true,
                filter: "\"State\" = 'Approved'");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentVersion_FactoryId_DocumentId_Number",
                table: "DocumentVersion",
                columns: new[] { "FactoryId", "DocumentId", "Number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DocumentAudit");

            migrationBuilder.DropTable(
                name: "DocumentChunk");

            migrationBuilder.DropTable(
                name: "DocumentFile");

            migrationBuilder.DropTable(
                name: "DocumentModel");

            migrationBuilder.DropTable(
                name: "DocumentVersion");
        }
    }
}
