using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Mnema.Common;
using Mnema.Models.DTOs.UI;
using Mnema.Models.GenericForms;
using Xunit;

namespace Mnema.Tests.Models.GenericForms;

public class FormGeneratorTests
{
    private enum Colour { Red, Green, Blue }

    [Form("types", DescriptionKey = "description")]
    private class Types
    {
        public Guid Id { get; set; }
        [FormField] public string Text { get; set; } = "";
        [FormField] public int Number { get; set; }
        [FormField] public bool Switch { get; set; }
        [FormField] public List<string> Tags { get; set; } = [];
        [SelectField("pipes.colour")] public Colour Colour { get; set; }
        [SelectField("pipes.colour")] public Colour? Optional { get; set; }
        [SelectField("pipes.colour")] public List<Colour> Colours { get; set; } = [];
        [FormField] public List<Row> Rows { get; set; } = [];
        [TextAreaField] public string Area { get; set; } = "";
        [DirectoryField] public string Directory { get; set; } = "";
        [MultiTextField] public List<string> Roles { get; set; } = [];
        [CheckBoxField] public bool Check { get; set; }
    }

    private record Row([property: FormField(HideText = true), FormRequired] string FirstName, int Ignored);

    private static FormFieldDefinition Control(FormDefinition form, string field) => form.Controls.Single(c => c.Field == field);

    [Fact]
    public void For_InfersControls_AndSkipsPropertiesWithoutAttribute()
    {
        var form = FormGenerator.For<Types>().Build();

        Assert.Equal("types", form.Key);
        Assert.Equal("description", form.DescriptionKey);
        Assert.Equal([
            ("text", FormFieldType.Text, FieldValueType.String),
            ("number", FormFieldType.Text, FieldValueType.Integer),
            ("switch", FormFieldType.Switch, FieldValueType.Boolean),
            ("tags", FormFieldType.CommaSeparatedValues, FieldValueType.String),
            ("colour", FormFieldType.DropDown, FieldValueType.Integer),
            ("optional", FormFieldType.DropDown, FieldValueType.Integer),
            ("colours", FormFieldType.MultiSelect, FieldValueType.Integer),
            ("rows", FormFieldType.Array, FieldValueType.String),
            ("area", FormFieldType.TextArea, FieldValueType.String),
            ("directory", FormFieldType.Directory, FieldValueType.String),
            ("roles", FormFieldType.MultiText, FieldValueType.String),
            ("check", FormFieldType.CheckBox, FieldValueType.Boolean),
        ], form.Controls.Select(c => (c.Field, c.FieldType, c.ValueType)));
    }

    [Fact]
    public void For_Enums_GetOptions_AndOptionalOnesStartEmpty()
    {
        var form = FormGenerator.For<Types>().Build();

        var colour = Assert.IsType<DropDownFieldDefinition<Colour>>(Control(form, "colour"));
        Assert.Equal([Colour.Red, Colour.Green, Colour.Blue], colour.Options.Select(o => o.Value));
        Assert.All(colour.Options, o => Assert.Equal("pipes.colour", o.TranslationPrefix));

        var optional = Assert.IsType<DropDownFieldDefinition<Colour?>>(Control(form, "optional"));
        Assert.Null(optional.DefaultValue);
        Assert.Equal(3, optional.Options.Count);
    }

    [Fact]
    public void For_ArrayRows_UseAttributesOfTheItem()
    {
        var rows = Assert.IsType<ArrayFieldDefinition>(Control(FormGenerator.For<Types>().Build(), "rows"));

        var row = Assert.Single(rows.Controls);
        Assert.Equal("firstName", row.Field);
        Assert.True(row.HideText);
        Assert.Contains("required", row.Validators.Keys);
    }

    private class Settings
    {
        [FormField(Key = "other-key", Group = "g", WikiLink = "wiki", Advanced = true, ForceSingle = true, HideText = true, Hidden = true, Component = "custom", DefaultValue = 3),
         FormMin(1), FormMax(5)]
        public int Amount { get; set; }

        [JsonPropertyName("title")] [FormField(DefaultValue = "abc"), FormLength(2, 4), FormPattern("^a")]
        public string TempTitle { get; set; } = "";
    }

