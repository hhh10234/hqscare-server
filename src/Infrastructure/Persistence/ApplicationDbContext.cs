using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<FruitType> FruitTypes => Set<FruitType>();

    public DbSet<Variety> Varieties => Set<Variety>();

    public DbSet<Unit> Units => Set<Unit>();

    public DbSet<InputProduct> InputProducts => Set<InputProduct>();

    public DbSet<MemberOrchard> MemberOrchards => Set<MemberOrchard>();

    public DbSet<Zone> Zones => Set<Zone>();

    public DbSet<PlantingRow> PlantingRows => Set<PlantingRow>();

    public DbSet<PlantPosition> PlantPositions => Set<PlantPosition>();

    public DbSet<Plant> Plants => Set<Plant>();

    public DbSet<Attachment> Attachments => Set<Attachment>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<ChangeHistory> ChangeHistories => Set<ChangeHistory>();

    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();

    public DbSet<InventoryMovement> InventoryMovements => Set<InventoryMovement>();

    public DbSet<OperationalExpense> OperationalExpenses => Set<OperationalExpense>();

    public DbSet<VarietyLifecycle> VarietyLifecycles => Set<VarietyLifecycle>();

    public DbSet<LifecycleStage> LifecycleStages => Set<LifecycleStage>();

    public DbSet<SeasonalStage> SeasonalStages => Set<SeasonalStage>();

    public DbSet<CareAction> CareActions => Set<CareAction>();

    public DbSet<CropSeason> CropSeasons => Set<CropSeason>();

    public DbSet<SeasonalCarePlan> SeasonalCarePlans => Set<SeasonalCarePlan>();

    public DbSet<CropSeasonStage> CropSeasonStages => Set<CropSeasonStage>();

    public DbSet<CarePlanAdjustment> CarePlanAdjustments => Set<CarePlanAdjustment>();

    public DbSet<ExpectedCare> ExpectedCares => Set<ExpectedCare>();

    public DbSet<StageReview> StageReviews => Set<StageReview>();

    public DbSet<PasswordResetCoordination> PasswordResetCoordinations => Set<PasswordResetCoordination>();

    public DbSet<PasswordResetDelivery> PasswordResetDeliveries => Set<PasswordResetDelivery>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
    }
}
