using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    // Intentionally empty: AddStructuredPurchasePackage (20261202235039) sorts before the develop migrations merged after it,
    // so this migration only carries the combined target model as the latest migration. Committed migrations are not edited.
    /// <inheritdoc />
    public partial class MergeStructuredPurchasePackageAfterDevelop : Migration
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
