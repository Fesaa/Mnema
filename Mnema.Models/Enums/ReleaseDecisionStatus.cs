namespace Mnema.Models.Enums;

public enum ReleaseDecisionStatus
{
    /// <summary>
    ///     A reject rule matched and the release was not downloaded
    /// </summary>
    Rejected = 0,

    /// <summary>
    ///     The release was selected and a download was started
    /// </summary>
    Selected = 1,

    /// <summary>
    ///     The release matched a monitored series but was not selected
    ///     (I.e. a competing release scored higher). What exactly counts as ignored is still being decided.
    /// </summary>
    Ignored = 2,
}
