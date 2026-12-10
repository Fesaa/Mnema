using System;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs.Content;

namespace Mnema.API.Content.Publication;

public interface IPublication : IContent, IAsyncDisposable
{
    Task Cancel();
    Task Cleanup();
    Task<MessageDto> ProcessMessage(MessageDto message);
    Task LoadMetadataAsync(CancellationTokenSource source);
    Task DownloadContentAsync(CancellationTokenSource source);
}
