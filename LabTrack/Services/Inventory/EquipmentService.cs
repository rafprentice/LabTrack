using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using LabTrack.Data;
using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.Services.Admin;
using LabTrack.Services.Notifications;
using LabTrack.ViewModels;
using LabTrack.ViewModels.Inventory;
using Microsoft.EntityFrameworkCore;

namespace LabTrack.Services.Inventory;

public interface IEquipmentService
{
    Task<EquipmentIndexViewModel> GetIndexAsync(EquipmentQuery query, UserScope scope, CancellationToken ct = default);
    Task<EquipmentDetailsViewModel?> GetDetailsAsync(int id, UserScope scope, CancellationToken ct = default);

    Task<EquipmentFormViewModel> NewFormAsync(UserScope scope, int? laboratoryId, CancellationToken ct = default);
    Task<EquipmentFormViewModel?> GetEditFormAsync(int id, UserScope scope, CancellationToken ct = default);

    /// <summary>Refills dropdowns and display-only values when a form is shown again after an error.</summary>
    Task FillFormAsync(EquipmentFormViewModel form, UserScope scope, CancellationToken ct = default);

    Task<ServiceResult> CreateAsync(EquipmentFormViewModel form, UserScope scope, CancellationToken ct = default);
    Task<ServiceResult> UpdateAsync(int id, EquipmentFormViewModel form, UserScope scope, CancellationToken ct = default);
    Task<ServiceResult> DeleteAsync(int id, UserScope scope, CancellationToken ct = default);

    /// <summary>Units set aside for repair (they came back damaged): back on the shelf when fixed, or written off.</summary>
    Task<ServiceResult> FinishRepairAsync(int id, int count, bool writeOff, UserScope scope, CancellationToken ct = default);

    Task<byte[]> ExportCsvAsync(EquipmentQuery query, UserScope scope, CancellationToken ct = default);
}

public class EquipmentService : IEquipmentService
{
    public const int PageSize = 10;

    private readonly ApplicationDbContext _db;
    private readonly IPhotoStorage _photos;
    private readonly TimeProvider _clock;
    private readonly IAdminAlerts _alerts;

    public EquipmentService(ApplicationDbContext db, IPhotoStorage photos, TimeProvider clock, IAdminAlerts alerts)
    {
        _db = db;
        _photos = photos;
        _clock = clock;
        _alerts = alerts;
    }

    // ---------------------------------------------------------------- permissions

    /// <summary>Admin: every lab. Organization: only the labs it manages.</summary>
    private IQueryable<Laboratory> LabsFor(UserScope scope) =>
        scope.IsAdmin ? _db.Laboratories : _db.Laboratories.Where(l => l.OrganizationId == scope.UserId);

    private IQueryable<Equipment> EquipmentFor(UserScope scope) =>
        scope.IsAdmin ? _db.Equipment : _db.Equipment.Where(e => e.Laboratory!.OrganizationId == scope.UserId);

    // ---------------------------------------------------------------- list

    private static readonly Expression<Func<Equipment, EquipmentRowViewModel>> ToRow = e => new EquipmentRowViewModel
    {
        Id = e.Id,
        Name = e.Name,
        Brand = e.Brand,
        Model = e.Model,
        CategoryName = e.Category!.Name,
        LaboratoryName = e.Laboratory!.Name,
        OrganizationName = e.Laboratory.Organization == null
            ? null
            : (e.Laboratory.Organization.DisplayName != "" ? e.Laboratory.Organization.DisplayName : e.Laboratory.Organization.Email),
        TotalQuantity = e.TotalQuantity,
        AvailableQuantity = e.AvailableQuantity,
        InRepairQuantity = e.InRepairQuantity,
        Condition = e.Condition,
        PhotoPath = e.PhotoPath,
        UpdatedAt = e.UpdatedAt
    };

