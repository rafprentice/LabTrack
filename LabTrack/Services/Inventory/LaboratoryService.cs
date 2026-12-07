using LabTrack.Data;
using LabTrack.Models;
using LabTrack.ViewModels.Inventory;
using Microsoft.EntityFrameworkCore;

namespace LabTrack.Services.Inventory;

public interface ILaboratoryService
{
    Task<LaboratoryIndexViewModel> GetIndexAsync(string? search, UserScope scope, CancellationToken ct = default);
    Task<LaboratoryRowViewModel?> GetRowAsync(int id, UserScope scope, CancellationToken ct = default);

    Task<LaboratoryFormViewModel> NewFormAsync(UserScope scope, CancellationToken ct = default);
    Task<LaboratoryFormViewModel?> GetEditFormAsync(int id, UserScope scope, CancellationToken ct = default);
    Task FillFormAsync(LaboratoryFormViewModel form, UserScope scope, CancellationToken ct = default);

    Task<ServiceResult> CreateAsync(LaboratoryFormViewModel form, UserScope scope, CancellationToken ct = default);
    Task<ServiceResult> UpdateAsync(int id, LaboratoryFormViewModel form, UserScope scope, CancellationToken ct = default);
    Task<ServiceResult> DeleteAsync(int id, UserScope scope, CancellationToken ct = default);
}

public class LaboratoryService : ILaboratoryService
{
    private readonly ApplicationDbContext _db;
    private readonly IUserDirectory _users;
    private readonly TimeProvider _clock;

    public LaboratoryService(ApplicationDbContext db, IUserDirectory users, TimeProvider clock)
    {
        _db = db;
        _users = users;
        _clock = clock;
    }

    private IQueryable<Laboratory> LabsFor(UserScope scope) =>
        scope.IsAdmin ? _db.Laboratories : _db.Laboratories.Where(l => l.OrganizationId == scope.UserId);

    private static IQueryable<LaboratoryRowViewModel> ToRows(IQueryable<Laboratory> labs) =>
        labs.Select(l => new LaboratoryRowViewModel
        {
            Id = l.Id,
            Name = l.Name,
            Code = l.Code,
            Location = l.Location,
            OrganizationName = l.Organization == null
                ? null
                : (l.Organization.DisplayName != "" ? l.Organization.DisplayName : l.Organization.Email),
            EquipmentTypes = l.Equipment.Count(),
            TotalUnits = l.Equipment.Sum(e => e.TotalQuantity),
            AvailableUnits = l.Equipment.Sum(e => e.AvailableQuantity)
        });

    public async Task<LaboratoryIndexViewModel> GetIndexAsync(string? search, UserScope scope, CancellationToken ct = default)
    {
        var mine = LabsFor(scope);
        var filtered = mine;
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            filtered = filtered.Where(l => EF.Functions.Like(l.Name, pattern)
                                        || EF.Functions.Like(l.Code, pattern)
                                        || EF.Functions.Like(l.Location, pattern));
        }

