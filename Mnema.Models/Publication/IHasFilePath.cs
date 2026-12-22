namespace Mnema.Models.Publication;

public interface IHasFilePath: IHasPositionMarkers
{
    /// <summary>
    /// User path of the file in the library
    /// </summary>
    string? FilePath { get; }
}
