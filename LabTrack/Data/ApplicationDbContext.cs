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

    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Creates the Identity tables (AspNetUsers, AspNetRoles, ...). Must run first.
        base.OnModelCreating(builder);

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

            item.ToTable(t => t.HasCheckConstraint(
                "CK_Equipment_Quantities",
                "\"TotalQuantity\" >= 1 AND \"AvailableQuantity\" >= 0 AND \"AvailableQuantity\" <= \"TotalQuantity\""));
        });
    }
}
