using System.Security.Cryptography;

namespace LabTrack.Services.Accounts;

/// <summary>
/// A temporary password the Admin gives in person, e.g. "Kq7m-Xp4t-Wd9z!". Easy to read out loud
/// (no 0/O, 1/l/I), always has upper and lower case letters, a number and a symbol, so it meets the password rules.
/// The account must choose its own password at first log-in (ApplicationUser.MustChangePassword).
/// </summary>
public static class TemporaryPassword
{
    private const string Upper = "ABCDEFGHJKMNPQRSTUVWXYZ";
    private const string Lower = "abcdefghijkmnpqrstuvwxyz";
    private const string Digits = "23456789";

    public static string New()
    {
        // Three groups of four: upper, lower, digit, lower ... then "!" at the end
        var groups = new string[3];
        for (var g = 0; g < groups.Length; g++)
            groups[g] = $"{Pick(Upper)}{Pick(Lower)}{Pick(Digits)}{Pick(Lower)}";
        return string.Join("-", groups) + "!";
    }

    private static char Pick(string from) => from[RandomNumberGenerator.GetInt32(from.Length)];
}
