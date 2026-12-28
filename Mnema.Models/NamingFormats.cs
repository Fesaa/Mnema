namespace Mnema.Models;

public static class NamingFormats
{
    public const string Chapter = "{Title}[ Vol. {Volume}][ Ch. {Chapter:#4}]";
    public const string OneShot = "{Title}[ {ChapterTitle}]";
    public const string Book = "{Title}[ Vol. {Volume}][ - {BookTitle}]";
}
