using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.Services.Borrowing;

namespace LabTrack.Data;

/// <summary>
/// The demo data: 3 laboratories, 10 equipment items, and about 60 borrow requests over the last
/// six months in every status (pending, approved, borrowed, overdue, returned, rejected, cancelled).
/// Stock is kept consistent: units out on borrowed requests are subtracted from AvailableQuantity.
/// Used by DemoDataSeeder. Development only.
/// </summary>
public static class DemoDataPlan
{
    public const string Password = "Demo@12345";

    public sealed record DemoAccount(string Email, string Name, string? StudentId, string? CharterCode);

    public static readonly DemoAccount PhysicsSociety = new("physics.society@labtrack.local", "Physics Society", null, "ORG-11");
    public static readonly DemoAccount RoboticsClub = new("robotics.club@labtrack.local", "Robotics Club", null, "ORG-23");

    public static readonly DemoAccount[] Students =
    [
        new("juan.delacruz@labtrack.local", "Juan Dela Cruz", "26857575", null),
        new("maria.santos@labtrack.local", "Maria Santos", "25012345", null),
        new("luis.reyes@labtrack.local", "Luis Reyes", "26000451", null),
        new("chloe.sanchez@labtrack.local", "Chloe Sanchez", "24001182", null),
        new("mark.garcia@labtrack.local", "Mark Garcia", "25000789", null),
        new("ana.ramos@labtrack.local", "Ana Ramos", "26004021", null)
    ];

    // ---------------------------------------------------------------- Users module

    /// <summary>Student details (course, year level, birthday, contact number, address).</summary>
    public sealed record StudentProfile(string Email, string FirstName, string LastName, string Course, int YearLevel,
                                        DateOnly BirthDate, string Phone, string Address, int RegisteredDaysAgo);

    public static readonly StudentProfile[] StudentProfiles =
    [
        new("juan.delacruz@labtrack.local", "Juan", "Dela Cruz", "BS Information Technology", 1, new(2008, 3, 14), "09171234567", "123 Rizal St., Brgy. San Isidro, Quezon City", 150),
        new("maria.santos@labtrack.local", "Maria", "Santos", "BS Computer Science", 2, new(2007, 7, 2), "09182345678", "45 Mabini St., Malate, Manila", 140),
        new("luis.reyes@labtrack.local", "Luis", "Reyes", "BS Computer Engineering", 1, new(2007, 11, 21), "09193456789", "12 Bonifacio Ave., Caloocan City", 120),
        new("chloe.sanchez@labtrack.local", "Chloe", "Sanchez", "BS Mechanical Engineering", 3, new(2005, 5, 9), "09204567890", "88 Luna St., Pasig City", 110),
        new("mark.garcia@labtrack.local", "Mark", "Garcia", "BS Electronics Engineering", 2, new(2006, 9, 30), "09215678901", "7 Aguinaldo St., Marikina City", 95),
        new("ana.ramos@labtrack.local", "Ana", "Ramos", "BS Physics", 1, new(2008, 1, 17), "09226789012", "301 Del Pilar St., Makati City", 60)
    ];

    /// <summary>Contact numbers and sign-up dates for the two demo organizations.</summary>
    public static readonly (string Email, string Phone, int RegisteredDaysAgo)[] OrganizationProfiles =
    [
        (PhysicsSociety.Email, "09170001111", 170),
        (RoboticsClub.Email, "09170002222", 165)
    ];

    /// <summary>Accounts that show every Users case: waiting for approval, rejected, deactivated, brand new.</summary>
    public sealed record ExtraAccount(DemoAccount Account, AccountState State, string? Note, int RegisteredDaysAgo, string? Phone, StudentProfile? Profile);

    /// <summary>When this account exists, the Users demo accounts are already loaded.</summary>
    public const string UsersMarkerEmail = "chess.club@labtrack.local";

