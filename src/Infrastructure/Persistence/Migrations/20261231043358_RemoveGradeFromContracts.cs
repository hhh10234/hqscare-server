using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveGradeFromContracts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A grade agreed so far stays readable: it moves into the quality criteria of the item, also of the supply requests of that item.
            // Criteria too long to take it keep their text; the change history of the contract still has the grade.
            migrationBuilder.Sql("""
                UPDATE s SET s.QualityCriteria = s.QualityCriteria + N' (Hạng: ' + TRIM(i.Grade) + N')'
                FROM SupplyRequestItems AS s
                INNER JOIN ContractItems AS i ON i.Id = s.ContractItemId
                WHERE TRIM(i.Grade) <> N'' AND CHARINDEX(TRIM(i.Grade), s.QualityCriteria) = 0
                    AND LEN(s.QualityCriteria) + LEN(TRIM(i.Grade)) + 9 <= 1000;

                UPDATE ContractItems SET QualityCriteria = QualityCriteria + N' (Hạng: ' + TRIM(Grade) + N')'
                WHERE TRIM(Grade) <> N'' AND CHARINDEX(TRIM(Grade), QualityCriteria) = 0
                    AND LEN(QualityCriteria) + LEN(TRIM(Grade)) + 9 <= 1000;
                """);

            migrationBuilder.DropColumn(
                name: "Grade",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "Grade",
                table: "ContractItems");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Grade",
                table: "DeliveryLots",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Grade",
                table: "ContractItems",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }
    }
}
