using System.ComponentModel.DataAnnotations;

namespace LabTrack.Models;

/// <summary>Equipment type, e.g. "Measurement &amp; Testing". Seeded by the migration.</summary>
public class EquipmentCategory
{
    public int Id { get; set; }

    [Required, MaxLength(60)]
    public string Name { get; set; } = string.Empty;

    public ICollection<Equipment> Equipment { get; set; } = new List<Equipment>();

    /// <summary>Categories created with the database (see ApplicationDbContext.OnModelCreating).</summary>
    public static readonly (int Id, string Name)[] Defaults =
    [
        (1, "Measurement & Testing"),
        (2, "Electronics & Components"),
        (3, "Microscopy & Optics"),
        (4, "Glassware & Lab Supplies"),
        (5, "Computers & Peripherals"),
        (6, "Tools & Hardware"),
        (7, "Audio-Visual"),
        (8, "Others")
    ];
}
