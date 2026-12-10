using System;
using System.Threading.Tasks;
using Mnema.API.Content.Downloads;

namespace Mnema.API.Content.Publication;

public interface IPublicationManager : IContentManager
{
    Task<IPublication?> GetPublicationById(string id);
    Task MoveToDownloadQueue(string id);
}
