using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Models.Entities.Interfaces;

namespace Mnema.API.Data;

public interface IEntityRepository<TEntity, TEntityDto>: IDbOnlyEntityRepository<TEntity>
    where TEntity : IDatabaseEntity
    where TEntityDto : IDatabaseEntity
{
    Task<TEntityDto?> GetDtoById(Guid id, CancellationToken ct = default);
    Task<PagedList<TEntityDto>> GetAllDtosPaged(PaginationParams paginationParams, CancellationToken ct = default);
    Task<List<TEntityDto>> GetAllDtos(CancellationToken ct = default);
}
