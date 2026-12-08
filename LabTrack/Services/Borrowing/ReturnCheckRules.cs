using System.Security.Cryptography;
using LabTrack.Models;
using LabTrack.Services.Accounts;

namespace LabTrack.Services.Borrowing;

/// <summary>One line of a "record return" form: how many of an item are still out, and what came back now.</summary>
public sealed record ReturnLine(int ItemId, string Name, int Outstanding, int Good, int Damaged, int Missing)
{
    public int Total => Good + Damaged + Missing;
}

/// <summary>
/// Rules for recording returns (no database code, unit tested).
/// The lab can record a return in parts; each unit comes back fine (back on the shelf), damaged
/// (set aside for repair) or missing (taken off the equipment's total). The request is Returned
/// once nothing is outstanding.
/// </summary>
public static class ReturnCheckRules
{
    /// <summary>Units still with the borrower.</summary>
    public static int Outstanding(int quantity, int returned, int damaged, int missing) =>
        Math.Max(0, quantity - returned - damaged - missing);

    /// <summary>
    /// What came back, for showing a line. Requests returned before return checks existed have no counts:
    /// they came back complete and fine.
    /// </summary>
    public static (int Good, int Damaged, int Missing) Outcome(BorrowRequestStatus status, int quantity, int returned, int damaged, int missing) =>
        status == BorrowRequestStatus.Returned && returned + damaged + missing == 0
            ? (quantity, 0, 0)
            : (returned, damaged, missing);

    public static List<FieldError> Validate(IReadOnlyList<ReturnLine> lines, string? note)
    {
        var errors = new List<FieldError>();
        foreach (var l in lines)
        {
            if (l.Good < 0 || l.Damaged < 0 || l.Missing < 0)
                errors.Add(new($"line[{l.ItemId}]", $"{l.Name}: use 0 or more."));
            else if (l.Total > l.Outstanding)
                errors.Add(new($"line[{l.ItemId}]", l.Outstanding == 0
                    ? $"{l.Name} is already back."
                    : $"{l.Name}: only {l.Outstanding} still out."));
        }

        if (errors.Count == 0 && lines.Sum(l => l.Total) == 0)
            errors.Add(new("", "Enter how many units came back."));

        var text = AccountRules.Tidy(note);
        if (lines.Any(l => l.Damaged > 0 || l.Missing > 0) && string.IsNullOrEmpty(text))
            errors.Add(new("Note", "Say what's wrong. The student sees this note."));
        else if (text is { Length: > BorrowWorkflowRules.NoteMaxLength })
            errors.Add(new("Note", $"Use {BorrowWorkflowRules.NoteMaxLength} characters or fewer."));

        return errors;
    }

    /// <summary>True when this entry brings every line back (nothing left outstanding).</summary>
    public static bool Completes(IReadOnlyList<ReturnLine> lines) => lines.All(l => l.Total == l.Outstanding);

    /// <summary>"Digital Multimeter ×2 back, Digital Oscilloscope ×1 damaged, Vernier Caliper ×1 missing".</summary>
    public static string Describe(IReadOnlyList<ReturnLine> lines)
    {
        var parts = new List<string>();
        foreach (var l in lines)
        {
            if (l.Good > 0) parts.Add($"{l.Name} ×{l.Good} back");
            if (l.Damaged > 0) parts.Add($"{l.Name} ×{l.Damaged} damaged");
            if (l.Missing > 0) parts.Add($"{l.Name} ×{l.Missing} missing");
        }
        return parts.Count == 0 ? "nothing" : string.Join(", ", parts);
    }

    /// <summary>"Digital Oscilloscope ×1" for what is still out after this entry.</summary>
    public static string StillOut(IReadOnlyList<ReturnLine> lines) =>
        string.Join(", ", lines.Where(l => l.Outstanding - l.Total > 0).Select(l => $"{l.Name} ×{l.Outstanding - l.Total}"));

    // ------------------------------------------------------------------ pick-up code

    /// <summary>No 0/O, 1/I/L: easy to read out loud and type.</summary>
    public const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    public const int CodeLength = 6;

    public static string NewPickUpCode()
    {
        Span<char> code = stackalloc char[CodeLength];
        for (var i = 0; i < code.Length; i++)
            code[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        return new string(code);
    }

    /// <summary>"k7p 2qx" matches "K7P2QX". A request approved before codes existed needs none.</summary>
    public static bool CodeMatches(string? expected, string? entered)
    {
        if (string.IsNullOrEmpty(expected)) return true;
        var typed = new string((entered ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(typed), System.Text.Encoding.ASCII.GetBytes(expected.ToUpperInvariant()));
    }

    /// <summary>"K7P-2QX" for reading.</summary>
    public static string FormatCode(string code) => code.Length == CodeLength ? $"{code[..3]}-{code[3..]}" : code;
}
