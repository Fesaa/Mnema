namespace Mnema.Models.Enums;

/// <summary>
/// How sure we are the external ids on an import result belong to the series
/// </summary>
public enum ImportMatchConfidence
{
    /// <summary>
    /// No ids found, the series has to be linked manually
    /// </summary>
    None = 0,
    /// <summary>
    /// Ids were guessed (i.e. by title), should be confirmed by the user
    /// </summary>
    Guessed = 1,
    /// <summary>
    /// Ids came from the source itself
    /// </summary>
    Exact = 2,
}
