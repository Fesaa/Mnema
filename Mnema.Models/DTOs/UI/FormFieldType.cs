namespace Mnema.Models.DTOs.UI;

public enum FormFieldType
{
    Switch = 0,
    DropDown = 1,
    MultiSelect = 2,
    Text = 3,
    Directory = 4,
    MultiText = 5,
    Array = 6,
    CommaSeparatedValues = 7,
    CheckBox = 8,
    FieldRow = 9,
    /// <summary>
    ///     Enum rendered as a segmented button group (rounded rectangle split into all options),
    ///     for small enums where a dropdown is overkill
    /// </summary>
    EnumButtons = 10,
}