    public static readonly ExtraAccount[] ExtraAccounts =
    [
        new(new(UsersMarkerEmail, "Chess Club", null, "ORG-31"), AccountState.Pending, null, 1, "09248901234", null),
        new(new("astronomy.society@labtrack.local", "Astronomy Society", null, "ORG-35"), AccountState.Pending, null, 0, null, null),
        new(new("gaming.guild@labtrack.local", "Gaming Guild", null, "ORG-40"), AccountState.Rejected, "Not a recognized campus organization.", 5, null, null),
        new(new("paolo.mendoza@labtrack.local", "Paolo Mendoza", "22004567", null), AccountState.Deactivated, "Graduated in 2026.", 160, null,
            new("paolo.mendoza@labtrack.local", "Paolo", "Mendoza", "BS Computer Science", 4, new(2004, 2, 11), "09259012345", "56 Quezon Blvd., Quiapo, Manila", 160)),
        new(new("bea.villanueva@labtrack.local", "Bea Villanueva", "26011223", null), AccountState.Active, null, 0, null,
            new("bea.villanueva@labtrack.local", "Bea", "Villanueva", "BS Information Technology", 1, new(2008, 6, 5), "09260123456", "19 Kalayaan Ave., Quezon City", 0))
    ];

    /// <summary>Account ids created by the seeder.</summary>
    public sealed record People(string AdminId, string PhysicsOrgId, string RoboticsOrgId, IReadOnlyList<string> StudentIds);

    public sealed class Bundle
    {
        public List<Laboratory> Labs { get; } = new();
        public List<Equipment> Equipment { get; } = new();
        public List<BorrowRequest> Requests { get; } = new();
        public List<Notification> Notifications { get; } = new();
    }

    private sealed record LabSeed(string Key, string Name, string Code, string Location, string Description);
    private sealed record ItemSeed(string Lab, string Name, int CategoryId, string? Brand, string? Model, int Qty, EquipmentCondition Condition, string Location);

    private static readonly LabSeed[] LabSeeds =
    [
        new("phy", "Physics Laboratory", "PHY-101", "Science Building, Room 204", "Optics, electricity and mechanics experiments."),
        new("robo", "Robotics Lab", "ROBO-1", "Engineering Building, Room 110", "Microcontrollers, motors and prototyping tools."),
        new("cl4", "Computer Laboratory 4", "CL-4", "IT Building, Room 104", "Laptops and presentation equipment.")
    ];

    private static readonly ItemSeed[] ItemSeeds =
    [
        new("phy", "Compound Microscope", 3, "Olympus", "CX23", 12, EquipmentCondition.Good, "Cabinet A"),
        new("phy", "Digital Multimeter", 1, "Fluke", "117", 10, EquipmentCondition.Good, "Cabinet B, Shelf 2"),
        new("phy", "Digital Oscilloscope", 1, "Rigol", "DS1054Z", 4, EquipmentCondition.NeedsRepair, "Bench 3"),
        new("phy", "Vernier Caliper", 6, "Mitutoyo", "530-104", 15, EquipmentCondition.Good, "Drawer 4"),
        new("robo", "Arduino Uno Starter Kit", 2, "Arduino", "Uno R3", 20, EquipmentCondition.Good, "Shelf 1"),
        new("robo", "Servo Motor Pack", 2, "TowerPro", "SG90", 30, EquipmentCondition.Good, "Bin 6"),
        new("robo", "Soldering Station", 6, "Hakko", "FX-888D", 6, EquipmentCondition.UnderMaintenance, "Bench 1"),
        new("cl4", "Laptop", 5, "Lenovo", "ThinkPad E14", 15, EquipmentCondition.Good, "Charging cart"),
        new("cl4", "Projector", 7, "Epson", "EB-X51", 3, EquipmentCondition.Good, "Cabinet C"),
        new("cl4", "HDMI Cable (3 m)", 5, null, null, 25, EquipmentCondition.Good, "Drawer 1")
    ];

    private static readonly string[] Purposes =
    [
        "Physics 101 laboratory activity",
        "Group project prototype",
        "Thesis data gathering",
        "Class presentation",
        "Robotics competition practice",
        "Electronics workshop",
        "Org seminar setup",
        "Make-up laboratory session"
    ];

    private static readonly string[] RejectReasons =
    [
        "All units are reserved for a class on that day.",
        "Please request at least one day ahead for this item.",
        "Item is being calibrated this week."
    ];

