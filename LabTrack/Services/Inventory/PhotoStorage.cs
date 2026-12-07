using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace LabTrack.Services.Inventory;

/// <summary>Saves and deletes equipment photos.</summary>
public interface IPhotoStorage
{
    /// <summary>Saves the (already validated) file and returns its web path, e.g. "/uploads/equipment/ab12….jpg".</summary>
    Task<string> SaveAsync(IFormFile file, CancellationToken ct = default);

    /// <summary>Deletes a photo previously returned by SaveAsync. Ignores anything else.</summary>
    void Delete(string? webPath);
}

/// <summary>Stores photos in wwwroot/uploads/equipment with random file names.</summary>
public class LocalPhotoStorage : IPhotoStorage
{
    public const string WebFolder = "/uploads/equipment/";
    private readonly string _folder;

    public LocalPhotoStorage(IWebHostEnvironment env)
    {
        _folder = Path.Combine(env.WebRootPath, "uploads", "equipment");
    }

    public async Task<string> SaveAsync(IFormFile file, CancellationToken ct = default)
    {
        Directory.CreateDirectory(_folder);

        // Never use the uploaded file name on disk: random name + checked extension only.
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        var name = $"{Guid.NewGuid():N}{ext}";

        await using var target = new FileStream(Path.Combine(_folder, name), FileMode.CreateNew);
        await file.CopyToAsync(target, ct);

        return WebFolder + name;
    }

    public void Delete(string? webPath)
    {
        if (string.IsNullOrEmpty(webPath) || !webPath.StartsWith(WebFolder, StringComparison.Ordinal))
            return;

        var name = Path.GetFileName(webPath); // drops any "../" tricks
        var fullPath = Path.Combine(_folder, name);
        if (File.Exists(fullPath))
            File.Delete(fullPath);
    }
}
