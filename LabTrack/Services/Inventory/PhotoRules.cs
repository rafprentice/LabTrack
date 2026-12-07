using Microsoft.AspNetCore.Http;

namespace LabTrack.Services.Inventory;

/// <summary>
/// Upload rules for equipment photos: JPG, PNG or WEBP, at most 2 MB,
/// and the file's first bytes must really be that image type
/// (so a renamed .exe or .html is rejected).
/// </summary>
public static class PhotoRules
{
    public const long MaxBytes = 2 * 1024 * 1024;
    public const string Accept = ".jpg,.jpeg,.png,.webp";
    public static readonly string[] AllowedExtensions = [".jpg", ".jpeg", ".png", ".webp"];

    /// <summary>Returns an error message, or null when the photo is OK.</summary>
    public static string? Validate(string fileName, long length, ReadOnlySpan<byte> header)
    {
        if (length <= 0)
            return "The photo file is empty.";
        if (length > MaxBytes)
            return "The photo must be 2 MB or smaller.";

        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext))
            return "Only JPG, PNG or WEBP images are allowed.";

        if (!HasSignature(ext, header))
            return "This file is not a real JPG, PNG or WEBP image.";

        return null;
    }

    /// <summary>Reads the first bytes of an uploaded file and validates it.</summary>
    public static async Task<string?> ValidateAsync(IFormFile file, CancellationToken ct = default)
    {
        var header = new byte[12];
        int read;
        await using (var stream = file.OpenReadStream())
        {
            read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        }
        return Validate(file.FileName, file.Length, header.AsSpan(0, read));
    }

    private static bool HasSignature(string ext, ReadOnlySpan<byte> h) => ext switch
    {
        ".jpg" or ".jpeg" => h.Length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF,
        ".png" => h.Length >= 8 && h[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
        ".webp" => h.Length >= 12
                   && h[..4].SequenceEqual("RIFF"u8)
                   && h.Slice(8, 4).SequenceEqual("WEBP"u8),
        _ => false
    };
}
