namespace LabTrack.Models;

/// <summary>
/// Whether an account may log in. Stored as a number: Active is 0 so every account that
/// existed before this column was added (the Admin, demo accounts) stays active.
///   Students are Active as soon as they sign up.
///   Organizations start Pending until the Admin approves them.
/// </summary>
public enum AccountState
{
    Active = 0,
    Pending = 1,     // organization waiting for the Admin's approval
    Rejected = 2,    // the Admin did not approve the registration
    Deactivated = 3  // turned off by the Admin (history is kept)
}
