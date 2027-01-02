using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AllowMultipleOrchardsPerOwner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MemberOrchards_OwnerId",
                table: "MemberOrchards");

            migrationBuilder.CreateIndex(
                name: "IX_MemberOrchards_OwnerId",
                table: "MemberOrchards",
                column: "OwnerId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (
                    SELECT [OwnerId]
                    FROM [MemberOrchards] WITH (TABLOCKX, HOLDLOCK)
                    WHERE [OwnerId] IS NOT NULL
                    GROUP BY [OwnerId]
                    HAVING COUNT_BIG(*) > 1
                )
                    THROW 51000, 'Cannot restore unique orchard ownership while an owner has multiple orchards.', 1;
                """);

            migrationBuilder.DropIndex(
                name: "IX_MemberOrchards_OwnerId",
                table: "MemberOrchards");

            migrationBuilder.CreateIndex(
                name: "IX_MemberOrchards_OwnerId",
                table: "MemberOrchards",
                column: "OwnerId",
                unique: true,
                filter: "[OwnerId] IS NOT NULL");
        }
    }
}
