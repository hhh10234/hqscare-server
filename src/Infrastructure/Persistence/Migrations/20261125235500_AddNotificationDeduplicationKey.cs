using Microsoft.EntityFrameworkCore.Migrations;

namespace HQSCare.Infrastructure.Persistence.Migrations;

public partial class AddNotificationDeduplicationKey : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "DeduplicationKey",
            table: "Notifications",
            type: "varchar(160)",
            unicode: false,
            maxLength: 160,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "UQ_Notifications_DeduplicationKey",
            table: "Notifications",
            column: "DeduplicationKey",
            unique: true,
            filter: "[DeduplicationKey] IS NOT NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "UQ_Notifications_DeduplicationKey",
            table: "Notifications");

        migrationBuilder.DropColumn(
            name: "DeduplicationKey",
            table: "Notifications");
    }
}
