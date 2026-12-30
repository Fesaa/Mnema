using System;
using System.Linq;
using Microsoft.Extensions.Localization;
using Mnema.Common.Exceptions;
using Mnema.Common.Localization;
using NSubstitute;

namespace Mnema.Tests.Common.Localization;

public class LocalizedExceptionTests
{
    [Fact]
    public void Message_IsInTheDefaultLanguage()
    {
        var inner = new InvalidOperationException();
        var ex = new MnemaException(inner, "errors.file-not-found", "a.cbz");

        Assert.Equal("File not found: a.cbz", ex.Message);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void Localize_UsesTheGivenLanguage()
    {
        var localizer = Substitute.For<IStringLocalizer>();
        localizer["errors.file-not-found", "a.cbz"].Returns(new LocalizedString("errors.file-not-found", "Niet gevonden: a.cbz"));

        var ex = new BadRequestException("errors.file-not-found", "a.cbz");

        Assert.Equal("Niet gevonden: a.cbz", ex.Localize(localizer));
    }

    [Fact]
    public void Localize_UnknownKey_IsShownAsIs()
    {
        Assert.Equal("As is {0}", new BadRequestException("As is {0}").Localize(Translations.Default));
    }

    [Fact]
    public void DefaultTexts_CanBeFormatted()
    {
        var arguments = Enumerable.Repeat<object>(1, 10).ToArray();

        foreach (var text in Translations.Default.GetAllStrings(false))
        {
            Assert.False(string.IsNullOrWhiteSpace(text.Value), text.Name);
            Assert.False(Translations.Default[text.Name, arguments].ResourceNotFound);
        }
    }
}
