using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Releases;
using Mnema.API.Data;
using Mnema.Common.Exceptions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;

namespace Mnema.Services.Releases;

internal class ReleaseProfileService(IUnitOfWork unitOfWork, IReleaseNameParser nameParser) : IReleaseProfileService
{
    public async Task<Guid> Save(ReleaseProfileDto dto, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(dto.Name))
            throw new BadRequestException("A profile needs a name");
        if (dto.UpgradesEnabled && dto.UpgradeUntilScore < dto.MinimumScore)
            throw new BadRequestException("The score to upgrade until cannot be lower than the minimum score");

        var repository = unitOfWork.ReleaseProfileRepository;

        var profile = dto.Id == Guid.Empty
            ? new ReleaseProfile { Name = dto.Name }
            : await repository.GetById(dto.Id, cancellationToken) ?? throw new NotFoundException();

        Apply(dto, profile);

        // Throws if a rule is invalid
        _ = new ReleaseEvaluator(profile);

        if (profile.Id == Guid.Empty)
        {
            repository.Add(profile);
        }
        else
        {
            repository.Update(profile);
        }

        if (profile.IsDefault)
            await repository.ClearDefault(profile.Id, cancellationToken);

        await unitOfWork.CommitAsync(cancellationToken);

        return profile.Id;
    }

    public ReleaseProfileTestResultDto Test(TestReleaseProfileDto dto)
    {
        var profile = new ReleaseProfile { Name = dto.Profile.Name };
        Apply(dto.Profile, profile);

        var evaluator = new ReleaseEvaluator(profile);
        var subject = new ReleaseSubject(nameParser, dto.FileName, dto.ReleaseTitle, dto.FileSize);
        var evaluation = evaluator.Evaluate(subject);

        return new ReleaseProfileTestResultDto
        {
            Groups = subject.Attributes.Groups,
            Source = subject.Attributes.Source,
            MatchedRules = evaluator.MatchingRules(subject).ToList(),
            Score = evaluation.Score,
            Verdict = evaluation.Verdict,
        };
    }

    public async Task<List<string>> GetKnownGroups(CancellationToken cancellationToken = default)
    {
        var names = await unitOfWork.AcquiredReleaseRepository.GetTorrentFileNames(cancellationToken);

        return names
            .SelectMany(n => nameParser.ParseFile(n.FileName, n.ReleaseTitle).Groups)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void Apply(ReleaseProfileDto dto, ReleaseProfile profile)
    {
        profile.Name = dto.Name.Trim();
        profile.IsDefault = dto.IsDefault;
        profile.MinimumScore = dto.MinimumScore;
        profile.UpgradesEnabled = dto.UpgradesEnabled;
        profile.UpgradeUntilScore = dto.UpgradeUntilScore;
        profile.Rules = dto.Rules;
    }
}
