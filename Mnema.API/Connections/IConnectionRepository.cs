using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Data;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;
using Mnema.Models.Enums;

namespace Mnema.API.Connections;

public interface IConnectionRepository : IEntityRepository<Connection, ConnectionDto>
{
    Task<bool> ConnectionExistsForType(ConnectionType type, CancellationToken cancellationToken);
}
