using LabTrack.Models;
using LabTrack.Services.Admin;
using LabTrack.Services.Inventory;
using LabTrack.ViewModels;

namespace LabTrack.Tests;

/// <summary>Business rules for the Equipment and Laboratories module.</summary>
public class InventoryRulesTests
{
    // ---------- Stock when the total quantity is edited ----------

    [Fact]
    public void ChangeTotal_KeepsBorrowedUnitsBorrowed()
    {
        // 10 total, 7 available -> 3 borrowed. New total 12 -> 9 available.
        var result = EquipmentRules.ChangeTotal(oldTotal: 10, oldAvailable: 7, newTotal: 12);

        Assert.True(result.Ok);
        Assert.Equal(9, result.NewAvailable);
    }

    [Fact]
    public void ChangeTotal_CanLowerTotalDownToBorrowedUnits()
    {
        var result = EquipmentRules.ChangeTotal(oldTotal: 10, oldAvailable: 7, newTotal: 3);

        Assert.True(result.Ok);
        Assert.Equal(0, result.NewAvailable);
    }

    [Fact]
    public void ChangeTotal_RejectsTotalBelowBorrowedUnits()
    {
        var result = EquipmentRules.ChangeTotal(oldTotal: 10, oldAvailable: 7, newTotal: 2);

        Assert.False(result.Ok);
        Assert.Contains("3 units are currently borrowed", result.Error);
    }

    [Fact]
    public void ChangeTotal_RejectsZero()
    {
        Assert.False(EquipmentRules.ChangeTotal(5, 5, 0).Ok);
    }

    // ---------- Availability status ----------

    [Theory]
    [InlineData(10, 10, EquipmentCondition.Good, EquipmentAvailability.Available)]
    [InlineData(10, 2, EquipmentCondition.Good, EquipmentAvailability.LowStock)]      // 20% left
    [InlineData(10, 3, EquipmentCondition.Good, EquipmentAvailability.Available)]     // 30% left
    [InlineData(10, 0, EquipmentCondition.Good, EquipmentAvailability.AllBorrowed)]
    [InlineData(10, 10, EquipmentCondition.Damaged, EquipmentAvailability.OutOfService)]
    [InlineData(10, 10, EquipmentCondition.UnderMaintenance, EquipmentAvailability.OutOfService)]
    [InlineData(10, 10, EquipmentCondition.NeedsRepair, EquipmentAvailability.Available)]
    public void Availability_FollowsStockAndCondition(int total, int available, EquipmentCondition condition, EquipmentAvailability expected)
    {
        Assert.Equal(expected, EquipmentRules.Availability(total, available, condition));
    }

    [Fact]
    public void Labels_AreReadable()
    {
        Assert.Equal("Needs Repair", EquipmentRules.Label(EquipmentCondition.NeedsRepair));
        Assert.Equal("Under Maintenance", EquipmentRules.Label(EquipmentCondition.UnderMaintenance));
        Assert.Equal("Out of Service", EquipmentRules.Label(EquipmentAvailability.OutOfService));
    }

    // ---------- Photo upload checks ----------

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];
    private static readonly byte[] Jpg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0, 0, 0, 0];
    private static readonly byte[] Webp = [(byte)'R', (byte)'I', (byte)'F', (byte)'F', 0, 0, 0, 0, (byte)'W', (byte)'E', (byte)'B', (byte)'P'];
    private static readonly byte[] Html = "<html><body>"u8.ToArray();

    [Fact]
    public void Photo_AcceptsRealImages()
    {
        Assert.Null(PhotoRules.Validate("scope.png", 50_000, Png));
        Assert.Null(PhotoRules.Validate("scope.JPG", 50_000, Jpg));
        Assert.Null(PhotoRules.Validate("scope.jpeg", 50_000, Jpg));
        Assert.Null(PhotoRules.Validate("scope.webp", 50_000, Webp));
    }

    [Fact]
    public void Photo_RejectsWrongTypeTooBigEmptyOrFake()
    {
        Assert.Equal("Only JPG, PNG or WEBP images are allowed.", PhotoRules.Validate("virus.exe", 1000, Png));
        Assert.Equal("The photo must be 2 MB or smaller.", PhotoRules.Validate("big.png", PhotoRules.MaxBytes + 1, Png));
        Assert.Equal("The photo file is empty.", PhotoRules.Validate("empty.png", 0, []));
        Assert.Equal("This file is not a real JPG, PNG or WEBP image.", PhotoRules.Validate("fake.png", 1000, Html));
        Assert.Equal("This file is not a real JPG, PNG or WEBP image.", PhotoRules.Validate("swapped.jpg", 1000, Png));
    }

    // ---------- Laboratory codes ----------

    [Theory]
    [InlineData("phy-lab1", true)]
    [InlineData("CL4", true)]
    [InlineData("x", false)]                      // too short
    [InlineData("LAB 1", false)]                  // space
    [InlineData("ABCDEFGHIJKLMNOPQRSTU", false)]  // 21 characters
    public void LabCode_Validation(string code, bool expected)
    {
        Assert.Equal(expected, LabCode.IsValid(code));
    }

    [Fact]
    public void LabCode_IsStoredUpperCaseAndTrimmed()
    {
        Assert.Equal("PHY-LAB1", LabCode.Normalize("  phy-lab1 "));
    }

    // ---------- Pager numbers ----------

    [Fact]
    public void PageWindow_ShowsEllipsisForLongLists()
    {
        var paged = new PagedResult<int> { Page = 5, PageSize = 10, TotalCount = 190 }; // 19 pages
        Assert.Equal(new int?[] { 1, null, 4, 5, 6, null, 19 }, paged.PageWindow().ToArray());
    }

    [Fact]
    public void PageWindow_ShowsAllPagesForShortLists()
    {
        var paged = new PagedResult<int> { Page = 1, PageSize = 10, TotalCount = 25 }; // 3 pages
        Assert.Equal(new int?[] { 1, 2, 3 }, paged.PageWindow().ToArray());
    }

    // ---------- Dashboard: equipment growth this month ----------

    [Theory]
    [InlineData(40, 50, 25)]
    [InlineData(50, 50, 0)]
    [InlineData(0, 12, 100)]
    [InlineData(0, 0, 0)]
    public void GrowthPercent_ComparesWithStartOfMonth(int before, int now, int expected)
    {
        Assert.Equal((decimal)expected, AdminDashboardService.GrowthPercent(before, now));
    }
}
