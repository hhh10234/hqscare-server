using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddActiveJobsIndexToPasswordResetDeliveries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_PasswordResetDeliveries_ActiveJobs",
                table: "PasswordResetDeliveries",
                columns: new[] { "Status", "CreatedAt" },
                filter: "[Status] IN (0, 1)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PasswordResetDeliveries_ActiveJobs",
                table: "PasswordResetDeliveries");
        }
    }
}
