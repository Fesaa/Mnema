using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.Entities.User;

namespace Mnema.API.Images;

public interface IImageService
{

    Task ConvertAndSave(Stream stream, ImageFormat format, string filePath, string originalFormat,
        CancellationToken cancellationToken = default);

    Task Convert(Stream stream, ImageFormat format, Stream outputStream, string originalFormat, CancellationToken cancellationToken = default);

}
