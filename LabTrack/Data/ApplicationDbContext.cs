using LabTrack.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LabTrack.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Laboratory> Laboratories => Set<Laboratory>();
    public DbSet<EquipmentCategory> EquipmentCategories => Set<EquipmentCategory>();
    public DbSet<Equipment> Equipment => Set<Equipment>();
    public DbSet<BorrowRequest> BorrowRequests => Set<BorrowRequest>();
    public DbSet<BorrowRequestItem> BorrowRequestItems => Set<BorrowRequestItem>();
    public DbSet<ReturnRecord> ReturnRecords => Set<ReturnRecord>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<ReportRun> ReportRuns => Set<ReportRun>();
    public DbSet<ClosedDay> ClosedDays => Set<ClosedDay>();
    public DbSet<ProblemReport> ProblemReports => Set<ProblemReport>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Creates the Identity tables (AspNetUsers, AspNetRoles, ...). Must run first.
        base.OnModelCreating(builder);

        // ---------- Users: Student ID is unique (several NULLs are allowed in SQLite) ----------
        builder.Entity<ApplicationUser>(user =>
        {
            user.HasIndex(u => u.StudentId).IsUnique();
        });

        // ---------- Laboratory: one Organization -> many Laboratories ----------
        // NOCASE = SQLite's case-insensitive text order, so "arduino" sorts next to "Arduino".
        // (If you switch to SQL Server, remove the UseCollation lines: SQL Server is case-insensitive by default.)
        builder.Entity<Laboratory>(lab =>
        {
            lab.Property(l => l.Name).UseCollation("NOCASE");
            lab.HasIndex(l => l.Code).IsUnique();

            lab.HasOne(l => l.Organization)
               .WithMany(u => u.Laboratories)
               .HasForeignKey(l => l.OrganizationId)
               .OnDelete(DeleteBehavior.SetNull); // deleting an org account keeps its labs (Admin-managed)
        });

        // ---------- EquipmentCategory: fixed starter list ----------
        builder.Entity<EquipmentCategory>(category =>
        {
            category.HasIndex(c => c.Name).IsUnique();
            category.HasData(EquipmentCategory.Defaults.Select(d => (object)new { d.Id, d.Name }));
        });

        // ---------- Equipment: many per Laboratory and per Category ----------
        builder.Entity<Equipment>(item =>
        {
            item.Ignore(e => e.BorrowedQuantity); // calculated, not stored
            item.Property(e => e.Name).UseCollation("NOCASE");

            item.Property(e => e.Condition)
                .HasConversion<string>()   // stored as readable text, e.g. "NeedsRepair"
                .HasMaxLength(30);

            item.HasOne(e => e.Laboratory)
                .WithMany(l => l.Equipment)
                .HasForeignKey(e => e.LaboratoryId)
                .OnDelete(DeleteBehavior.Restrict); // a lab with equipment can't be deleted

            item.HasOne(e => e.Category)
                .WithMany(c => c.Equipment)
                .HasForeignKey(e => e.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            item.HasIndex(e => new { e.LaboratoryId, e.Name });

            // On the shelf + set aside for repair never exceeds what the lab owns.
            // TotalQuantity can reach 0 when every unit was reported missing.
            item.ToTable(t => t.HasCheckConstraint(
                "CK_Equipment_Quantities",
                "\"TotalQuantity\" >= 0 AND \"AvailableQuantity\" >= 0 AND \"InRepairQuantity\" >= 0 AND \"AvailableQuantity\" + \"InRepairQuantity\" <= \"TotalQuantity\""));
        });

        // ---------- BorrowRequest: one borrower, one laboratory, many items ----------
        builder.Entity<BorrowRequest>(request =>
        {
            request.Ignore(r => r.ReferenceNo); // "BR-00012" is calculated from Id

            request.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
            request.Property(r => r.BorrowerType).HasConversion<string>().HasMaxLength(20);

            request.HasOne(r => r.Borrower)
                   .WithMany()
                   .HasForeignKey(r => r.BorrowerId)
                   .OnDelete(DeleteBehavior.Restrict); // keep history: a borrower with requests can't be deleted

            request.HasOne(r => r.DecidedBy)
                   .WithMany()
                   .HasForeignKey(r => r.DecidedById)
                   .OnDelete(DeleteBehavior.SetNull);

            request.HasOne(r => r.Laboratory)
                   .WithMany()
                   .HasForeignKey(r => r.LaboratoryId)
                   .OnDelete(DeleteBehavior.Restrict);

            // Speeds up the lists, the dashboard and the 9 PM reminder check
            request.HasIndex(r => new { r.Status, r.DueAtUtc });
            request.HasIndex(r => r.RequestedAt);
            request.HasIndex(r => r.BorrowerId);
        });

        // ---------- BorrowRequestItem: the many-to-many link to Equipment ----------
        builder.Entity<BorrowRequestItem>(line =>
        {
            line.HasOne(i => i.BorrowRequest)
                .WithMany(r => r.Items)
                .HasForeignKey(i => i.BorrowRequestId)
                .OnDelete(DeleteBehavior.Cascade);

            line.HasOne(i => i.Equipment)
                .WithMany()
                .HasForeignKey(i => i.EquipmentId)
                .OnDelete(DeleteBehavior.Restrict); // equipment with borrowing history can't be deleted

            line.HasIndex(i => new { i.BorrowRequestId, i.EquipmentId }).IsUnique(); // each item once per request

            line.Ignore(i => i.OutstandingQuantity); // calculated, not stored

            line.ToTable(t =>
            {
                t.HasCheckConstraint("CK_BorrowRequestItem_Quantity", "\"Quantity\" >= 1");
                // What came back never exceeds what was borrowed
                t.HasCheckConstraint("CK_BorrowRequestItem_Returns",
                    "\"ReturnedQuantity\" >= 0 AND \"DamagedQuantity\" >= 0 AND \"MissingQuantity\" >= 0 " +
                    "AND \"ReturnedQuantity\" + \"DamagedQuantity\" + \"MissingQuantity\" <= \"Quantity\"");
            });
        });

        // ---------- ReturnRecord: each time the lab recorded items coming back ----------
        builder.Entity<ReturnRecord>(record =>
        {
            record.HasOne(x => x.BorrowRequest)
                  .WithMany(r => r.ReturnRecords)
                  .HasForeignKey(x => x.BorrowRequestId)
                  .OnDelete(DeleteBehavior.Cascade);

            record.HasOne(x => x.RecordedBy)
                  .WithMany()
                  .HasForeignKey(x => x.RecordedById)
                  .OnDelete(DeleteBehavior.SetNull); // keep the history if the account is deleted

            record.HasIndex(x => x.BorrowRequestId);
        });

        // ---------- Notification ----------
        builder.Entity<Notification>(note =>
        {
            note.Property(n => n.Type).HasConversion<string>().HasMaxLength(30);

            note.HasOne(n => n.User)
                .WithMany()
                .HasForeignKey(n => n.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            note.HasOne(n => n.BorrowRequest)
                .WithMany()
                .HasForeignKey(n => n.BorrowRequestId)
                .OnDelete(DeleteBehavior.SetNull);

            // Who sent it by hand (Returns & Overdue "Send reminder"); null = sent automatically
            note.HasOne(n => n.Sender)
                .WithMany()
                .HasForeignKey(n => n.SenderId)
                .OnDelete(DeleteBehavior.SetNull);

            note.HasIndex(n => new { n.UserId, n.ReadAt });
        });

        // ---------- ReportRun: Report History on the Reports page ----------
        builder.Entity<ReportRun>(run =>
        {
            // Stored as readable text, e.g. "BorrowingLog", "Pdf", "First"
            run.Property(r => r.Report).HasConversion<string>().HasMaxLength(30);
            run.Property(r => r.Format).HasConversion<string>().HasMaxLength(10);
            run.Property(r => r.Term).HasConversion<string>().HasMaxLength(20);

            run.HasOne(r => r.GeneratedBy)
               .WithMany()
               .HasForeignKey(r => r.GeneratedById)
               .OnDelete(DeleteBehavior.SetNull); // the report stays in the history

            run.HasIndex(r => r.GeneratedAt);
            run.HasIndex(r => r.GeneratedById);
        });

        // ---------- ClosedDay: school holidays (no laboratory) and a laboratory's own closed dates ----------
        builder.Entity<ClosedDay>(day =>
        {
            day.HasOne(d => d.Laboratory)
               .WithMany()
               .HasForeignKey(d => d.LaboratoryId)
               .OnDelete(DeleteBehavior.Cascade); // a deleted lab's closed dates go with it

            day.HasIndex(d => new { d.Date, d.LaboratoryId });
        });

        // ---------- ProblemReport: "Something wrong?" from the borrower while the items are out ----------
        builder.Entity<ProblemReport>(problem =>
        {
            problem.HasOne(p => p.BorrowRequest)
                   .WithMany()
                   .HasForeignKey(p => p.BorrowRequestId)
                   .OnDelete(DeleteBehavior.Cascade);

            problem.HasOne(p => p.Equipment)
                   .WithMany()
                   .HasForeignKey(p => p.EquipmentId)
                   .OnDelete(DeleteBehavior.SetNull); // the report stays ("Not sure / more than one")

            problem.HasOne(p => p.ReportedBy)
                   .WithMany()
                   .HasForeignKey(p => p.ReportedById)
                   .OnDelete(DeleteBehavior.Restrict); // keep history, like borrow requests

            problem.HasIndex(p => p.BorrowRequestId);
        });
    }
}
