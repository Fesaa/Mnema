using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Mnema.API.Content.Parsing;
using Mnema.Common.Extensions;
using Mnema.Models.Enums;

namespace Mnema.Services.Parsing;

public class ReleaseNameParser: IReleaseNameParser
{
    private const RegexOptions MatchOptions = RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(500);

    private const string ImageFormats = @"jxl|jpe?g[-_ ]?xl|avif|webp|png\d*|jpe?g";

    private static readonly Regex ExtensionRegex = new(@"\.(?:cb[z7rt]|zip|rar|7z|epub|pdf)$", MatchOptions, RegexTimeout);

    private static readonly Regex TokenRegex = new(@"\((?<Token>[^()\[\]{}]+)\)|\[(?<Token>[^()\[\]{}]+)\]|\{(?<Token>[^()\[\]{}]+)\}",
        MatchOptions, RegexTimeout);

    private static readonly Regex ImageFormatSuffixRegex = new($@"[-_ ](?:{ImageFormats})$", MatchOptions, RegexTimeout);
    private static readonly Regex DigitalRegex = new(@"^digital(?<Compilation>[-_ ]compilations?)?$", MatchOptions, RegexTimeout);

    private static readonly Regex DescriptionRegex = new(
        $@"^(?:{ImageFormats}|[\d\s.\-–]+|completed?|partial|ongoing|mtl|colou?red|audiobook|raws?|english(?: translation)?|f\d*|fixed)$",
        MatchOptions, RegexTimeout);

    private static readonly char[] Separators = [',', '+', '/', '&'];
    private static readonly char[] Digits = [.. "0123456789"];

    public ReleaseAttributes Parse(string name)
    {
        name = ExtensionRegex.Replace(name.Trim(), string.Empty);

        List<string> groups = [];
        var source = ReleaseSource.Unknown;

        // Brackets before the volume or chapter are part of the title, unless the name starts with them
        var lastNumber = TokenRegex.Replace(name, m => new string(' ', m.Length)).LastIndexOfAny(Digits);

        foreach (Match token in TokenRegex.Matches(name))
        {
            List<string> unknown = [];

            const StringSplitOptions splitOptions = StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries;
            foreach (var part in token.Groups["Token"].Value.Split(Separators, splitOptions))
            {
                if (DigitalRegex.Match(part) is { Success: true } digital)
                {
                    source = digital.Groups["Compilation"].Success ? ReleaseSource.DigitalCompilation : ReleaseSource.Digital;
                }
                else if (!DescriptionRegex.IsMatch(part))
                {
                    unknown.Add(ImageFormatSuffixRegex.Replace(part, string.Empty));
                }
            }

            // The group comes last
            if (unknown.Count > 0 && (token.Index == 0 || token.Index > lastNumber))
                groups = unknown;
        }

        return new ReleaseAttributes(groups.Distinct(StringComparer.OrdinalIgnoreCase).ToList(), source);
    }

    public ReleaseAttributes ParseFile(string fileName, string releaseTitle)
    {
        var file = Parse(fileName);
        var release = Parse(releaseTitle);

        return new ReleaseAttributes(
            file.Groups.Count > 0 ? file.Groups : release.Groups,
            file.Source != ReleaseSource.Unknown ? file.Source : release.Source);
    }
}
