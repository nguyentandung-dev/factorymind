using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FactoryMind.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AssetManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CatalogEntry",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FactoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    ManufacturerId = table.Column<Guid>(type: "uuid", nullable: true),
                    TypeId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogEntry", x => x.Id);
                    table.UniqueConstraint("AK_CatalogEntry_FactoryId_Id", x => new { x.FactoryId, x.Id });
                    table.ForeignKey(
                        name: "FK_CatalogEntry_CatalogEntry_FactoryId_ManufacturerId",
                        columns: x => new { x.FactoryId, x.ManufacturerId },
                        principalTable: "CatalogEntry",
                        principalColumns: new[] { "FactoryId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CatalogEntry_CatalogEntry_FactoryId_TypeId",
                        columns: x => new { x.FactoryId, x.TypeId },
                        principalTable: "CatalogEntry",
                        principalColumns: new[] { "FactoryId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CatalogEntry_Factory_FactoryId",
                        column: x => x.FactoryId,
                        principalTable: "Factory",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Asset",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FactoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Serial = table.Column<string>(type: "text", nullable: false),
                    Criticality = table.Column<string>(type: "text", nullable: false),
                    Metadata = table.Column<string>(type: "jsonb", nullable: false),
                    ModelId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Asset", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Asset_CatalogEntry_FactoryId_ModelId",
                        columns: x => new { x.FactoryId, x.ModelId },
                        principalTable: "CatalogEntry",
                        principalColumns: new[] { "FactoryId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Asset_ProductionLine_LineId",
                        column: x => x.LineId,
                        principalTable: "ProductionLine",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AssetEventRecord",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Actor = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    From = table.Column<string>(type: "text", nullable: true),
                    To = table.Column<string>(type: "text", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false),
                    FromLineId = table.Column<Guid>(type: "uuid", nullable: true),
                    ToLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromLocation = table.Column<string>(type: "text", nullable: true),
                    ToLocation = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssetEventRecord", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssetEventRecord_AspNetUsers_ActorId",
                        column: x => x.ActorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssetEventRecord_Asset_AssetId",
                        column: x => x.AssetId,
                        principalTable: "Asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Asset_FactoryId_Code",
                table: "Asset",
                columns: new[] { "FactoryId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Asset_FactoryId_ModelId",
                table: "Asset",
                columns: new[] { "FactoryId", "ModelId" });

            migrationBuilder.CreateIndex(
                name: "IX_Asset_LineId",
                table: "Asset",
                column: "LineId");

            migrationBuilder.CreateIndex(
                name: "IX_AssetEventRecord_ActorId",
                table: "AssetEventRecord",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_AssetEventRecord_AssetId_Id",
                table: "AssetEventRecord",
                columns: new[] { "AssetId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_CatalogEntry_FactoryId_Kind_Code",
                table: "CatalogEntry",
                columns: new[] { "FactoryId", "Kind", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CatalogEntry_FactoryId_ManufacturerId",
                table: "CatalogEntry",
                columns: new[] { "FactoryId", "ManufacturerId" });

            migrationBuilder.CreateIndex(
                name: "IX_CatalogEntry_FactoryId_TypeId",
                table: "CatalogEntry",
                columns: new[] { "FactoryId", "TypeId" });

            migrationBuilder.Sql("""
                CREATE FUNCTION reject_asset_history_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Asset status history is append-only';
                END;
                $$;
                CREATE TRIGGER asset_history_immutable BEFORE UPDATE OR DELETE OR TRUNCATE
                ON "AssetEventRecord" FOR EACH STATEMENT EXECUTE FUNCTION reject_asset_history_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AssetEventRecord");

            migrationBuilder.Sql("DROP FUNCTION reject_asset_history_change();");

            migrationBuilder.DropTable(
                name: "Asset");

            migrationBuilder.DropTable(
                name: "CatalogEntry");
        }
    }
}
