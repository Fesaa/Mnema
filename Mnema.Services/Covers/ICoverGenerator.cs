using System.Threading;
using System.Threading.Tasks;
using NetVips;

namespace Mnema.Services.Covers;

public interface ICoverGenerator
{
    Task<Image> CreateCover(string title, CancellationToken cancellationToken = default);
}
