using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;
using System;

namespace Mnema.Services;

public class ImportRunService(
    IUnitOfWork unitOfWork,
    IServiceProvider serviceProvider): IImportRunService
{
    public async Task<List<IntegrationType>> GetImportableIntegrations(CancellationToken cancellationToken)
    {
        var configured = await unitOfWork.IntegrationRepository.GetInUseTypesAsync(cancellationToken);

        return configured
            .Where(type => serviceProvider.GetKeyedService<IIntegrationImporter>(type) != null)
            .ToList();
    }

    public Task<FormDefinition> GetImportForm(IntegrationType type, CancellationToken cancellationToken)
    {
        return ImporterFor(type).GetImportForm(cancellationToken);
    }

    public async Task StartIntegrationImport(IntegrationType type, MetadataBag metadata, CancellationToken cancellationToken)
    {
        await ImporterFor(type).Validate(metadata, cancellationToken);

        BackgroundJob.Enqueue<IImportRunService>(s => s.RunIntegrationImport(type, metadata, CancellationToken.None));
    }

    public Task RunIntegrationImport(IntegrationType type, MetadataBag metadata, CancellationToken cancellationToken)
    {
        return ImporterFor(type).Import(metadata, cancellationToken);
    }

    private IIntegrationImporter ImporterFor(IntegrationType type)
    {
        return serviceProvider.GetKeyedService<IIntegrationImporter>(type)
               ?? throw new BadRequestException("errors.imports.unsupported-source", type);
    }
}