        return new LaboratoryIndexViewModel
        {
            Search = search,
            Items = await ToRows(filtered.OrderBy(l => l.Name)).ToListAsync(ct),
            TotalLaboratories = await mine.CountAsync(ct),
            IsAdmin = scope.IsAdmin
        };
    }

    public async Task<LaboratoryRowViewModel?> GetRowAsync(int id, UserScope scope, CancellationToken ct = default) =>
        await ToRows(LabsFor(scope).Where(l => l.Id == id)).FirstOrDefaultAsync(ct);

    public async Task<LaboratoryFormViewModel> NewFormAsync(UserScope scope, CancellationToken ct = default)
    {
        var form = new LaboratoryFormViewModel();
        await FillFormAsync(form, scope, ct);
        return form;
    }

    public async Task<LaboratoryFormViewModel?> GetEditFormAsync(int id, UserScope scope, CancellationToken ct = default)
    {
        var form = await LabsFor(scope)
            .Where(l => l.Id == id)
            .Select(l => new LaboratoryFormViewModel
            {
                Id = l.Id,
                Name = l.Name,
                Code = l.Code,
                Location = l.Location,
                Description = l.Description,
                OrganizationId = l.OrganizationId
            })
            .FirstOrDefaultAsync(ct);

        if (form is not null)
            await FillFormAsync(form, scope, ct);

        return form;
    }

    public async Task FillFormAsync(LaboratoryFormViewModel form, UserScope scope, CancellationToken ct = default)
    {
        form.IsAdmin = scope.IsAdmin;
        form.Organizations = scope.IsAdmin ? await _users.GetOrganizationsAsync(alsoInclude: await CurrentOrganizationIdAsync(form.Id, ct)) : [];
        if (form.Id.HasValue)
        {
            var id = form.Id.Value;
            form.EquipmentCount = await _db.Equipment.CountAsync(e => e.LaboratoryId == id, ct);
        }
    }

    public async Task<ServiceResult> CreateAsync(LaboratoryFormViewModel form, UserScope scope, CancellationToken ct = default)
    {
        var code = LabCode.Normalize(form.Code);
        var check = await ValidateAsync(form, code, scope, existingId: null, ct);
        if (check is not null) return check;

        var lab = new Laboratory
        {
            Name = form.Name!.Trim(),
            Code = code,
            Location = Clean(form.Location),
            Description = Clean(form.Description),
            // Organizations always own the labs they create; Admin picks (or leaves empty).
            OrganizationId = scope.IsAdmin ? Clean(form.OrganizationId) : scope.UserId,
            CreatedAt = _clock.GetUtcNow().UtcDateTime
        };

        _db.Laboratories.Add(lab);
        await _db.SaveChangesAsync(ct);
        return ServiceResult.Ok(lab.Id);
    }

    public async Task<ServiceResult> UpdateAsync(int id, LaboratoryFormViewModel form, UserScope scope, CancellationToken ct = default)
    {
        var lab = await LabsFor(scope).FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lab is null) return ServiceResult.Missing();

        var code = LabCode.Normalize(form.Code);
        var check = await ValidateAsync(form, code, scope, existingId: id, ct);
        if (check is not null) return check;

        lab.Name = form.Name!.Trim();
        lab.Code = code;
        lab.Location = Clean(form.Location);
        lab.Description = Clean(form.Description);
        if (scope.IsAdmin)
            lab.OrganizationId = Clean(form.OrganizationId); // only Admin can change who manages a lab

        await _db.SaveChangesAsync(ct);
        return ServiceResult.Ok(lab.Id);
    }

    public async Task<ServiceResult> DeleteAsync(int id, UserScope scope, CancellationToken ct = default)
    {
        var lab = await LabsFor(scope).FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lab is null) return ServiceResult.Missing();

        var count = await _db.Equipment.CountAsync(e => e.LaboratoryId == id, ct);
        if (count > 0)
            return ServiceResult.Fail("",
                $"{lab.Name} still has {count} equipment {(count == 1 ? "item" : "items")}. Delete or move {(count == 1 ? "it" : "them")} first.");

        if (await _db.BorrowRequests.AnyAsync(r => r.LaboratoryId == id, ct))
            return ServiceResult.Fail("", $"{lab.Name} has borrowing history, so it can't be deleted.");

        _db.Laboratories.Remove(lab);
        await _db.SaveChangesAsync(ct);
        return ServiceResult.Ok(id);
    }

    private async Task<ServiceResult?> ValidateAsync(LaboratoryFormViewModel form, string code, UserScope scope, int? existingId, CancellationToken ct)
    {
        if (!LabCode.IsValid(code))
            return ServiceResult.Fail(nameof(form.Code), LabCode.ErrorMessage);

        var taken = await _db.Laboratories.AnyAsync(l => l.Code == code && (existingId == null || l.Id != existingId), ct);
        if (taken)
            return ServiceResult.Fail(nameof(form.Code), $"Another laboratory already uses the code {code}.");

        if (scope.IsAdmin && !string.IsNullOrWhiteSpace(form.OrganizationId))
        {
            var orgs = await _users.GetOrganizationsAsync(alsoInclude: await CurrentOrganizationIdAsync(existingId, ct));
            if (orgs.All(o => o.Id != form.OrganizationId))
                return ServiceResult.Fail(nameof(form.OrganizationId), "Choose an organization from the list.");
        }

        return null;
    }

    /// <summary>The organization a saved laboratory has now (null for a new lab).</summary>
    private async Task<string?> CurrentOrganizationIdAsync(int? labId, CancellationToken ct) =>
        labId is int id
            ? await _db.Laboratories.Where(l => l.Id == id).Select(l => l.OrganizationId).FirstOrDefaultAsync(ct)
            : null;

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