    [Fact]
    public void For_CopiesAttribute_AndValidators()
    {
        var form = FormGenerator.For<Settings>("key").Build();

        var amount = Assert.IsType<IntegerFieldDefinition>(form.Controls[0]);
        Assert.Equal(("other-key", "amount", "g", "wiki", 3), (amount.Key, amount.Field, amount.GroupKey, amount.WikiLink, amount.DefaultValue));
        Assert.True(amount is { Advanced: true, ForceSingle: true, HideText: true, Hidden: true, Component: "custom" });
        Assert.Equal([1], amount.Validators["min"]);
        Assert.Equal([5], amount.Validators["max"]);

        var title = Assert.IsType<TextFieldDefinition>(form.Controls[1]);
        Assert.Equal(("title", "title", "abc"), (title.Key, title.Field, title.DefaultValue));
        Assert.Equal(["maxLength", "minLength", "pattern"], title.Validators.Keys.Order());
    }

    [Fact]
    public void For_WithoutKey_Throws() => Assert.Throws<InvalidOperationException>(() => FormGenerator.For<Settings>());

    private class Base
    {
        [FormField] public string A { get; set; } = "";
        [FormField] public string B { get; set; } = "";
    }

    private class Ordered : Base
    {
        [FormField] public string C { get; set; } = "";
        [FormField(Before = nameof(A))] public string First { get; set; } = "";
        [FormField(After = nameof(A))] public string AfterA { get; set; } = "";
        [FormField(After = nameof(AfterA))] public string Nested { get; set; } = "";
        [FormField(After = nameof(A))] public string AlsoAfterA { get; set; } = "";
    }

    [Fact]
    public void For_Order_BaseFirst_ThenBeforeAndAfter()
    {
        Assert.Equal(["first", "a", "afterA", "nested", "alsoAfterA", "b", "c"],
            FormGenerator.For<Ordered>("k").Build().Controls.Select(c => c.Field));
    }

    private class Loop
    {
        [FormField] public string Fine { get; set; } = "";
        [FormField(After = nameof(B))] public string A { get; set; } = "";
        [FormField(After = nameof(A))] public string B { get; set; } = "";
    }

    private class Unknown
    {
        public string NotInForm { get; set; } = "";
        [FormField(After = nameof(NotInForm))] public string A { get; set; } = "";
    }

    private class Both
    {
        [FormField] public string A { get; set; } = "";
        [FormField(Before = nameof(A), After = nameof(A))] public string B { get; set; } = "";
    }

    [Fact]
    public void For_InvalidOrder_Throws()
    {
        Assert.Contains("loop: A, B", Assert.Throws<InvalidOperationException>(() => FormGenerator.For<Loop>("k")).Message);
        Assert.Contains("NotInForm", Assert.Throws<InvalidOperationException>(() => FormGenerator.For<Unknown>("k")).Message);
        Assert.Throws<InvalidOperationException>(() => FormGenerator.For<Both>("k"));
    }

    private class WithRow
    {
        [FormField(Row = "r", Group = "g")] public string A { get; set; } = "";
        [FormField] public string B { get; set; } = "";
        [FormField(Row = "r", Group = "g")] public string C { get; set; } = "";
    }

    private class RowWithTwoGroups
    {
        [FormField(Row = "r", Group = "g")] public string A { get; set; } = "";
        [FormField(Row = "r")] public string B { get; set; } = "";
    }

    [Fact]
    public void For_Row_IsPlacedAtItsFirstField()
    {
        var form = FormGenerator.For<WithRow>("k").Build();

        var row = Assert.IsType<FormFieldRow>(form.Controls[0]);
        Assert.Equal("g", row.GroupKey);
        Assert.Equal(["a", "c"], row.Controls.Select(c => c.Field));
        Assert.Equal("b", form.Controls[1].Field);

        Assert.Throws<InvalidOperationException>(() => FormGenerator.For<RowWithTwoGroups>("k").Build());
    }

    [Fact]
    public void Builder_OptionsAndAppend()
    {
        var form = FormGenerator.For<Types>()
            .Options(x => x.Roles, [SelectOption<string>.FromString("admin")])
            .Options(x => x.Colour, [Colour.Blue])
            .Options(x => x.Colours, [Colour.Green])
            .Append(new SwitchFieldDefinition { Key = "extra" })
            .Build();

        Assert.Equal("admin", Assert.Single(Assert.IsType<MultiTextFieldDefinition>(Control(form, "roles")).Options).Value);

        var colour = Assert.Single(Assert.IsType<DropDownFieldDefinition<Colour>>(Control(form, "colour")).Options);
        Assert.Equal((Colour.Blue, "pipes.colour"), (colour.Value, colour.TranslationPrefix));
        Assert.Equal(Colour.Green, Assert.Single(Assert.IsType<MultiSelectFieldDefinition<Colour>>(Control(form, "colours")).Options).Value);

        Assert.Equal("extra", form.Controls[^1].Key);
    }

