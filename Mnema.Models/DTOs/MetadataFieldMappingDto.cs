using System.ComponentModel.DataAnnotations;
using Mnema.Models.Enums;
using Mnema.Models.GenericForms;

namespace Mnema.Models.DTOs;

public sealed record MetadataFieldMappingDto
{
    public int Id { get; set; }
    [EnumDataType(typeof(MetadataFieldType))]
    [SelectField("pipes.metadata-field-type-pipe", HideText = true)]
    public MetadataFieldType SourceType { get; set; }
    /// <summary>
    /// The string in the source
    /// </summary>
    [FormField(HideText = true), FormRequired]
    public string SourceValue { get; set; }
    [EnumDataType(typeof(MetadataFieldType))]
    [SelectField("pipes.metadata-field-type-pipe", HideText = true)]
    public MetadataFieldType DestinationType { get; set; }
    /// <summary>
    /// Write the string as this in the Destination (can also just be the Source)
    /// </summary>
    [FormField(HideText = true), FormRequired]
    public string DestinationValue { get; set; }
    /// <summary>
    /// If true, the tag will be Moved over vs Copied over
    /// </summary>
    [FormField(HideText = true), FormRequired]
    public bool ExcludeFromSource { get; set; }
}
