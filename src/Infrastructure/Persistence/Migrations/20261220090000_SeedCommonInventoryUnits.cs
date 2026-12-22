using Microsoft.EntityFrameworkCore.Migrations;

namespace HQSCare.Infrastructure.Persistence.Migrations;

public sealed partial class SeedCommonInventoryUnits : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            INSERT INTO dbo.Units (Id, Code, Name, Status)
            SELECT NEWID(), seed.Code, seed.Name, 'Active'
            FROM (VALUES
                ('KG', N'Kilogram'),
                ('G', N'Gram'),
                ('L', N'Lít'),
                ('ML', N'Mililít'),
                ('CAI', N'Cái'),
                ('BO', N'Bộ'),
                ('DOI', N'Đôi'),
                ('BAO', N'Bao'),
                ('GOI', N'Gói'),
                ('HOP', N'Hộp'),
                ('CHAI', N'Chai'),
                ('BINH', N'Bình'),
                ('CAN', N'Can'),
                ('THUNG', N'Thùng'),
                ('TUI', N'Túi'),
                ('LO', N'Lọ'),
                ('CUON', N'Cuộn')
            ) seed (Code, Name)
            WHERE NOT EXISTS (
                SELECT 1
                FROM dbo.Units existing
                WHERE existing.Code = seed.Code OR existing.Name = seed.Name
                    OR (seed.Code = 'KG' AND existing.Name = N'kg')
                    OR (seed.Code = 'L' AND existing.Code = 'LIT')
            );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Inventory items can already reference the seeded units when rolling back.
    }
}
