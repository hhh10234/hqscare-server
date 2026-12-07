using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    // Intentionally empty: interleaves VietGAP governance, PHI evidence, orchard layout versions, and mandatory care task migrations
    // with develop FE-02/FE-05 migrations so the latest migration carries the combined target model without editing committed migrations.
    /// <inheritdoc />
    public partial class MergeVietGapGovernanceAfterDevelop : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
