using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommercialWms.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CentralWarehouseReceiptApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_GoodsReceipts_Status",
                table: "GoodsReceipts");

            migrationBuilder.AddCheckConstraint(
                name: "CK_GoodsReceipts_Status",
                table: "GoodsReceipts",
                sql: "(([Status]='Cancelled' OR [Status]='Rejected' OR [Status]='PartiallyAccepted' OR [Status]='Accepted' OR [Status]='Returned' OR [Status]='PendingApproval' OR [Status]='Checking' OR [Status]='Draft'))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_GoodsReceipts_Status",
                table: "GoodsReceipts");

            migrationBuilder.AddCheckConstraint(
                name: "CK_GoodsReceipts_Status",
                table: "GoodsReceipts",
                sql: "(([Status]='Cancelled' OR [Status]='Rejected' OR [Status]='PartiallyAccepted' OR [Status]='Accepted' OR [Status]='Checking' OR [Status]='Draft'))");
        }
    }
}
