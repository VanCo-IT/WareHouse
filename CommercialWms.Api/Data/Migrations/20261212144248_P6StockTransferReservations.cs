using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommercialWms.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class P6StockTransferReservations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "StockTransferDetailId",
                table: "StockReservations",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockReservations_StockTransferDetailId",
                table: "StockReservations",
                column: "StockTransferDetailId",
                unique: true,
                filter: "[StockTransferDetailId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_StockReservations_StockTransferDetails",
                table: "StockReservations",
                column: "StockTransferDetailId",
                principalTable: "StockTransferDetails",
                principalColumn: "TransferDetailId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF EXISTS (SELECT 1 FROM [StockReservations] WHERE [StockTransferDetailId] IS NOT NULL)
                    THROW 51000, 'P6 cannot be rolled back while stock-transfer reservations are recorded.', 1;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_StockReservations_StockTransferDetails",
                table: "StockReservations");

            migrationBuilder.DropIndex(
                name: "IX_StockReservations_StockTransferDetailId",
                table: "StockReservations");

            migrationBuilder.DropColumn(
                name: "StockTransferDetailId",
                table: "StockReservations");
        }
    }
}
