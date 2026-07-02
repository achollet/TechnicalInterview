using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Shop.Core.Migrations;

[DbContext(typeof(ShopDbContext))]
[Migration("20260702093000_AddDiscountTrackingToOrders")]
public partial class AddDiscountTrackingToOrders : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "DiscountCode",
            table: "Orders",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: "");

        migrationBuilder.AlterColumn<long>(
            name: "CustomerId",
            table: "Orders",
            type: "bigint",
            nullable: false,
            oldClrType: typeof(int),
            oldType: "int");

        migrationBuilder.Sql("UPDATE Orders SET CustomerEmail = UPPER(CustomerEmail)");

        migrationBuilder.CreateIndex(
            name: "IX_Orders_CustomerEmail",
            table: "Orders",
            column: "CustomerEmail");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Orders_CustomerEmail",
            table: "Orders");

        migrationBuilder.DropColumn(
            name: "DiscountCode",
            table: "Orders");
    }
}
