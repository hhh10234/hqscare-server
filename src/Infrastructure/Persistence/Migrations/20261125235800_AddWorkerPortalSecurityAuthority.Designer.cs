using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HQSCare.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261125235800_AddWorkerPortalSecurityAuthority")]
public partial class AddWorkerPortalSecurityAuthority
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        modelBuilder
            .HasAnnotation("ProductVersion", "10.0.12")
            .HasAnnotation("Relational:MaxIdentifierLength", 128);

        SqlServerModelBuilderExtensions.UseIdentityColumns(modelBuilder);

        modelBuilder.Entity("HQSCare.Domain.Entities.WorkerPortalSession", b =>
        {
            b.Property<Guid>("Id")
                .HasColumnType("uniqueidentifier");

            b.Property<string>("AdmissionReceiptId")
                .HasMaxLength(128)
                .HasColumnType("nvarchar(128)");

            b.Property<string>("AttemptMode")
                .HasMaxLength(32)
                .HasColumnType("nvarchar(32)");

            b.Property<string>("CanonicalName")
                .HasMaxLength(100)
                .HasColumnType("nvarchar(100)");

            b.Property<string>("CanonicalPhoneNumber")
                .HasMaxLength(20)
                .HasColumnType("nvarchar(20)");

            b.Property<Guid>("CareTaskId")
                .HasColumnType("uniqueidentifier");

            b.Property<Guid?>("CareTaskWorkerId")
                .HasColumnType("uniqueidentifier");

            b.Property<DateTimeOffset?>("ConsumedAt")
                .HasColumnType("datetimeoffset");

            b.Property<DateTimeOffset>("ExpiresAt")
                .HasColumnType("datetimeoffset");

            b.Property<DateTimeOffset?>("IntentRedactedAt")
                .HasColumnType("datetimeoffset");

            b.Property<int>("InvitationGeneration")
                .HasColumnType("int");

            b.Property<DateTimeOffset>("IssuedAt")
                .HasColumnType("datetimeoffset");

            b.Property<string>("IssuedKid")
                .IsRequired()
                .HasMaxLength(64)
                .HasColumnType("nvarchar(64)");

            b.Property<Guid>("Jti")
                .HasColumnType("uniqueidentifier");

            b.Property<DateTimeOffset>("NotBeforeAt")
                .HasColumnType("datetimeoffset");

            b.Property<string>("OutcomeKind")
                .HasMaxLength(32)
                .HasColumnType("nvarchar(32)");

            b.Property<Guid?>("OutcomeTargetId")
                .HasColumnType("uniqueidentifier");

            b.Property<string>("Purpose")
                .IsRequired()
                .HasMaxLength(32)
                .HasColumnType("nvarchar(32)");

            b.Property<string>("RestoreEpoch")
                .IsRequired()
                .HasMaxLength(64)
                .HasColumnType("nvarchar(64)");

            b.Property<string>("RevocationReason")
                .HasMaxLength(100)
                .HasColumnType("nvarchar(100)");

            b.Property<DateTimeOffset?>("RevokedAt")
                .HasColumnType("datetimeoffset");

            b.Property<byte[]>("RowVersion")
                .IsConcurrencyToken()
                .IsRequired()
                .ValueGeneratedOnAddOrUpdate()
                .HasColumnType("rowversion");

            b.Property<string>("State")
                .IsRequired()
                .HasMaxLength(32)
                .HasColumnType("nvarchar(32)");

            b.Property<Guid?>("WorkerId")
                .HasColumnType("uniqueidentifier");

            b.HasKey("Id");

            b.HasIndex("AdmissionReceiptId")
                .IsUnique()
                .HasDatabaseName("IX_WorkerPortalSessions_AdmissionReceiptId")
                .HasFilter("[AdmissionReceiptId] IS NOT NULL");

            b.HasIndex("WorkerId");

            b.HasIndex("Purpose", "ExpiresAt")
                .HasDatabaseName("IX_WorkerPortalSessions_JoinIntentRedactionDue")
                .HasFilter("[IntentRedactedAt] IS NULL AND [CanonicalName] IS NOT NULL");

            b.HasIndex("CareTaskId", "InvitationGeneration", "State")
                .HasDatabaseName("IX_WorkerPortalSessions_Task_Gen_State");

            b.HasIndex("CareTaskId", "WorkerId", "Purpose", "State")
                .HasDatabaseName("IX_WorkerPortalSessions_Task_Worker_Purpose_State");

            b.ToTable("WorkerPortalSessions", null, t =>
            {
                t.HasCheckConstraint("CK_WorkerPortalSessions_AttemptMode", "[AttemptMode] IS NULL OR [AttemptMode] IN ('Join', 'ExplicitRejoin')");
                t.HasCheckConstraint("CK_WorkerPortalSessions_OutcomeKind", "[OutcomeKind] IS NULL OR [OutcomeKind] IN ('SessionCommitted', 'RecoveryPending')");
                t.HasCheckConstraint("CK_WorkerPortalSessions_Purpose", "[Purpose] IN ('WorkerJoin', 'WorkerRecovery', 'WorkerTask')");
                t.HasCheckConstraint("CK_WorkerPortalSessions_State", "[State] IN ('Active', 'Consumed', 'Revoked', 'Expired', 'Invalidated')");
            });
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.WorkerRejoinAdmissionReservation", b =>
        {
            b.Property<Guid>("Id")
                .HasColumnType("uniqueidentifier");

            b.Property<string>("AdmissionReceiptId")
                .IsRequired()
                .HasMaxLength(128)
                .HasColumnType("nvarchar(128)");

            b.Property<Guid>("BootstrapSessionId")
                .HasColumnType("uniqueidentifier");

            b.Property<Guid>("CareTaskId")
                .HasColumnType("uniqueidentifier");

            b.Property<Guid?>("ConsumedRequestId")
                .HasColumnType("uniqueidentifier");

            b.Property<DateTimeOffset>("CreatedAt")
                .HasColumnType("datetimeoffset");

            b.Property<Guid>("CreatedByUserId")
                .HasColumnType("uniqueidentifier");

            b.Property<DateTimeOffset>("ExpiresAt")
                .HasColumnType("datetimeoffset");

            b.Property<int>("InvitationGeneration")
                .HasColumnType("int");

            b.Property<string>("RestoreEpoch")
                .IsRequired()
                .HasMaxLength(64)
                .HasColumnType("nvarchar(64)");

            b.Property<byte[]>("RowVersion")
                .IsConcurrencyToken()
                .IsRequired()
                .ValueGeneratedOnAddOrUpdate()
                .HasColumnType("rowversion");

            b.Property<string>("State")
                .IsRequired()
                .HasMaxLength(32)
                .HasColumnType("nvarchar(32)");

            b.HasKey("Id");

            b.HasIndex("BootstrapSessionId")
                .HasDatabaseName("IX_WorkerRejoinAdmissionReservations_BootstrapSessionId");

            b.HasIndex("CareTaskId", "AdmissionReceiptId")
                .IsUnique()
                .HasDatabaseName("IX_WorkerRejoinAdmissionReservations_Task_Receipt");

            b.HasIndex("CareTaskId", "InvitationGeneration", "State", "ExpiresAt")
                .HasDatabaseName("IX_WorkerRejoinAdmissionReservations_Task_Gen_State_Exp");

            b.ToTable("WorkerRejoinAdmissionReservations", null, t =>
            {
                t.HasCheckConstraint("CK_WorkerRejoinAdmissionReservations_State", "[State] IN ('Reserved', 'Consumed', 'Expired', 'Invalidated')");
            });
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.WorkerRejoinRequest", b =>
        {
            b.Property<Guid>("Id")
                .HasColumnType("uniqueidentifier");

            b.Property<Guid>("CareTaskId")
                .HasColumnType("uniqueidentifier");

            b.Property<DateTimeOffset>("CreatedAt")
                .HasColumnType("datetimeoffset");

            b.Property<DateTimeOffset?>("DecidedAt")
                .HasColumnType("datetimeoffset");

            b.Property<Guid?>("DecidedByUserId")
                .HasColumnType("uniqueidentifier");

            b.Property<DateTimeOffset?>("EffectiveTerminalAt")
                .HasColumnType("datetimeoffset");

            b.Property<DateTimeOffset>("ExpiresAt")
                .HasColumnType("datetimeoffset");

            b.Property<int>("InvitationGeneration")
                .HasColumnType("int");

            b.Property<string>("IssuedRecoveryKid")
                .IsRequired()
                .HasMaxLength(64)
                .HasColumnType("nvarchar(64)");

            b.Property<DateTimeOffset?>("PiiDeleteDueAt")
                .HasColumnType("datetimeoffset");

            b.Property<DateTimeOffset?>("PiiRedactedAt")
                .HasColumnType("datetimeoffset");

            b.Property<DateTimeOffset>("RecoveryExpiresAt")
                .HasColumnType("datetimeoffset");

            b.Property<Guid>("RecoveryJti")
                .HasColumnType("uniqueidentifier");

            b.Property<Guid?>("RecoverySessionId")
                .HasColumnType("uniqueidentifier");

            b.Property<Guid?>("RedeemedSessionId")
                .HasColumnType("uniqueidentifier");

            b.Property<string>("RequestedName")
                .HasMaxLength(100)
                .HasColumnType("nvarchar(100)");

            b.Property<string>("RequestedPhone")
                .HasMaxLength(20)
                .HasColumnType("nvarchar(20)");

            b.Property<Guid>("RequesterBootstrapSid")
                .HasColumnType("uniqueidentifier");

            b.Property<Guid?>("ReservationId")
                .HasColumnType("uniqueidentifier");

            b.Property<string>("RestoreEpoch")
                .IsRequired()
                .HasMaxLength(64)
                .HasColumnType("nvarchar(64)");

            b.Property<byte[]>("RowVersion")
                .IsConcurrencyToken()
                .IsRequired()
                .ValueGeneratedOnAddOrUpdate()
                .HasColumnType("rowversion");

            b.Property<string>("SeatClass")
                .IsRequired()
                .HasMaxLength(32)
                .HasColumnType("nvarchar(32)");

            b.Property<Guid?>("SelectedWorkerId")
                .HasColumnType("uniqueidentifier");

            b.Property<string>("State")
                .IsRequired()
                .HasMaxLength(32)
                .HasColumnType("nvarchar(32)");

            b.HasKey("Id");

            b.HasIndex("PiiDeleteDueAt")
                .HasDatabaseName("IX_WorkerRejoinRequests_PiiRedactionDue")
                .HasFilter("[PiiDeleteDueAt] IS NOT NULL AND [PiiRedactedAt] IS NULL");

            b.HasIndex("ReservationId");

            b.HasIndex("SelectedWorkerId");

            b.HasIndex("CareTaskId", "InvitationGeneration", "RequesterBootstrapSid")
                .IsUnique()
                .HasDatabaseName("IX_WorkerRejoinRequests_Task_Gen_BootstrapSid");

            b.HasIndex("CareTaskId", "InvitationGeneration", "State", "CreatedAt", "Id")
                .HasDatabaseName("IX_WorkerRejoinRequests_ActiveQueue");

            b.ToTable("WorkerRejoinRequests", null, t =>
            {
                t.HasCheckConstraint("CK_WorkerRejoinRequests_SeatClass", "[SeatClass] IN ('Public', 'OwnerReserved')");
                t.HasCheckConstraint("CK_WorkerRejoinRequests_State", "[State] IN ('Pending', 'Approved', 'Denied', 'Redeemed', 'Expired', 'Invalidated')");
            });
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.WorkerSecurityRoot", b =>
        {
            b.Property<byte>("Id")
                .HasColumnType("tinyint");

            b.Property<string>("DeploymentId")
                .IsRequired()
                .HasMaxLength(64)
                .HasColumnType("nvarchar(64)");

            b.Property<string>("RestoreEpoch")
                .IsRequired()
                .HasMaxLength(64)
                .HasColumnType("nvarchar(64)");

            b.Property<DateTimeOffset>("UpdatedAt")
                .HasColumnType("datetimeoffset");

            b.HasKey("Id");

            b.ToTable("WorkerSecurityRoots");

            b.HasData(new
            {
                Id = (byte)1,
                DeploymentId = "default",
                RestoreEpoch = "epoch-1",
                UpdatedAt = new DateTimeOffset(2026, 11, 25, 0, 0, 0, TimeSpan.Zero),
            });
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.WorkerTaskSecurityState", b =>
        {
            b.Property<Guid>("CareTaskId")
                .HasColumnType("uniqueidentifier");

            b.Property<int>("InvitationGeneration")
                .HasColumnType("int");

            b.Property<bool>("IsClosed")
                .HasColumnType("bit");

            b.Property<string>("RestoreEpoch")
                .IsRequired()
                .HasMaxLength(64)
                .HasColumnType("nvarchar(64)");

            b.Property<byte[]>("RowVersion")
                .IsConcurrencyToken()
                .IsRequired()
                .ValueGeneratedOnAddOrUpdate()
                .HasColumnType("rowversion");

            b.Property<DateTimeOffset>("UpdatedAt")
                .HasColumnType("datetimeoffset");

            b.HasKey("CareTaskId");

            b.ToTable("WorkerTaskSecurityStates");
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.WorkerPortalSession", b =>
        {
            b.HasOne("HQSCare.Domain.Entities.CareTask", null)
                .WithMany()
                .HasForeignKey("CareTaskId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();

            b.HasOne("HQSCare.Domain.Entities.Worker", null)
                .WithMany()
                .HasForeignKey("WorkerId")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.WorkerRejoinAdmissionReservation", b =>
        {
            b.HasOne("HQSCare.Domain.Entities.WorkerPortalSession", null)
                .WithMany()
                .HasForeignKey("BootstrapSessionId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();

            b.HasOne("HQSCare.Domain.Entities.CareTask", null)
                .WithMany()
                .HasForeignKey("CareTaskId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.WorkerRejoinRequest", b =>
        {
            b.HasOne("HQSCare.Domain.Entities.CareTask", null)
                .WithMany()
                .HasForeignKey("CareTaskId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();

            b.HasOne("HQSCare.Domain.Entities.WorkerRejoinAdmissionReservation", null)
                .WithMany()
                .HasForeignKey("ReservationId")
                .OnDelete(DeleteBehavior.Restrict);

            b.HasOne("HQSCare.Domain.Entities.Worker", null)
                .WithMany()
                .HasForeignKey("SelectedWorkerId")
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity("HQSCare.Domain.Entities.WorkerTaskSecurityState", b =>
        {
            b.HasOne("HQSCare.Domain.Entities.CareTask", null)
                .WithMany()
                .HasForeignKey("CareTaskId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();
        });
    }
}