    /// <param name="uniqueCode">Returns a lab code that isn't taken yet (the seeder checks the database).</param>
    public static Bundle Build(DateTime nowUtc, TimeOnly returnTime, People people, Func<string, string> uniqueCode)
    {
        var bundle = new Bundle();
        var random = new Random(2026); // same demo data every time
        var nowLocal = LocalTime.FromUtc(nowUtc);
        var today = DateOnly.FromDateTime(nowLocal);
        var createdAt = nowUtc.AddDays(-200);

        // ---------- Laboratories and equipment ----------
        var owners = new Dictionary<string, string?> { ["phy"] = people.PhysicsOrgId, ["robo"] = people.RoboticsOrgId, ["cl4"] = null };
        var labs = new Dictionary<string, Laboratory>();
        foreach (var s in LabSeeds)
        {
            var lab = new Laboratory
            {
                Name = s.Name, Code = uniqueCode(s.Code), Location = s.Location, Description = s.Description,
                OrganizationId = owners[s.Key], CreatedAt = createdAt
            };
            labs[s.Key] = lab;
            bundle.Labs.Add(lab);
        }

        var itemsByLab = new Dictionary<string, List<Equipment>>();
        foreach (var s in ItemSeeds)
        {
            var item = new Equipment
            {
                Name = s.Name, CategoryId = s.CategoryId, Brand = s.Brand, Model = s.Model,
                TotalQuantity = s.Qty, AvailableQuantity = s.Qty, Condition = s.Condition, Location = s.Location,
                Laboratory = labs[s.Lab], CreatedAt = createdAt, UpdatedAt = createdAt
            };
            bundle.Equipment.Add(item);
            (itemsByLab.TryGetValue(s.Lab, out var list) ? list : itemsByLab[s.Lab] = new List<Equipment>()).Add(item);
        }

        // ---------- helpers ----------
        DateTime At(DateOnly day, int hour, int minute) => LocalTime.ToUtc(day.ToDateTime(new TimeOnly(hour, minute)));
        DateTime NotFuture(DateTime utc) => utc > nowUtc ? nowUtc.AddMinutes(-5) : utc;
        string DeciderFor(string labKey) => owners[labKey] ?? people.AdminId;
        var labKeys = new[] { "phy", "robo", "cl4" };

        BorrowRequest NewRequest(string labKey, string borrowerId, BorrowerType type, DateOnly day, DateTime requestedAt)
        {
            var lendable = itemsByLab[labKey].Where(e => e.Condition is EquipmentCondition.Good or EquipmentCondition.NeedsRepair).ToList();
            var count = Math.Min(lendable.Count, random.Next(1, 4));
            var request = new BorrowRequest
            {
                BorrowerId = borrowerId,
                BorrowerType = type,
                Laboratory = labs[labKey],
                Purpose = Purposes[random.Next(Purposes.Length)],
                BorrowDate = day,
                DueAtUtc = BorrowRules.DueAtUtc(day, returnTime),
                RequestedAt = requestedAt,
                UpdatedAt = requestedAt
            };
            // Never ask for more than is on the shelf right now
            foreach (var item in lendable.OrderBy(_ => random.Next()).Take(count))
            {
                var qty = Math.Min(item.AvailableQuantity, random.Next(1, 4));
                if (qty >= 1)
                    request.Items.Add(new BorrowRequestItem { Equipment = item, Quantity = qty });
            }
            if (request.Items.Count == 0)
            {
                var best = lendable.OrderByDescending(e => e.AvailableQuantity).First();
                request.Items.Add(new BorrowRequestItem { Equipment = best, Quantity = 1 });
            }
            return request;
        }

        (string Id, BorrowerType Type, string LabKey) PickBorrower()
        {
            // Mostly students; sometimes an organization borrowing from ANOTHER lab.
            if (random.Next(6) == 0)
            {
                var org = random.Next(2) == 0 ? (people.PhysicsOrgId, "phy") : (people.RoboticsOrgId, "robo");
                var otherLabs = labKeys.Where(k => k != org.Item2).ToArray();
                return (org.Item1, BorrowerType.Organization, otherLabs[random.Next(otherLabs.Length)]);
            }
            return (people.StudentIds[random.Next(people.StudentIds.Count)], BorrowerType.Student, labKeys[random.Next(labKeys.Length)]);
        }

        void Approve(BorrowRequest r, string labKey, DateTime at) { r.Status = BorrowRequestStatus.Approved; r.DecidedAt = at; r.DecidedById = DeciderFor(labKey); r.UpdatedAt = at; }

        // Stock goes down when items are picked up and back up when they are returned.
        void Return(BorrowRequest r, DateTime at)
        {
            r.Status = BorrowRequestStatus.Returned; r.ReturnedAt = at; r.UpdatedAt = at;
            foreach (var line in r.Items) line.Equipment!.AvailableQuantity += line.Quantity;
        }

        void Release(BorrowRequest r, DateTime at)
        {
            r.Status = BorrowRequestStatus.Borrowed; r.ReleasedAt = at; r.UpdatedAt = at;
            foreach (var line in r.Items) line.Equipment!.AvailableQuantity -= line.Quantity;
            bundle.Notifications.Add(new Notification
            {
                UserId = r.BorrowerId, Type = NotificationType.ReturnDeadline, BorrowRequest = r, CreatedAt = at,
                Title = $"Return by {BorrowRules.FormatTime(returnTime)} today",
                Message = $"You picked up {Describe(r)}. Please return everything before {BorrowRules.FormatTime(returnTime)} today."
            });
        }

        // ---------- History: past months, all finished ----------
        for (var monthsAgo = 5; monthsAgo >= 0; monthsAgo--)
        {
            var month = new DateOnly(today.Year, today.Month, 1).AddMonths(-monthsAgo);
            var lastDay = monthsAgo == 0 ? today.AddDays(-2) : month.AddMonths(1).AddDays(-1);
            if (lastDay < month) continue; // first days of the current month
            var perMonth = 4 + random.Next(0, 7) + (6 - monthsAgo); // gentle upward trend

            for (var n = 0; n < perMonth; n++)
            {
                var day = month.AddDays(random.Next(0, lastDay.DayNumber - month.DayNumber + 1));
                var (borrowerId, type, labKey) = PickBorrower();
                var requested = At(day.AddDays(-random.Next(0, 3)), 7 + random.Next(0, 4), random.Next(0, 60));
                var r = NewRequest(labKey, borrowerId, type, day, requested);
                var roll = random.Next(100);

                if (roll < 8)
                {
                    r.Status = BorrowRequestStatus.Rejected;
                    r.DecidedAt = requested.AddMinutes(30 + random.Next(0, 90));
                    r.DecidedById = DeciderFor(labKey);
                    r.DecisionNote = RejectReasons[random.Next(RejectReasons.Length)];
                    r.UpdatedAt = r.DecidedAt.Value;
                }
                else if (roll < 14)
                {
                    r.Status = BorrowRequestStatus.Cancelled;
                    r.CancelledAt = requested.AddMinutes(20 + random.Next(0, 60));
                    r.UpdatedAt = r.CancelledAt.Value;
                }
                else
                {
                    Approve(r, labKey, requested.AddMinutes(20 + random.Next(0, 60)));
                    var pickUp = At(day, 9 + random.Next(0, 4), random.Next(0, 60));
                    var released = pickUp > r.DecidedAt!.Value ? pickUp : r.DecidedAt.Value.AddMinutes(10);
                    Release(r, released);
                    var late = random.Next(10) == 0;
                    var returned = late
                        ? r.DueAtUtc.AddMinutes(10 + random.Next(0, 90))
                        : At(day, 14 + random.Next(0, 6), random.Next(0, 50));
                    if (returned >= r.DueAtUtc.AddMinutes(-60))
                        r.ReminderSentAt = r.DueAtUtc.AddMinutes(-60);
                    if (late)
                        r.OverdueNoticeSentAt = r.DueAtUtc.AddMinutes(1);
                    Return(r, returned);
                }
                bundle.Requests.Add(r);
            }
        }

        // ---------- Yesterday: one request still not returned (overdue) ----------
        {
            var day = today.AddDays(-1);
            var r = NewRequest("phy", people.StudentIds[2], BorrowerType.Student, day, At(day, 12, 40));
            Approve(r, "phy", At(day, 13, 5));
            Release(r, At(day, 14, 0));
            r.ReminderSentAt = r.DueAtUtc.AddMinutes(-60);
            r.OverdueNoticeSentAt = r.DueAtUtc.AddMinutes(1);
            AddNotice(r, NotificationType.ReturnReminder, r.ReminderSentAt.Value, $"Return by {BorrowRules.FormatTime(returnTime)} today",
                $"Please return {Describe(r)} to {r.Laboratory!.Name} before {BorrowRules.FormatTime(returnTime)} today.");
            AddNotice(r, NotificationType.Overdue, r.OverdueNoticeSentAt.Value, "Your borrowed items are overdue",
                $"{Describe(r)} from {r.Laboratory!.Name} should have been returned by {BorrowRules.FormatTime(returnTime)}.");
            bundle.Notifications.Add(new Notification
            {
                UserId = people.PhysicsOrgId, Type = NotificationType.Overdue, BorrowRequest = r, CreatedAt = r.OverdueNoticeSentAt.Value,
                Title = "A request is overdue", Message = $"{Describe(r)} borrowed yesterday has not been returned."
            });
            bundle.Requests.Add(r);
        }

        // ---------- Today ----------
        // Returned earlier today
        foreach (var (student, lab) in new[] { (0, "cl4"), (3, "phy") })
        {
            var r = NewRequest(lab, people.StudentIds[student], BorrowerType.Student, today, NotFuture(At(today, 7, 30)));
            Approve(r, lab, NotFuture(At(today, 7, 50)));
            Release(r, NotFuture(At(today, 8, 10)));
            Return(r, NotFuture(At(today, 11, 40)));
            bundle.Requests.Add(r);
        }

        // Out right now, due back tonight (the background service sends the reminder)
        foreach (var (who, type, lab) in new[]
                 {
                     (people.StudentIds[0], BorrowerType.Student, "phy"),
                     (people.StudentIds[1], BorrowerType.Student, "robo"),
                     (people.RoboticsOrgId, BorrowerType.Organization, "cl4")
                 })
        {
            var r = NewRequest(lab, who, type, today, NotFuture(At(today, 8, 15)));
            Approve(r, lab, NotFuture(At(today, 8, 45)));
            Release(r, NotFuture(At(today, 9, 20)));
            bundle.Requests.Add(r);
        }

        // Waiting for the lab: borrow later today, or tomorrow if it's already past the return time
        var nextDay = TimeOnly.FromDateTime(nowLocal) < returnTime.AddHours(-1) ? today : today.AddDays(1);
        foreach (var (student, lab, approve) in new[] { (4, "phy", false), (5, "robo", false), (1, "cl4", true), (2, "robo", true) })
        {
            var r = NewRequest(lab, people.StudentIds[student], BorrowerType.Student, nextDay, nowUtc.AddMinutes(-(40 + student * 7)));
            if (approve) Approve(r, lab, nowUtc.AddMinutes(-(10 + student)));
            bundle.Requests.Add(r);
        }

        // BR numbers follow the order requests were made
        bundle.Requests.Sort((a, b) => a.RequestedAt.CompareTo(b.RequestedAt));
        return bundle;

        void AddNotice(BorrowRequest r, NotificationType type, DateTime at, string title, string message) =>
            bundle.Notifications.Add(new Notification { UserId = r.BorrowerId, Type = type, BorrowRequest = r, CreatedAt = at, Title = title, Message = message });
    }

    private static string Describe(BorrowRequest r)
    {
        var lines = r.Items.ToList();
        if (lines.Count == 0) return "your items";
        var more = lines.Count > 1 ? $" and {lines.Count - 1} more {(lines.Count == 2 ? "item" : "items")}" : "";
        return $"{lines[0].Equipment!.Name} ×{lines[0].Quantity}{more}";
    }
}
