using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.Services.Borrowing;
using LabTrack.Services.Inventory;

namespace LabTrack.Data;

/// <summary>
/// The demo data, small but enough to show every page: 3 laboratories, 10 equipment items and about
/// 30 borrow requests from four months ago to today. Today has something in every section of the lab's
/// Today page (to approve, to hand out with pick-up codes, out now, overdue, returned), one item came
/// back damaged (In repair), one request is partly returned, one has a reported problem, and there are
/// closed days (Physics Laboratory on Sundays, upcoming school holidays, a Robotics Lab inventory day).
/// Stock is kept consistent: Total = Available + In repair + units still out.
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

    /// <summary>Notification texts use this until the requests have their numbers (see FillReferences).</summary>
    public const string RefToken = "{ref}";

    public sealed class Bundle
    {
        public List<Laboratory> Labs { get; } = new();
        public List<Equipment> Equipment { get; } = new();
        public List<BorrowRequest> Requests { get; } = new();
        public List<Notification> Notifications { get; } = new();
        public List<ReturnRecord> ReturnRecords { get; } = new();
        public List<ProblemReport> ProblemReports { get; } = new();
        public List<ClosedDay> ClosedDays { get; } = new();
    }

    /// <summary>After the requests are saved (so they have ids): "{ref}" becomes "BR-00031".</summary>
    public static void FillReferences(IEnumerable<Notification> notifications)
    {
        foreach (var n in notifications)
        {
            var reference = n.BorrowRequest is { Id: > 0 } r ? r.ReferenceNo : "your request";
            n.Title = n.Title.Replace(RefToken, reference);
            n.Message = n.Message.Replace(RefToken, reference);
        }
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
        "Item is being calibrated this week."
    ];

    /// <summary>What happens to each past request, in order (about 5 a month).</summary>
    private enum Past { Returned, ReturnedLate, Rejected, CancelledByStudent, Expired }

    private static readonly Past[] PastOutcomes =
    [
        Past.Returned, Past.Returned, Past.ReturnedLate, Past.Returned, Past.Rejected,
        Past.Returned, Past.CancelledByStudent, Past.Returned, Past.Returned, Past.Returned,
        Past.Returned, Past.Expired, Past.Returned, Past.ReturnedLate, Past.Returned,
        Past.Rejected, Past.Returned, Past.Returned, Past.Returned, Past.CancelledByStudent,
        Past.Returned, Past.Returned, Past.Returned, Past.Returned
    ];

    /// <summary>School holidays shown on Closed days (the next time each comes around).</summary>
    private static readonly (int Month, int Day, string Name)[] Holidays =
    [
        (12, 25, "Christmas Day"),
        (12, 30, "Rizal Day"),
        (1, 1, "New Year's Day")
    ];

    /// <param name="uniqueCode">Returns a lab code that isn't taken yet (the seeder checks the database).</param>
    public static Bundle Build(DateTime nowUtc, TimeOnly returnTime, People people, Func<string, string> uniqueCode)
    {
        var bundle = new Bundle();
        var random = new Random(2026); // same demo data every time
        var nowLocal = LocalTime.FromUtc(nowUtc);
        var today = DateOnly.FromDateTime(nowLocal);
        var createdAt = nowUtc.AddDays(-200);
        var returnLabel = BorrowRules.FormatTime(returnTime);
        var students = people.StudentIds;

        // ---------- Laboratories (Physics is closed on Sundays) and equipment ----------
        var owners = new Dictionary<string, string?> { ["phy"] = people.PhysicsOrgId, ["robo"] = people.RoboticsOrgId, ["cl4"] = null };
        var labs = new Dictionary<string, Laboratory>();
        foreach (var s in LabSeeds)
        {
            var lab = new Laboratory
            {
                Name = s.Name, Code = uniqueCode(s.Code), Location = s.Location, Description = s.Description,
                OrganizationId = owners[s.Key], CreatedAt = createdAt,
                ClosedWeekdays = s.Key == "phy" ? LabCalendarRules.Mask([DayOfWeek.Sunday]) : 0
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
        Equipment Item(string name) => bundle.Equipment.First(e => e.Name == name);

        // ---------- helpers ----------
        DateTime At(DateOnly day, int hour, int minute) => LocalTime.ToUtc(day.ToDateTime(new TimeOnly(hour, minute)));
        DateTime NotFuture(DateTime utc) => utc > nowUtc ? nowUtc.AddMinutes(-5) : utc;
        string DeciderFor(string labKey) => owners[labKey] ?? people.AdminId;
        bool ClosedOn(string labKey, DateOnly day) => LabCalendarRules.IsClosedWeekday(labs[labKey].ClosedWeekdays, day.DayOfWeek);
        var labKeys = new[] { "phy", "robo", "cl4" };

        void Notify(string userId, NotificationType type, BorrowRequest? r, DateTime at, string title, string message) =>
            bundle.Notifications.Add(new Notification
            {
                UserId = userId, Type = type, BorrowRequest = r, CreatedAt = at, ReadAt = at < nowUtc.AddDays(-2) ? at.AddHours(1) : null,
                Title = title, Message = message
            });

        BorrowRequest NewRequest(string labKey, string borrowerId, BorrowerType type, DateOnly day, DateTime requestedAt,
                                 params (string Item, int Qty)[] lines)
        {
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
            if (lines.Length > 0)
            {
                foreach (var (name, qty) in lines)
                    request.Items.Add(new BorrowRequestItem { Equipment = Item(name), Quantity = qty });
                return request;
            }
            // Random items, never more than is on the shelf right now
            var lendable = itemsByLab[labKey].Where(e => e.Condition is EquipmentCondition.Good or EquipmentCondition.NeedsRepair).ToList();
            foreach (var item in lendable.OrderBy(_ => random.Next()).Take(Math.Min(lendable.Count, random.Next(1, 3))))
            {
                var qty = Math.Min(item.AvailableQuantity, random.Next(1, 4));
                if (qty >= 1) request.Items.Add(new BorrowRequestItem { Equipment = item, Quantity = qty });
            }
            if (request.Items.Count == 0)
                request.Items.Add(new BorrowRequestItem { Equipment = lendable.OrderByDescending(e => e.AvailableQuantity).First(), Quantity = 1 });
            return request;
        }

        string Describe(IEnumerable<(string Name, int Qty)> lines) => ReturnRules.DescribeItems(lines.ToList());
        string Items(BorrowRequest r) => Describe(r.Items.Select(i => (i.Equipment!.Name, i.Quantity)));

        void Approve(BorrowRequest r, string labKey, DateTime at, bool withCode = false)
        {
            r.Status = BorrowRequestStatus.Approved; r.DecidedAt = at; r.DecidedById = DeciderFor(labKey); r.UpdatedAt = at;
            if (withCode) r.PickUpCode = ReturnCheckRules.NewPickUpCode();
        }

        // Stock goes down at pick-up and back up when things come back fine (damaged units go to In repair)
        void Release(BorrowRequest r, DateTime at)
        {
            r.Status = BorrowRequestStatus.Borrowed; r.ReleasedAt = at; r.UpdatedAt = at;
            foreach (var line in r.Items) line.Equipment!.AvailableQuantity -= line.Quantity;
            Notify(r.BorrowerId, NotificationType.ReturnDeadline, r, at, $"Return by {returnLabel} today",
                $"You picked up {Items(r)}. Please return everything before {returnLabel} today ({RefToken}).");
        }

        // The lab records what came back: (item, fine, damaged). Anything not listed stays out.
        void RecordReturn(BorrowRequest r, string labKey, DateTime at, string? note, params (string Item, int Good, int Damaged)[] parts)
        {
            var lines = new List<ReturnLine>();
            foreach (var (name, good, damaged) in parts)
            {
                var line = r.Items.First(i => i.Equipment!.Name == name);
                var outstanding = ReturnCheckRules.Outstanding(line.Quantity, line.ReturnedQuantity, line.DamagedQuantity, line.MissingQuantity);
                lines.Add(new ReturnLine(0, name, outstanding, good, damaged, 0));
                line.ReturnedQuantity += good;
                line.DamagedQuantity += damaged;
                line.Equipment!.AvailableQuantity += good;
                line.Equipment.InRepairQuantity += damaged;
            }
            var summary = ReturnCheckRules.Describe(lines);
            bundle.ReturnRecords.Add(new ReturnRecord
            {
                BorrowRequest = r, RecordedAt = at, RecordedById = DeciderFor(labKey),
                GoodUnits = parts.Sum(p => p.Good), DamagedUnits = parts.Sum(p => p.Damaged), Summary = summary, Note = note
            });
            r.UpdatedAt = at;

            var stillOut = r.Items.Where(i => ReturnCheckRules.Outstanding(i.Quantity, i.ReturnedQuantity, i.DamagedQuantity, i.MissingQuantity) > 0).ToList();
            var labName = labs[labKey].Name;
            if (stillOut.Count == 0)
            {
                r.Status = BorrowRequestStatus.Returned; r.ReturnedAt = at;
                var late = at > r.DueAtUtc;
                if (parts.Any(p => p.Damaged > 0))
                    Notify(r.BorrowerId, NotificationType.RequestUpdate, r, at, "Return recorded, with a problem",
                        $"{labName} recorded {RefToken}: {summary}. Note: {note}");
                else
                    Notify(r.BorrowerId, NotificationType.RequestUpdate, r, at, "Items returned",
                        $"{labName} recorded the return of {Items(r)} ({RefToken}), {(late ? "late" : "on time")}. Thank you!");
            }
            else
            {
                var outText = Describe(stillOut.Select(i => (i.Equipment!.Name,
                    ReturnCheckRules.Outstanding(i.Quantity, i.ReturnedQuantity, i.DamagedQuantity, i.MissingQuantity))));
                Notify(r.BorrowerId, NotificationType.RequestUpdate, r, at, "Part of your items returned",
                    $"{labName} recorded {RefToken}: {summary}. Still out: {outText}. Please return it by {returnLabel}.");
            }
        }

        void ReturnAll(BorrowRequest r, string labKey, DateTime at) =>
            RecordReturn(r, labKey, at, null, r.Items.Select(i => (i.Equipment!.Name, i.Quantity, 0)).ToArray());

        // ---------- History: about 5 requests a month for the last four months, all finished ----------
        var outcome = 0;
        var firstMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-4);
        for (var month = firstMonth; month <= today; month = month.AddMonths(1))
        {
            var lastDay = month.AddMonths(1).AddDays(-1);
            if (lastDay >= today.AddDays(-2)) lastDay = today.AddDays(-2);
            if (lastDay < month) continue;
            var perMonth = Math.Max(1, (int)Math.Round(5.0 * (lastDay.Day) / DateTime.DaysInMonth(month.Year, month.Month)));

            for (var n = 0; n < perMonth && outcome < PastOutcomes.Length; n++)
            {
                // Mostly students; now and then an organization borrowing from another lab
                string borrowerId; BorrowerType type; string labKey;
                if (n == 2 && month.Month % 2 == 0)
                {
                    var physicsBorrows = random.Next(2) == 0;
                    (borrowerId, labKey) = physicsBorrows ? (people.PhysicsOrgId, "cl4") : (people.RoboticsOrgId, "phy");
                    type = BorrowerType.Organization;
                }
                else
                {
                    (borrowerId, type, labKey) = (students[random.Next(students.Count)], BorrowerType.Student, labKeys[random.Next(labKeys.Length)]);
                }

                var day = month.AddDays(random.Next(0, lastDay.DayNumber - month.DayNumber + 1));
                while (day.DayOfWeek == DayOfWeek.Sunday || ClosedOn(labKey, day)) day = day.AddDays(-1); // no borrowing on Sundays
                var requested = At(day, 7 + random.Next(0, 3), random.Next(0, 60));
                var r = NewRequest(labKey, borrowerId, type, day, requested);
                var decided = requested.AddMinutes(20 + random.Next(0, 60));

                switch (PastOutcomes[outcome++])
                {
                    case Past.Rejected:
                        r.Status = BorrowRequestStatus.Rejected;
                        r.DecidedAt = decided; r.DecidedById = DeciderFor(labKey); r.UpdatedAt = decided;
                        r.DecisionNote = RejectReasons[random.Next(RejectReasons.Length)];
                        Notify(r.BorrowerId, NotificationType.RequestUpdate, r, decided, "Request not approved",
                            $"{RefToken} for {Items(r)} from {labs[labKey].Name} was not approved: {r.DecisionNote}");
                        break;
                    case Past.CancelledByStudent:
                        r.Status = BorrowRequestStatus.Cancelled;
                        r.CancelledAt = requested.AddMinutes(15); r.UpdatedAt = r.CancelledAt.Value;
                        break;
                    case Past.Expired:
                        Approve(r, labKey, decided);
                        r.Status = BorrowRequestStatus.Cancelled;
                        r.CancelledAt = r.DueAtUtc; r.UpdatedAt = r.DueAtUtc;
                        r.DecisionNote = BorrowWorkflowRules.ExpiredNote(returnLabel);
                        Notify(r.BorrowerId, NotificationType.RequestUpdate, r, r.DueAtUtc, "Request expired",
                            $"{RefToken} for {Items(r)} from {labs[labKey].Name} wasn't picked up by {returnLabel}, so it was closed. You can request again tomorrow.");
                        break;
                    default:
                        Approve(r, labKey, decided);
                        var pickUp = At(day, 9 + random.Next(0, 3), random.Next(0, 60));
                        Release(r, pickUp > decided ? pickUp : decided.AddMinutes(10));
                        var late = PastOutcomes[outcome - 1] == Past.ReturnedLate;
                        var returned = late ? r.DueAtUtc.AddMinutes(25 + random.Next(0, 60)) : At(day, 14 + random.Next(0, 5), random.Next(0, 50));
                        if (returned >= r.DueAtUtc.AddMinutes(-60)) r.ReminderSentAt = r.DueAtUtc.AddMinutes(-60);
                        if (late) r.OverdueNoticeSentAt = r.DueAtUtc.AddMinutes(1);
                        ReturnAll(r, labKey, returned);
                        break;
                }
                bundle.Requests.Add(r);
            }
        }

        // ---------- Overdue: borrowed on the last open day before today, still not returned ----------
        {
            var day = today.AddDays(-1);
            while (ClosedOn("phy", day)) day = day.AddDays(-1);
            var r = NewRequest("phy", students[2], BorrowerType.Student, day, At(day, 12, 40), ("Digital Oscilloscope", 1), ("Vernier Caliper", 2));
            Approve(r, "phy", At(day, 13, 5));
            Release(r, At(day, 14, 0));
            r.ReminderSentAt = r.DueAtUtc.AddMinutes(-60);
            r.OverdueNoticeSentAt = r.DueAtUtc.AddMinutes(1);
            Notify(r.BorrowerId, NotificationType.ReturnReminder, r, r.ReminderSentAt.Value, $"Return by {returnLabel} today",
                $"Please return {Items(r)} to {labs["phy"].Name} before {returnLabel} today ({RefToken}).");
            Notify(r.BorrowerId, NotificationType.Overdue, r, r.OverdueNoticeSentAt.Value, "Your borrowed items are overdue",
                $"{Items(r)} from {labs["phy"].Name} should have been returned by {returnLabel}. Please return them as soon as possible ({RefToken}).");
            Notify(people.PhysicsOrgId, NotificationType.Overdue, r, r.OverdueNoticeSentAt.Value, $"{RefToken} is overdue",
                $"Luis Reyes has not returned {Items(r)} to {labs["phy"].Name} (due {returnLabel}).");
            bundle.Requests.Add(r);
        }

        // ---------- Today ----------
        // (A lab that is closed today gets its requests moved to Computer Laboratory 4.)
        string Open(string labKey) => ClosedOn(labKey, today) ? "cl4" : labKey;

        // Returned earlier today: one all fine, one with a damaged unit (goes to In repair)
        {
            var r = NewRequest("cl4", students[0], BorrowerType.Student, today, NotFuture(At(today, 7, 30)), ("Laptop", 1), ("HDMI Cable (3 m)", 1));
            Approve(r, "cl4", NotFuture(At(today, 7, 50)));
            Release(r, NotFuture(At(today, 8, 10)));
            ReturnAll(r, "cl4", NotFuture(At(today, 11, 40)));
            bundle.Requests.Add(r);
        }
        {
            var lab = Open("phy");
            var r = lab == "phy"
                ? NewRequest(lab, students[3], BorrowerType.Student, today, NotFuture(At(today, 7, 35)), ("Compound Microscope", 2), ("Vernier Caliper", 1))
                : NewRequest(lab, students[3], BorrowerType.Student, today, NotFuture(At(today, 7, 35)), ("Projector", 1), ("HDMI Cable (3 m)", 1));
            Approve(r, lab, NotFuture(At(today, 7, 55)));
            Release(r, NotFuture(At(today, 8, 20)));
            var (first, second) = (r.Items.First(), r.Items.Last());
            RecordReturn(r, lab, NotFuture(At(today, 11, 55)),
                lab == "phy" ? "One eyepiece is cracked." : "The lens cover is cracked.",
                (first.Equipment!.Name, first.Quantity - 1, 1), (second.Equipment!.Name, second.Quantity, 0));
            bundle.Requests.Add(r);
        }

        // Out now, due back tonight
        {
            // with a problem the student reported
            var lab = Open("phy");
            var r = lab == "phy"
                ? NewRequest(lab, students[0], BorrowerType.Student, today, NotFuture(At(today, 8, 15)), ("Digital Multimeter", 2), ("Vernier Caliper", 1))
                : NewRequest(lab, students[0], BorrowerType.Student, today, NotFuture(At(today, 8, 15)), ("Laptop", 1));
            Approve(r, lab, NotFuture(At(today, 8, 45)));
            Release(r, NotFuture(At(today, 9, 20)));
            var reportedAt = NotFuture(At(today, 10, 5));
            var item = r.Items.First().Equipment!;
            var message = item.Name == "Digital Multimeter" ? "The probe is loose and the reading jumps." : "The battery drains in under an hour.";
            bundle.ProblemReports.Add(new ProblemReport { BorrowRequest = r, Equipment = item, ReportedById = r.BorrowerId, Message = message, CreatedAt = reportedAt });
            r.UpdatedAt = reportedAt;
            Notify(DeciderFor(lab), NotificationType.ProblemReported, r, reportedAt, $"Problem reported on {RefToken}",
                $"Juan Dela Cruz: {item.Name}: \u201c{message}\u201d");
            bundle.Requests.Add(r);
        }
        {
            // partly returned: the Arduino kits are back, the servos are still out
            var r = NewRequest("robo", students[1], BorrowerType.Student, today, NotFuture(At(today, 8, 20)), ("Arduino Uno Starter Kit", 2), ("Servo Motor Pack", 3));
            Approve(r, "robo", NotFuture(At(today, 8, 50)));
            Release(r, NotFuture(At(today, 9, 30)));
            RecordReturn(r, "robo", NotFuture(At(today, 12, 30)), null, ("Arduino Uno Starter Kit", 2, 0));
            bundle.Requests.Add(r);
        }
        {
            // an organization borrowing from another lab
            var r = NewRequest("cl4", people.RoboticsOrgId, BorrowerType.Organization, today, NotFuture(At(today, 8, 25)), ("Projector", 1), ("HDMI Cable (3 m)", 2));
            Approve(r, "cl4", NotFuture(At(today, 8, 55)));
            Release(r, NotFuture(At(today, 9, 40)));
            bundle.Requests.Add(r);
        }

        // Waiting for the lab: today, or tomorrow if it's already late in the day
        var nextDay = TimeOnly.FromDateTime(nowLocal) < returnTime.AddHours(-1) ? today : today.AddDays(1);
        string OpenOn(string labKey) => ClosedOn(labKey, nextDay) ? "cl4" : labKey;
        {
            // approved, with pick-up codes (to hand out)
            foreach (var (student, lab, lines) in new[]
                     {
                         (5, OpenOn("robo"), new[] { ("Servo Motor Pack", 2), ("Arduino Uno Starter Kit", 1) }),
                         (1, "cl4", new[] { ("Laptop", 2) })
                     })
            {
                var items = itemsByLab[lab].Any(e => e.Name == lines[0].Item1) ? lines : new[] { ("Laptop", 1) };
                var r = NewRequest(lab, students[student], BorrowerType.Student, nextDay, nowUtc.AddMinutes(-(50 + student * 6)), items);
                Approve(r, lab, nowUtc.AddMinutes(-(15 + student)), withCode: true);
                Notify(r.BorrowerId, NotificationType.RequestUpdate, r, r.DecidedAt!.Value, "Request approved",
                    $"{RefToken}: pick up {Items(r)} at {labs[lab].Name} ({labs[lab].Location}) today. " +
                    $"Show pick-up code {ReturnCheckRules.FormatCode(r.PickUpCode!)} and return everything by {returnLabel}.");
                bundle.Requests.Add(r);
            }

            // pending (to approve)
            foreach (var (student, name, lab, lines) in new[]
                     {
                         (4, "Mark Garcia", OpenOn("phy"), new[] { ("Digital Multimeter", 1), ("Vernier Caliper", 2) }),
                         (3, "Chloe Sanchez", OpenOn("robo"), new[] { ("Arduino Uno Starter Kit", 1) })
                     })
            {
                var items = itemsByLab[lab].Any(e => e.Name == lines[0].Item1) ? lines : new[] { ("HDMI Cable (3 m)", 1) };
                var r = NewRequest(lab, students[student], BorrowerType.Student, nextDay, nowUtc.AddMinutes(-(20 + student * 4)), items);
                Notify(DeciderFor(lab), NotificationType.NewRequest, r, r.RequestedAt, $"New request {RefToken}",
                    $"{name} asks for {Items(r)} from {labs[lab].Name} today. Purpose: {r.Purpose}");
                bundle.Requests.Add(r);
            }
        }

        // ---------- Closed days: upcoming school holidays and a Robotics Lab inventory day ----------
        foreach (var (month, dayOfMonth, name) in Holidays)
        {
            var date = new DateOnly(today.Year, month, dayOfMonth);
            if (date <= today) date = date.AddYears(1);
            if (date > today.AddDays(60)) continue; // only the ones coming up soon
            bundle.ClosedDays.Add(new ClosedDay { LaboratoryId = null, Date = date, Reason = name, CreatedAt = nowUtc.AddDays(-3) });
        }
        var inventory = today.AddDays(4);
        bundle.ClosedDays.Add(new ClosedDay { Laboratory = labs["robo"], Date = inventory, Reason = "Inventory count", CreatedAt = nowUtc.AddDays(-2) });

        // BR numbers follow the order requests were made
        bundle.Requests.Sort((a, b) => a.RequestedAt.CompareTo(b.RequestedAt));
        return bundle;
    }
}
