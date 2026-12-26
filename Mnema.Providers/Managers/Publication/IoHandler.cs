using System;
using System.IO;
using System.IO.Abstractions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Mnema.API.Images;
using Mnema.Common.Extensions;
using Mnema.Models.Entities.User;

namespace Mnema.Providers.Managers.Publication;

internal class ImageIoWorker(ILogger<ImageIoWorker> logger, IImageService imageService) : IIoHandler
{
    /// <summary>
    /// Separate TimeOut for the image. Http timeout stops once headers are in
    /// </summary>
    internal TimeSpan ReadTimeout { get; init; } = TimeSpan.FromMinutes(2);

    public async Task HandleIoWork(string title, string id, IoWork ioWork, CancellationTokenSource tokenSource)
    {
        await using (ioWork.Stream)
        {
            if (tokenSource.IsCancellationRequested || !Path.Exists(ioWork.FilePath)) return;

            var realFileType = ioWork.Url.GetFileType();
            var fileType = ioWork.Preferences.ImageFormat.GetFileExtension(ioWork.Url);

            if (!string.IsNullOrEmpty(ioWork.Format))
                fileType = ioWork.Format;

            var fileCounter = $"{ioWork.Idx}".PadLeft(4, '0');
            var filePath = Path.Join(ioWork.FilePath, $"page {fileCounter}{fileType}");

            var format = ioWork.Preferences.ImageFormat;
            if (ioWork.Preferences.ImageFormat == ImageFormat.Webp && realFileType == ".webp")
            {
                format = ImageFormat.Upstream;
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(tokenSource.Token);
            timeout.CancelAfter(ReadTimeout);
            await using var _ = timeout.Token.Register(ioWork.Stream.Dispose);

            await imageService.ConvertAndSave(ioWork.Stream, format, filePath, realFileType, tokenSource.Token);

            timeout.Token.ThrowIfCancellationRequested();

            logger.LogTrace("[{Title}/{Id}] Wrote {FilePath} / {Idx} to disk", title, id, filePath, ioWork.Idx);
        }
    }
}

internal class FileIoWorker(ILogger<FileIoWorker> logger, IFileSystem fileSystem) : IIoHandler
{
    public async Task HandleIoWork(string title, string id, IoWork ioWork, CancellationTokenSource tokenSource)
    {
        await using (ioWork.Stream)
        {
            if (tokenSource.IsCancellationRequested || !fileSystem.Path.Exists(ioWork.FilePath)) return;

            var realFileType = ioWork.Url.GetFileType();
            var filePath = ioWork.FilePath + realFileType;

            await using var file = fileSystem.File.Open(filePath, FileMode.Create);
            await ioWork.Stream.CopyToAsync(file, tokenSource.Token);

            fileSystem.Directory.Delete(ioWork.FilePath, true);
        }
    }
}
