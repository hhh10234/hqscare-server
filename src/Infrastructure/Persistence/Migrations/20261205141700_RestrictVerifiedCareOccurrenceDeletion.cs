using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RestrictVerifiedCareOccurrenceDeletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_VerifiedCareOccurrences_ExpectedCares_ExpectedCareId",
                table: "VerifiedCareOccurrences");

            migrationBuilder.AddForeignKey(
                name: "FK_VerifiedCareOccurrences_ExpectedCares_ExpectedCareId",
                table: "VerifiedCareOccurrences",
                column: "ExpectedCareId",
                principalTable: "ExpectedCares",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_VerifiedCareOccurrences_ExpectedCares_ExpectedCareId",
                table: "VerifiedCareOccurrences");

            migrationBuilder.AddForeignKey(
                name: "FK_VerifiedCareOccurrences_ExpectedCares_ExpectedCareId",
                table: "VerifiedCareOccurrences",
                column: "ExpectedCareId",
                principalTable: "ExpectedCares",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
