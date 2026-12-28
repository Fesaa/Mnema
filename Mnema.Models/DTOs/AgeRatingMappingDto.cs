using Mnema.Models.GenericForms;
using Mnema.Models.Publication;

namespace Mnema.Models.DTOs;

public sealed record AgeRatingMappingDto
{
    [FormField(HideText = true), FormRequired]
    public required string Tag { get; set; }
    [SelectField("pipes.age-rating-pipe", HideText = true)]
    public required AgeRating AgeRating { get; set; }
}
