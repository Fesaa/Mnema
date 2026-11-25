namespace Mnema.Models.Enums;

public enum ReleaseFilterAction
{
    /// <summary>
    ///     The release is rejected, the first matching reject rule wins
    /// </summary>
    Reject = 0,

    /// <summary>
    ///     The rule's score is added to the release's total score
    /// </summary>
    Score = 1,
}
