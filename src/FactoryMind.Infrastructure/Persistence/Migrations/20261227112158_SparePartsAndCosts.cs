using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FactoryMind.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SparePartsAndCosts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "RateId",
                table: "WorkInterval",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LaborRate",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FactoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    HourlyRate = table.Column<decimal>(type: "numeric(13,4)", precision: 13, scale: 4, nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LaborRate", x => x.Id);
                    table.CheckConstraint("CK_LaborRate_Nonnegative", " \"HourlyRate\" >= 0 ");
                    table.ForeignKey(
                        name: "FK_LaborRate_AspNetUsers_ActorId",
                        column: x => x.ActorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LaborRate_Factory_FactoryId",
                        column: x => x.FactoryId,
                        principalTable: "Factory",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SparePart",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FactoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    Unit = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Minimum = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    OnHand = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(13,4)", precision: 13, scale: 4, nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SparePart", x => x.Id);
                    table.UniqueConstraint("AK_SparePart_FactoryId_Id", x => new { x.FactoryId, x.Id });
                    table.CheckConstraint("CK_Part_Bounds", " \"OnHand\" >= 0 AND \"Minimum\" >= 0 AND \"UnitCost\" >= 0 AND \"Code\" = upper(\"Code\") ");
                    table.ForeignKey(
                        name: "FK_SparePart_Factory_FactoryId",
                        column: x => x.FactoryId,
                        principalTable: "Factory",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PartModel",
                columns: table => new
                {
                    PartId = table.Column<Guid>(type: "uuid", nullable: false),
                    ModelId = table.Column<Guid>(type: "uuid", nullable: false),
                    FactoryId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PartModel", x => new { x.PartId, x.ModelId });
                    table.ForeignKey(
                        name: "FK_PartModel_CatalogEntry_FactoryId_ModelId",
                        columns: x => new { x.FactoryId, x.ModelId },
                        principalTable: "CatalogEntry",
                        principalColumns: new[] { "FactoryId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PartModel_SparePart_FactoryId_PartId",
                        columns: x => new { x.FactoryId, x.PartId },
                        principalTable: "SparePart",
                        principalColumns: new[] { "FactoryId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StockMovement",
                columns: table => new
                {
                    Sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FactoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    IssueId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false),
                    Delta = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    Balance = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(13,4)", precision: 13, scale: 4, nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Key = table.Column<string>(type: "text", nullable: false),
                    Payload = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockMovement", x => x.Sequence);
                    table.UniqueConstraint("AK_StockMovement_Id", x => x.Id);
                    table.CheckConstraint("CK_Movement_Shape", "\"Balance\" >= 0 AND \"UnitCost\" >= 0 AND (\n    (\"Kind\" = 'ADJUST' AND \"Delta\" <> 0 AND \"OrderId\" IS NULL AND \"IssueId\" IS NULL) OR\n    (\"Kind\" = 'ISSUE' AND \"Delta\" < 0 AND \"OrderId\" IS NOT NULL AND \"IssueId\" IS NULL) OR\n    (\"Kind\" = 'RETURN' AND \"Delta\" > 0 AND \"OrderId\" IS NOT NULL AND \"IssueId\" IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_StockMovement_AspNetUsers_ActorId",
                        column: x => x.ActorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockMovement_SparePart_FactoryId_PartId",
                        columns: x => new { x.FactoryId, x.PartId },
                        principalTable: "SparePart",
                        principalColumns: new[] { "FactoryId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockMovement_StockMovement_IssueId",
                        column: x => x.IssueId,
                        principalTable: "StockMovement",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockMovement_WorkOrder_OrderId",
                        column: x => x.OrderId,
                        principalTable: "WorkOrder",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorkInterval_RateId",
                table: "WorkInterval",
                column: "RateId");

            migrationBuilder.CreateIndex(
                name: "IX_LaborRate_ActorId",
                table: "LaborRate",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_LaborRate_FactoryId_Id",
                table: "LaborRate",
                columns: new[] { "FactoryId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_PartModel_FactoryId_ModelId",
                table: "PartModel",
                columns: new[] { "FactoryId", "ModelId" });

            migrationBuilder.CreateIndex(
                name: "IX_PartModel_FactoryId_PartId",
                table: "PartModel",
                columns: new[] { "FactoryId", "PartId" });

            migrationBuilder.CreateIndex(
                name: "IX_SparePart_FactoryId_Code",
                table: "SparePart",
                columns: new[] { "FactoryId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockMovement_ActorId",
                table: "StockMovement",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovement_FactoryId_ActorId_Key",
                table: "StockMovement",
                columns: new[] { "FactoryId", "ActorId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockMovement_FactoryId_PartId_Sequence",
                table: "StockMovement",
                columns: new[] { "FactoryId", "PartId", "Sequence" });

            migrationBuilder.CreateIndex(
                name: "IX_StockMovement_IssueId",
                table: "StockMovement",
                column: "IssueId");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovement_OrderId",
                table: "StockMovement",
                column: "OrderId");

            migrationBuilder.AddForeignKey(
                name: "FK_WorkInterval_LaborRate_RateId",
                table: "WorkInterval",
                column: "RateId",
                principalTable: "LaborRate",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                CREATE FUNCTION reject_stock_history_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Stock movements and labor rates are immutable'; END;
                $$;
                CREATE TRIGGER immutable_stock_movement BEFORE UPDATE OR DELETE OR TRUNCATE
                    ON "StockMovement" FOR EACH STATEMENT EXECUTE FUNCTION reject_stock_history_change();
                CREATE TRIGGER immutable_labor_rate BEFORE UPDATE OR DELETE OR TRUNCATE
                    ON "LaborRate" FOR EACH STATEMENT EXECUTE FUNCTION reject_stock_history_change();

                CREATE FUNCTION reconcile_stock() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE previous_balance numeric;
                BEGIN
                    SELECT "Balance" INTO previous_balance FROM "StockMovement"
                    WHERE "FactoryId" = NEW."FactoryId" AND "PartId" = NEW."PartId" AND "Sequence" < NEW."Sequence"
                    ORDER BY "Sequence" DESC LIMIT 1;
                    IF coalesce(previous_balance, 0) + NEW."Delta" <> NEW."Balance"
                       OR NEW."Balance" <> (SELECT "OnHand" FROM "SparePart" WHERE "Id" = NEW."PartId") THEN
                        RAISE EXCEPTION 'Movement does not reconcile with stock';
                    END IF;
                    RETURN NULL;
                END;
                $$;
                CREATE CONSTRAINT TRIGGER stock_reconciliation AFTER INSERT ON "StockMovement"
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION reconcile_stock();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_WorkInterval_LaborRate_RateId",
                table: "WorkInterval");

            migrationBuilder.DropTable(
                name: "LaborRate");

            migrationBuilder.DropTable(
                name: "PartModel");

            migrationBuilder.DropTable(
                name: "StockMovement");
            migrationBuilder.Sql("DROP FUNCTION reconcile_stock(); DROP FUNCTION reject_stock_history_change();");

            migrationBuilder.DropTable(
                name: "SparePart");

            migrationBuilder.DropIndex(
                name: "IX_WorkInterval_RateId",
                table: "WorkInterval");

            migrationBuilder.DropColumn(
                name: "RateId",
                table: "WorkInterval");
        }
    }
}
