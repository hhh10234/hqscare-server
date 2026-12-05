using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    // Intentionally empty: MergeStructuredPurchasePackageAfterDevelop (20261205123141) predates the develop FE-02 migrations
    // AddOutputContractClosure and AddSupplyRequestChanges, so this migration only carries the combined target model as the latest
    // migration. Committed migrations are not edited.
    /// <inheritdoc />
    public partial class MergeStructuredPurchasePackageAfterDevelopFe02 : Migration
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
