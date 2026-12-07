using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommercialWms.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class M1AddNonUniqueStockTransferDetailIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_StockTransferDetails_TransferId_WmsRequestLineId",
                table: "StockTransferDetails",
                columns: new[] { "TransferId", "WmsRequestLineId" },
                filter: "[WmsRequestLineId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_StockTransferDetails_TransferId_WmsRequestLineId",
                table: "StockTransferDetails");
        }
    }
}
