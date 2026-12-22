using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Integrations.Kavita.Client;

namespace Mnema.Integrations.Kavita;

public interface IKavitaApiClient
{

    string AuthenticationAuthKey { get; }

    /// <summary>
    ///     The configuration of the Kavita integration this client was created from, see <see cref="KavitaConfigurationProvider"/>
    /// </summary>
    MetadataBag Metadata { get; }

    /// <summary>
    ///     Verifies the base url is a Kavita server, and that the api key is accepted
    /// </summary>
    /// <exception cref="KavitaApiException">The server could not be reached, or rejected the key</exception>
    Task<ServerInfoSlimDto> TestConnectionAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LibraryDto>> GetLibrariesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    ///     Every series of the given libraries
    /// </summary>
    /// <param name="libraryIds"></param>
    /// <param name="excludeCompleted">Let Kavita filter out series with publication status Completed</param>
    IAsyncEnumerable<PagedList<SeriesDto>> GetAllSeriesAsync(IReadOnlyCollection<int> libraryIds, bool excludeCompleted = false,
        CancellationToken cancellationToken = default);

    Task<SeriesDto?> GetSeriesByIdAsync(int seriesId, CancellationToken cancellationToken = default);

    Task ScanFolderAsync(ScanFolderDto scanFolderDto, CancellationToken cancellationToken = default);
}
