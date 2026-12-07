using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommercialWms.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class P3ExternalDispatchActualQuantities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ShippedQuantity",
                table: "ExternalDispatchDetails",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ShippedQuantity",
                table: "ExternalDispatchDetails");
        }
    }
}
