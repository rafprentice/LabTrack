using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LabTrack.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddReturnChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Equipment_Quantities",
                table: "Equipment");

            migrationBuilder.AddColumn<int>(
                name: "InRepairQuantity",
                table: "Equipment",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "PickUpCode",
                table: "BorrowRequests",
                type: "TEXT",
                maxLength: 6,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DamagedQuantity",
                table: "BorrowRequestItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "MissingQuantity",
                table: "BorrowRequestItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ReturnedQuantity",
                table: "BorrowRequestItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ReturnRecords",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    BorrowRequestId = table.Column<int>(type: "INTEGER", nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    RecordedById = table.Column<string>(type: "TEXT", nullable: true),
                    GoodUnits = table.Column<int>(type: "INTEGER", nullable: false),
                    DamagedUnits = table.Column<int>(type: "INTEGER", nullable: false),
                    MissingUnits = table.Column<int>(type: "INTEGER", nullable: false),
                    Summary = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    Note = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReturnRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReturnRecords_AspNetUsers_RecordedById",
                        column: x => x.RecordedById,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ReturnRecords_BorrowRequests_BorrowRequestId",
                        column: x => x.BorrowRequestId,
                        principalTable: "BorrowRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Equipment_Quantities",
                table: "Equipment",
                sql: "\"TotalQuantity\" >= 0 AND \"AvailableQuantity\" >= 0 AND \"InRepairQuantity\" >= 0 AND \"AvailableQuantity\" + \"InRepairQuantity\" <= \"TotalQuantity\"");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BorrowRequestItem_Returns",
                table: "BorrowRequestItems",
                sql: "\"ReturnedQuantity\" >= 0 AND \"DamagedQuantity\" >= 0 AND \"MissingQuantity\" >= 0 AND \"ReturnedQuantity\" + \"DamagedQuantity\" + \"MissingQuantity\" <= \"Quantity\"");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnRecords_BorrowRequestId",
                table: "ReturnRecords",
                column: "BorrowRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnRecords_RecordedById",
                table: "ReturnRecords",
                column: "RecordedById");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReturnRecords");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Equipment_Quantities",
                table: "Equipment");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BorrowRequestItem_Returns",
                table: "BorrowRequestItems");

            migrationBuilder.DropColumn(
                name: "InRepairQuantity",
                table: "Equipment");

            migrationBuilder.DropColumn(
                name: "PickUpCode",
                table: "BorrowRequests");

            migrationBuilder.DropColumn(
                name: "DamagedQuantity",
                table: "BorrowRequestItems");

            migrationBuilder.DropColumn(
                name: "MissingQuantity",
                table: "BorrowRequestItems");

            migrationBuilder.DropColumn(
                name: "ReturnedQuantity",
                table: "BorrowRequestItems");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Equipment_Quantities",
                table: "Equipment",
                sql: "\"TotalQuantity\" >= 1 AND \"AvailableQuantity\" >= 0 AND \"AvailableQuantity\" <= \"TotalQuantity\"");
        }
    }
}
