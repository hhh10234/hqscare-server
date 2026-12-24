using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplyRequestTermsVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TermsVersion",
                table: "SupplyRequestItems",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<decimal>(
                name: "AcceptedMemberPurchasePrice",
                table: "OutputCommitments",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AcceptedQualityCriteria",
                table: "OutputCommitments",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AcceptedTermsVersion",
                table: "OutputCommitments",
                type: "int",
                nullable: false,
                defaultValue: 1);

            // AMENDMENT-v0.6 §9: active commitments accepted the item's current terms; withdrawn ones keep a NULL snapshot.
            migrationBuilder.Sql("""
                UPDATE c SET c.AcceptedQualityCriteria = i.QualityCriteria, c.AcceptedMemberPurchasePrice = i.MemberPurchasePrice
                FROM OutputCommitments AS c
                INNER JOIN SupplyRequestItems AS i ON i.Id = c.SupplyRequestItemId
                WHERE c.DeletedAt IS NULL;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_SupplyRequestItems_TermsVersion",
                table: "SupplyRequestItems",
                sql: "[TermsVersion] >= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OutputCommitments_AcceptedTermsVersion",
                table: "OutputCommitments",
                sql: "[AcceptedTermsVersion] >= 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SupplyRequestItems_TermsVersion",
                table: "SupplyRequestItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OutputCommitments_AcceptedTermsVersion",
                table: "OutputCommitments");

            migrationBuilder.DropColumn(
                name: "TermsVersion",
                table: "SupplyRequestItems");

            migrationBuilder.DropColumn(
                name: "AcceptedMemberPurchasePrice",
                table: "OutputCommitments");

            migrationBuilder.DropColumn(
                name: "AcceptedQualityCriteria",
                table: "OutputCommitments");

            migrationBuilder.DropColumn(
                name: "AcceptedTermsVersion",
                table: "OutputCommitments");
        }
    }
}