    private static IQueryable<Equipment> ApplyFilters(IQueryable<Equipment> q, EquipmentQuery query)
    {
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = $"%{query.Search.Trim()}%";
            q = q.Where(e => EF.Functions.Like(e.Name, pattern)
                          || EF.Functions.Like(e.Brand, pattern)
                          || EF.Functions.Like(e.Model, pattern)
                          || EF.Functions.Like(e.Location, pattern)
                          || EF.Functions.Like(e.Laboratory!.Name, pattern));
        }
        if (query.CategoryId.HasValue)
            q = q.Where(e => e.CategoryId == query.CategoryId.Value);
        if (query.LaboratoryId.HasValue)
            q = q.Where(e => e.LaboratoryId == query.LaboratoryId.Value);
        if (query.Condition.HasValue)
            q = q.Where(e => e.Condition == query.Condition.Value);
        return q;
    }

    private static IQueryable<Equipment> ApplySort(IQueryable<Equipment> q, EquipmentSort sort) => sort switch
    {
        EquipmentSort.Newest => q.OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id),
        EquipmentSort.MostAvailable => q.OrderByDescending(e => e.AvailableQuantity).ThenBy(e => e.Name),
        EquipmentSort.LeastAvailable => q.OrderBy(e => e.AvailableQuantity).ThenBy(e => e.Name),
        _ => q.OrderBy(e => e.Name).ThenBy(e => e.Id)
    };

    public async Task<EquipmentIndexViewModel> GetIndexAsync(EquipmentQuery query, UserScope scope, CancellationToken ct = default)
    {
        var mine = EquipmentFor(scope);

        // KPI cards: always for everything the user can see (not affected by filters)
        var stats = new EquipmentStats
        {
            ItemTypes = await mine.CountAsync(ct),
            TotalUnits = await mine.SumAsync(e => e.TotalQuantity, ct),
            AvailableUnits = await mine.SumAsync(e => e.AvailableQuantity, ct),
            NeedsAttention = await mine.CountAsync(e => e.Condition != EquipmentCondition.Good, ct)
        };

        var filtered = ApplyFilters(mine, query);
        var total = await filtered.CountAsync(ct);
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        var page = Math.Clamp(query.Page, 1, totalPages);
        query.Page = page;

        var rows = await ApplySort(filtered, query.Sort)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .Select(ToRow)
            .ToListAsync(ct);

        return new EquipmentIndexViewModel
        {
            Query = query,
            Stats = stats,
            Items = new PagedResult<EquipmentRowViewModel> { Items = rows, Page = page, PageSize = PageSize, TotalCount = total },
            Categories = await CategoryOptionsAsync(ct),
            Laboratories = await LabOptionsAsync(scope, ct),
            IsAdmin = scope.IsAdmin
        };
    }

    public async Task<EquipmentDetailsViewModel?> GetDetailsAsync(int id, UserScope scope, CancellationToken ct = default) =>
        await EquipmentFor(scope)
            .Where(e => e.Id == id)
            .Select(e => new EquipmentDetailsViewModel
            {
                Id = e.Id,
                Name = e.Name,
                Brand = e.Brand,
                Model = e.Model,
                CategoryName = e.Category!.Name,
                LaboratoryId = e.LaboratoryId,
                LaboratoryName = e.Laboratory!.Name,
                LaboratoryLocation = e.Laboratory.Location,
                OrganizationName = e.Laboratory.Organization == null
                    ? null
                    : (e.Laboratory.Organization.DisplayName != "" ? e.Laboratory.Organization.DisplayName : e.Laboratory.Organization.Email),
                TotalQuantity = e.TotalQuantity,
                AvailableQuantity = e.AvailableQuantity,
                InRepairQuantity = e.InRepairQuantity,
                Condition = e.Condition,
                Location = e.Location,
                Description = e.Description,
                PhotoPath = e.PhotoPath,
                CreatedAt = e.CreatedAt,
                UpdatedAt = e.UpdatedAt
            })
            .FirstOrDefaultAsync(ct);

    // ---------------------------------------------------------------- forms

    public async Task<EquipmentFormViewModel> NewFormAsync(UserScope scope, int? laboratoryId, CancellationToken ct = default)
    {
        var form = new EquipmentFormViewModel { Condition = EquipmentCondition.Good };
        await FillFormAsync(form, scope, ct);

        // Pre-select the lab when it was passed in, or when the user has only one.
        if (laboratoryId.HasValue && form.Laboratories.Any(l => l.Value == laboratoryId.Value.ToString(CultureInfo.InvariantCulture)))
            form.LaboratoryId = laboratoryId;
        else if (form.Laboratories.Count == 1)
            form.LaboratoryId = int.Parse(form.Laboratories[0].Value, CultureInfo.InvariantCulture);

        return form;
    }

    public async Task<EquipmentFormViewModel?> GetEditFormAsync(int id, UserScope scope, CancellationToken ct = default)
    {
        var form = await EquipmentFor(scope)
            .Where(e => e.Id == id)
            .Select(e => new EquipmentFormViewModel
            {
                Id = e.Id,
                Name = e.Name,
                CategoryId = e.CategoryId,
                LaboratoryId = e.LaboratoryId,
                Brand = e.Brand,
                Model = e.Model,
                TotalQuantity = e.TotalQuantity,
                Condition = e.Condition,
                Location = e.Location,
                Description = e.Description,
                CurrentPhotoPath = e.PhotoPath,
                BorrowedQuantity = e.TotalQuantity - e.AvailableQuantity - e.InRepairQuantity,
                InRepairQuantity = e.InRepairQuantity
            })
            .FirstOrDefaultAsync(ct);

        if (form is not null)
            await FillFormAsync(form, scope, ct);

        return form;
    }

    public async Task FillFormAsync(EquipmentFormViewModel form, UserScope scope, CancellationToken ct = default)
    {
        form.Categories = await CategoryOptionsAsync(ct);
        form.Laboratories = await LabOptionsAsync(scope, ct);

        if (form.Id.HasValue)
        {
            // Values shown on the form come from the database, never from posted fields.
            var current = await EquipmentFor(scope)
                .Where(e => e.Id == form.Id.Value)
                .Select(e => new { e.PhotoPath, Borrowed = e.TotalQuantity - e.AvailableQuantity - e.InRepairQuantity, e.InRepairQuantity })
                .FirstOrDefaultAsync(ct);
            form.CurrentPhotoPath = current?.PhotoPath;
            form.BorrowedQuantity = current?.Borrowed ?? 0;
            form.InRepairQuantity = current?.InRepairQuantity ?? 0;
        }
    }

    // ---------------------------------------------------------------- create / update / delete

    public async Task<ServiceResult> CreateAsync(EquipmentFormViewModel form, UserScope scope, CancellationToken ct = default)
    {
        var check = await ValidateCommonAsync(form, scope, existingId: null, ct);
        if (check is not null) return check;

        if (form.Photo is not null)
        {
            var photoError = await PhotoRules.ValidateAsync(form.Photo, ct);
            if (photoError is not null) return ServiceResult.Fail(nameof(form.Photo), photoError);
        }

        var now = _clock.GetUtcNow().UtcDateTime;
        var entity = new Equipment
        {
            Name = form.Name!.Trim(),
            Brand = Clean(form.Brand),
            Model = Clean(form.Model),
            CategoryId = form.CategoryId!.Value,
            LaboratoryId = form.LaboratoryId!.Value,
            TotalQuantity = form.TotalQuantity!.Value,
            AvailableQuantity = form.TotalQuantity!.Value, // nothing is borrowed yet
            Condition = form.Condition,
            Location = Clean(form.Location),
            Description = Clean(form.Description),
            CreatedAt = now,
            UpdatedAt = now
        };

        string? savedPhoto = null;
        try
        {
            if (form.Photo is not null)
            {
                savedPhoto = await _photos.SaveAsync(form.Photo, ct);
                entity.PhotoPath = savedPhoto;
            }

            _db.Equipment.Add(entity);
            await _db.SaveChangesAsync(ct);
        }
        catch
        {
            _photos.Delete(savedPhoto); // don't leave an orphan file behind
            throw;
        }

        var lab = await LabNameAsync(entity.LaboratoryId, ct);
        await _alerts.NotifyAsync(NotificationType.EquipmentChange, "Equipment added",
            who => $"{who} added {entity.Name} ({AlertText.Units(entity.TotalQuantity)}) to {lab}.",
            $"/Equipment/Details/{entity.Id}", ct);

        return ServiceResult.Ok(entity.Id);
    }

    private async Task<string> LabNameAsync(int labId, CancellationToken ct) =>
        await _db.Laboratories.Where(l => l.Id == labId).Select(l => l.Name).FirstOrDefaultAsync(ct) ?? "a laboratory";

    public async Task<ServiceResult> UpdateAsync(int id, EquipmentFormViewModel form, UserScope scope, CancellationToken ct = default)
    {
        var entity = await EquipmentFor(scope).FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entity is null) return ServiceResult.Missing();

        var check = await ValidateCommonAsync(form, scope, existingId: id, ct);
        if (check is not null) return check;

        if (form.LaboratoryId != entity.LaboratoryId)
        {
            if (entity.BorrowedQuantity > 0)
                return ServiceResult.Fail(nameof(form.LaboratoryId),
                    "This equipment can't move to another laboratory while some units are borrowed.");

            // Each request belongs to one lab; moving an item would mix up past requests.
            if (await _db.BorrowRequestItems.AnyAsync(i => i.EquipmentId == id, ct))
                return ServiceResult.Fail(nameof(form.LaboratoryId),
                    "This equipment has borrowing history in its current laboratory, so it can't be moved. Add it to the other laboratory as a new item instead.");
        }

        var stock = EquipmentRules.ChangeTotal(entity.TotalQuantity, entity.AvailableQuantity, form.TotalQuantity!.Value, entity.InRepairQuantity);
        if (!stock.Ok) return ServiceResult.Fail(nameof(form.TotalQuantity), stock.Error!);

        if (form.Photo is not null)
        {
            var photoError = await PhotoRules.ValidateAsync(form.Photo, ct);
            if (photoError is not null) return ServiceResult.Fail(nameof(form.Photo), photoError);
        }

        var before = (entity.Name, entity.TotalQuantity, entity.Condition, Lab: await LabNameAsync(entity.LaboratoryId, ct));
        var oldPhoto = entity.PhotoPath;
        string? newPhoto = null;
        try
        {
            if (form.Photo is not null)
            {
                newPhoto = await _photos.SaveAsync(form.Photo, ct);
                entity.PhotoPath = newPhoto;
            }
            else if (form.RemovePhoto)
            {
                entity.PhotoPath = null;
            }

            entity.Name = form.Name!.Trim();
            entity.Brand = Clean(form.Brand);
            entity.Model = Clean(form.Model);
            entity.CategoryId = form.CategoryId!.Value;
            entity.LaboratoryId = form.LaboratoryId!.Value;
            entity.TotalQuantity = form.TotalQuantity!.Value;
            entity.AvailableQuantity = stock.NewAvailable;
            entity.Condition = form.Condition;
            entity.Location = Clean(form.Location);
            entity.Description = Clean(form.Description);
            entity.UpdatedAt = _clock.GetUtcNow().UtcDateTime;

            await _db.SaveChangesAsync(ct);
        }
        catch
        {
            _photos.Delete(newPhoto);
            throw;
        }

        // Only delete the old file once the database no longer points to it.
        if (oldPhoto != entity.PhotoPath)
            _photos.Delete(oldPhoto);

        var labNow = await LabNameAsync(entity.LaboratoryId, ct);
        var changes = AlertText.Changes(
            ("name", before.Name, entity.Name),
            ("quantity", before.TotalQuantity.ToString(), entity.TotalQuantity.ToString()),
            ("condition", EquipmentRules.Label(before.Condition), EquipmentRules.Label(entity.Condition)),
            ("laboratory", before.Lab, labNow));
        await _alerts.NotifyAsync(NotificationType.EquipmentChange, "Equipment updated",
            who => changes.Length == 0
                ? $"{who} edited the details of {entity.Name} in {labNow}."
                : $"{who} edited {before.Name} in {before.Lab}: {changes}.",
            $"/Equipment/Details/{entity.Id}", ct);

        return ServiceResult.Ok(entity.Id);
    }

    public async Task<ServiceResult> DeleteAsync(int id, UserScope scope, CancellationToken ct = default)
    {
        var entity = await EquipmentFor(scope).FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entity is null) return ServiceResult.Missing();

        if (entity.BorrowedQuantity > 0)
            return ServiceResult.Fail("",
                $"“{entity.Name}” can't be deleted while {entity.BorrowedQuantity} {(entity.BorrowedQuantity == 1 ? "unit is" : "units are")} borrowed.");

        // Past borrow requests point to this item, so deleting it would erase history.
        if (await _db.BorrowRequestItems.AnyAsync(i => i.EquipmentId == id, ct))
            return ServiceResult.Fail("",
                $"“{entity.Name}” has borrowing history, so it can't be deleted. Set its condition to Damaged or Under Maintenance to stop lending it.");

        var photo = entity.PhotoPath;
        var (name, units, lab) = (entity.Name, entity.TotalQuantity, await LabNameAsync(entity.LaboratoryId, ct));
        _db.Equipment.Remove(entity);
        await _db.SaveChangesAsync(ct);
        _photos.Delete(photo);

        await _alerts.NotifyAsync(NotificationType.EquipmentChange, "Equipment deleted",
            who => $"{who} deleted {name} ({AlertText.Units(units)}) from {lab}.", null, ct);

        return ServiceResult.Ok(id);
    }

    public async Task<ServiceResult> FinishRepairAsync(int id, int count, bool writeOff, UserScope scope, CancellationToken ct = default)
    {
        var entity = await EquipmentFor(scope).FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entity is null) return ServiceResult.Missing();

        var error = EquipmentRules.CheckRepairCount(entity.InRepairQuantity, count);
        if (error is not null) return ServiceResult.Fail("count", error);

        entity.InRepairQuantity -= count;
        if (writeOff) entity.TotalQuantity -= count;   // can't be fixed: no longer owned
        else entity.AvailableQuantity += count;        // fixed: back on the shelf
        entity.UpdatedAt = _clock.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);

        var (name, total, lab) = (entity.Name, entity.TotalQuantity, await LabNameAsync(entity.LaboratoryId, ct));
        await _alerts.NotifyAsync(NotificationType.EquipmentChange, writeOff ? "Equipment written off" : "Equipment repaired",
            who => writeOff
                ? $"{who} wrote off {AlertText.Units(count)} of {name} in {lab} (couldn't be fixed). {AlertText.Units(total)} left."
                : $"{who} put {AlertText.Units(count)} of {name} back on the shelf in {lab} after repair.",
            $"/Equipment/Details/{id}", ct);
        return ServiceResult.Ok(id);
    }

    /// <summary>Checks shared by create and update: lab permission, category, duplicate name.</summary>
    private async Task<ServiceResult?> ValidateCommonAsync(EquipmentFormViewModel form, UserScope scope, int? existingId, CancellationToken ct)
    {
        // The controller already checks these with data annotations; repeated here so the service is safe on its own.
        if (string.IsNullOrWhiteSpace(form.Name)) return ServiceResult.Fail(nameof(form.Name), "Enter the equipment name.");
        if (form.LaboratoryId is null) return ServiceResult.Fail(nameof(form.LaboratoryId), "Choose a laboratory.");
        if (form.CategoryId is null) return ServiceResult.Fail(nameof(form.CategoryId), "Choose a category.");
        if (form.TotalQuantity is null or < 1 or > EquipmentRules.MaxQuantity)
            return ServiceResult.Fail(nameof(form.TotalQuantity), "Quantity must be between 1 and 10,000.");

        var labId = form.LaboratoryId.Value;
        var lab = await LabsFor(scope).Where(l => l.Id == labId).Select(l => new { l.Id, l.Name }).FirstOrDefaultAsync(ct);
        if (lab is null)
            return ServiceResult.Fail(nameof(form.LaboratoryId), "Choose one of your laboratories.");

        var categoryId = form.CategoryId.Value;
        if (!await _db.EquipmentCategories.AnyAsync(c => c.Id == categoryId, ct))
            return ServiceResult.Fail(nameof(form.CategoryId), "Choose a category from the list.");

        var name = form.Name.Trim();
        var lower = name.ToLowerInvariant();
        var duplicate = await _db.Equipment.AnyAsync(
            e => e.LaboratoryId == labId && e.Name.ToLower() == lower && (existingId == null || e.Id != existingId), ct);
        if (duplicate)
            return ServiceResult.Fail(nameof(form.Name), $"{lab.Name} already has equipment named “{name}”. Edit that item's quantity instead.");

        return null;
    }

    // ---------------------------------------------------------------- export

    public async Task<byte[]> ExportCsvAsync(EquipmentQuery query, UserScope scope, CancellationToken ct = default)
    {
        var rows = await ApplySort(ApplyFilters(EquipmentFor(scope), query), query.Sort)
            .Select(ToRow)
            .ToListAsync(ct);

        var sb = new StringBuilder();
        sb.AppendLine("Name,Brand,Model,Category,Laboratory,Managed By,Total,Available,Borrowed,In Repair,Condition,Status,Last Updated");
        foreach (var r in rows)
        {
            var cells = new[]
            {
                r.Name, r.Brand ?? "", r.Model ?? "", r.CategoryName, r.LaboratoryName, r.OrganizationName ?? "Admin",
                r.TotalQuantity.ToString(CultureInfo.InvariantCulture),
                r.AvailableQuantity.ToString(CultureInfo.InvariantCulture),
                Math.Max(0, r.TotalQuantity - r.AvailableQuantity - r.InRepairQuantity).ToString(CultureInfo.InvariantCulture),
                r.InRepairQuantity.ToString(CultureInfo.InvariantCulture),
                EquipmentRules.Label(r.Condition),
                EquipmentRules.Label(r.Availability),
                LocalTime.FromUtc(r.UpdatedAt).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            };
            sb.AppendLine(string.Join(",", cells.Select(DashboardCsvExporter.Escape)));
        }

        // UTF-8 with BOM so Excel shows ñ and other accents correctly.
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    // ---------------------------------------------------------------- helpers

    private async Task<IReadOnlyList<SelectOption>> CategoryOptionsAsync(CancellationToken ct)
    {
        var list = await _db.EquipmentCategories.OrderBy(c => c.Id).Select(c => new { c.Id, c.Name }).ToListAsync(ct);
        return list.Select(c => new SelectOption(c.Id.ToString(CultureInfo.InvariantCulture), c.Name)).ToList();
    }

    private async Task<IReadOnlyList<SelectOption>> LabOptionsAsync(UserScope scope, CancellationToken ct)
    {
        var list = await LabsFor(scope).OrderBy(l => l.Name).Select(l => new { l.Id, l.Name, l.Code }).ToListAsync(ct);
        return list.Select(l => new SelectOption(l.Id.ToString(CultureInfo.InvariantCulture), $"{l.Name} ({l.Code})")).ToList();
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
