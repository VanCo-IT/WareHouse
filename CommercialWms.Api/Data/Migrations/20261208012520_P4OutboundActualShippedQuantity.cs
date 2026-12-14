using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommercialWms.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class P4OutboundActualShippedQuantity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ActualShippedQuantity",
                table: "DeliveryDetails",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_DeliveryDetails_ActualShippedQuantity",
                table: "DeliveryDetails",
                sql: "([ActualShippedQuantity] IS NULL OR ([ActualShippedQuantity] >= 0 AND [ActualShippedQuantity] <= [Quantity]))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DeliveryDetails_ActualShippedQuantity",
                table: "DeliveryDetails");

            migrationBuilder.DropColumn(
                name: "ActualShippedQuantity",
                table: "DeliveryDetails");
        }
    }
}