    [Fact]
    public void Builder_InvalidOptions_Throw()
    {
        Assert.Throws<ArgumentException>(() => FormGenerator.For<Types>().Options(x => x.Id, [SelectOption<string>.FromString("a")]));
        Assert.Throws<InvalidOperationException>(() => FormGenerator.For<Types>().Options(x => x.Text, [SelectOption<string>.FromString("a")]).Build());
        Assert.Throws<InvalidOperationException>(() => FormGenerator.For<Types>().Options(x => x.Colour, [new SelectOption<int>("a", 1)]).Build());
    }

    private class WrongDefault { [FormField(DefaultValue = "3")] public int A { get; set; } }
    private class UnsupportedDefault { [FormField(DefaultValue = "a")] public List<string> A { get; set; } = []; }
    private class UnsupportedType { [FormField] public DateTime A { get; set; } }
    private class WrongAttribute { [DirectoryField] public bool A { get; set; } }

    [Fact]
    public void For_Mistakes_Throw()
    {
        Assert.Throws<InvalidOperationException>(() => FormGenerator.For<WrongDefault>("k").Build());
        Assert.Throws<InvalidOperationException>(() => FormGenerator.For<UnsupportedDefault>("k").Build());
        Assert.Throws<InvalidOperationException>(() => FormGenerator.For<UnsupportedType>("k").Build());
        Assert.Throws<InvalidOperationException>(() => FormGenerator.For<WrongAttribute>("k").Build());
    }

    private static class Keys
    {
        [FormField, FormRequired] public static readonly IMetadataKey<string> ApiKey = MetadataKeys.String("api_key");
        [FormField] internal static readonly IMetadataKey<bool> On = MetadataKeys.Bool("on", true);
        [FormField(DefaultValue = false)] public static readonly IMetadataKey<bool> Overwritten = MetadataKeys.Bool("overwritten", true);
        [FormField] public static readonly IMetadataKey<int> NoFallback = MetadataKeys.Int("no_fallback");
        [SelectField("p")] public static readonly IMetadataKey<Colour> Colour = MetadataKeys.Enum<Colour>("colour", FormGeneratorTests.Colour.Blue);
        [FormField(Before = nameof(ApiKey))] public static readonly IMetadataKey<List<Row>> Rows = MetadataKeys.JsonArray<Row>("rows");
        public static readonly IMetadataKey<string> NotInForm = MetadataKeys.String("no");
    }

    private static class NotAKey { [FormField] public static readonly string A = ""; }

    [Fact]
    public void ForKeys_UsesKey_AndFallback()
    {
        var controls = FormGenerator.ForKeys(typeof(Keys));

        Assert.Equal(["rows", "api_key", "on", "overwritten", "no_fallback", "colour"], controls.Select(c => c.Key));
        Assert.All(controls, c => Assert.Equal("metadata", c.Field));

        // Metadata is read back case-sensitive
        Assert.Equal("FirstName", Assert.Single(Assert.IsType<ArrayFieldDefinition>(controls[0]).Controls).Field);
        Assert.Contains("required", controls[1].Validators.Keys);
        Assert.True(Assert.IsType<SwitchFieldDefinition>(controls[2]).DefaultValue);
        Assert.False(Assert.IsType<SwitchFieldDefinition>(controls[3]).DefaultValue);
        Assert.Null(Assert.IsType<IntegerFieldDefinition>(controls[4]).DefaultValue);
        Assert.Equal(Colour.Blue, Assert.IsType<DropDownFieldDefinition<Colour>>(controls[5]).DefaultValue);

        Assert.Throws<InvalidOperationException>(() => FormGenerator.ForKeys(typeof(NotAKey)));
    }

    [Fact]
    public void Field_SharedKey_WithAttributeAndOptions()
    {
        var language = MetadataKeys.String("tl-lang", "en");

        var control = Assert.IsType<DropDownFieldDefinition<string>>(FormGenerator
            .Field(language, new SelectFieldAttribute { Advanced = true }, new FormRequiredAttribute())
            .WithOptions([SelectOption<string>.FromString("en"), SelectOption<string>.FromString("fr")]));

        Assert.Equal(("tl-lang", "metadata", "en", true), (control.Key, control.Field, control.DefaultValue, control.Advanced));
        Assert.Equal(["en", "fr"], control.Options.Select(o => o.Value));
        Assert.Contains("required", control.Validators.Keys);
        Assert.Throws<InvalidOperationException>(() => FormGenerator.Field(language, new FormFieldAttribute { Key = "other" }));
    }
}
