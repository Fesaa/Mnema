using System;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Mnema.API.Scheduling;

namespace Mnema.API.Content.Scanning;

public interface IDirectoryImporter
{
    /// <summary>
    /// Starts an <see cref="Mnema.Models.Entities.Scanner.ImportRun"/> over the series directories in the given root
    /// </summary>
    [Queue(HangfireQueue.ImportRunQueue)]
    [DisableConcurrentExecution(timeoutInSeconds: 60 * 60 * 60)]
    Task ImportRoot(string path, CancellationToken cancellationToken);

    /// <summary>
    /// Processes the directory of a failed <see cref="Mnema.Models.Entities.Scanner.ImportRunError"/> again
    /// </summary>
    Task Retry(Guid errorId, CancellationToken cancellationToken);
}
