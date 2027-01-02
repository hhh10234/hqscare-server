using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDeliveryLotAgreedPrices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AgreedDowngradedPrice",
                table: "DeliveryLots",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "AgreedMemberPurchasePrice",
                table: "DeliveryLots",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "AgreedServiceFeePerUnit",
                table: "DeliveryLots",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            // Lots recorded so far keep the prices the settlement used until now: the ones of the orchard's commitment, else of the item.
            migrationBuilder.Sql("""
                UPDATE l SET l.AgreedMemberPurchasePrice = COALESCE(c.AcceptedMemberPurchasePrice, i.MemberPurchasePrice),
                    l.AgreedDowngradedPrice = i.DowngradedMemberPrice,
                    l.AgreedServiceFeePerUnit = COALESCE(c.AcceptedServiceFeePerUnit, i.ServiceFeePerUnit)
                FROM DeliveryLots AS l
                INNER JOIN SupplyRequestItems AS i ON i.Id = l.SupplyRequestItemId
                LEFT JOIN OutputCommitments AS c ON c.MemberOrchardId = l.MemberOrchardId AND c.SupplyRequestItemId = l.SupplyRequestItemId
                    AND c.DeletedAt IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AgreedDowngradedPrice",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "AgreedMemberPurchasePrice",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "AgreedServiceFeePerUnit",
                table: "DeliveryLots");
        }
    }
}
