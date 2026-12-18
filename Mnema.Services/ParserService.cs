using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Mnema.API.Content.Parsing;
using Mnema.Common.Extensions;
using Mnema.Models.Enums;
using Mnema.Models.Publication;

namespace Mnema.Services;

/// <summary>
/// This class has been copied and modified from
/// https://github.com/Kareadita/Kavita/blob/develop/API/Services/Tasks/Scanner/Parser/Parser.cs on 2026/01/17.
/// Original Copyright (c) [2020] majora2007
/// Modifications Copyright (c) 2026 Amelia / Mnema
/// </summary>
///
/// This program is free software: you can redistribute it and/or modify
/// it under the terms of the GNU General Public License as published by
/// the Free Software Foundation, either version 3 of the License, or
/// (at your option) any later version.
///
/// This program is distributed in the hope that it will be useful,
/// but WITHOUT ANY WARRANTY; without even the implied warranty of
/// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
/// GNU General Public License for more details.
///
/// You should have received a copy of the GNU General Public License
/// along with this program.  If not, see <https://www.gnu.org/licenses/>.
public partial class ParserService: IParserService
{
    private const string DefaultChapter = "-100000";
    private const string LooseLeafVolume = "-100000";

    /// <summary>
    /// The Volume Number of Specials to reside in
    /// </summary>
    public const int SpecialVolumeNumber = 100_000;

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(2000);

    private const string ImageFileExtensions = @"(\.png|\.jpeg|\.jpg|\.webp|\.gif|\.avif)"; // Don't forget to update CoverChooser
    private const string ArchiveFileExtensions = @"\.cbz|\.zip|\.rar|\.cbr|\.tar.gz|\.7zip|\.7z|\.cb7|\.cbt";
    private const string EpubFileExtension = @"\.epub";
    private const string BookFileExtensions = EpubFileExtension;
    private const string XmlRegexExtensions = @"\.xml";

    private const string SupportedExtensions =
        ArchiveFileExtensions + "|" + ImageFileExtensions + "|" + BookFileExtensions;

    private const RegexOptions MatchOptions =
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;

    private static readonly char[] LeadingZeroesTrimChars = ['0'];

    private static readonly char[] SpacesAndSeparators = ['\0', '\t', '\r', ' ', '-', ','];

    private static readonly char[] SeriesSplitCharacters = ['|', '/'];


    private const string Number = @"\d+(\.\d)?";
    private const string NumberRange = Number + @"(-" + Number + @")?";

    /// <summary>
    /// non-greedy matching of a string where parenthesis are balanced
    /// </summary>
    private const string BalancedParen = @"(?:[^()]|(?<open>\()|(?<-open>\)))*?(?(open)(?!))";
    /// <summary>
    /// non-greedy matching of a string where square brackets are balanced
    /// </summary>
    private const string BalancedBracket = @"(?:[^\[\]]|(?<open>\[)|(?<-open>\]))*?(?(open)(?!))";
    /// <summary>
    /// Matches [Complete], release tags like [kmts] but not [ Complete ] or [kmts ]
    /// </summary>
    private const string TagsInBrackets = $@"\[(?!\s){BalancedBracket}(?<!\s)\]";


    /// <summary>
    /// An Appropriate guess at an ASIN being valid
    /// </summary>
    private static readonly Regex AsinRegex = new(@"^(B0|BT)[0-9A-Z]{8}$",
        MatchOptions, RegexTimeout);


    private static readonly Regex ImageRegex = new(ImageFileExtensions,
        MatchOptions, RegexTimeout);
    private static readonly Regex ArchiveFileRegex = new(ArchiveFileExtensions,
        MatchOptions, RegexTimeout);
    private static readonly Regex EpubFileRegex = new(EpubFileExtension,
        MatchOptions, RegexTimeout);
    private static readonly Regex ComicInfoArchiveRegex = new(@"\.cbz|\.cbr|\.cb7|\.cbt",
        MatchOptions, RegexTimeout);
    private static readonly Regex XmlRegex = new(XmlRegexExtensions,
        MatchOptions, RegexTimeout);
    private static readonly Regex BookFileRegex = new(BookFileExtensions,
        MatchOptions, RegexTimeout);
    private static readonly Regex CoverImageRegex = new(@"(?<!back[\s_-])(?<!\(back )(?<!back)(?:^|[^a-zA-Z0-9])(!?cover|folder)(?![a-zA-Z0-9]|s\b)",
        MatchOptions, RegexTimeout);
    private static readonly Regex FileExtensionSuffixRegex = new($@"(?:{SupportedExtensions})$",
        MatchOptions, RegexTimeout);

    /// <summary>
    /// Recognizes the Special token only
    /// </summary>
    private static readonly Regex SpecialTokenRegex = new(@"SP\d+",
        MatchOptions, RegexTimeout);

    /// <summary>
    /// An additional check to avoid situations like "One Piece - Vol 4 ch 2 - vol 6 omakes"
    /// </summary>
    private static readonly Regex DuplicateVolumeRegex = new Regex(
        @"(?i)(vol\.?|volume|v)(\s|_)*\d+.*?(vol\.?|volume|v)(\s|_)*\d+",
        MatchOptions, RegexTimeout);

    private static readonly Regex DuplicateChapterRegex = new Regex(
        @"(?i)(ch\.?|chapter|c)(\s|_)*\d+.*?(ch\.?|chapter|c)(\s|_)*\d+",
        MatchOptions, RegexTimeout);

    // Regex to detect range patterns that should NOT be treated as duplicates (History's Strongest c1-c4)
    private static readonly Regex VolumeRangeRegex = new Regex(
        @"(vol\.?|v)(\s|_)?\d+(\.\d+)?-(vol\.?|v)(\s|_)?\d+(\.\d+)?",
        MatchOptions, RegexTimeout);

    private static readonly Regex ChapterRangeRegex = new Regex(
        @"(ch\.?|c)(\s|_)?\d+(\.\d+)?-(ch\.?|c)(\s|_)?\d+(\.\d+)?",
        MatchOptions, RegexTimeout);

    // Regex to find volume number after a volume marker
    private static readonly Regex VolumeNumberRegex = new Regex(
        @"(vol\.?|volume|v)(\s|_)*(?<Volume>\d+(\.\d+)?(-\d+(\.\d+)?)?)",
        MatchOptions, RegexTimeout);

    // Regex to find chapter number after a chapter marker
    private static readonly Regex ChapterNumberRegex = new Regex(
        @"(ch\.?|chapter|c)(\s|_)*(?<Chapter>\d+(\.\d+)?(-\d+(\.\d+)?)?)",
        MatchOptions, RegexTimeout);


    private static readonly Regex[] MangaSeriesRegex =
    [
        // Libgen: [Series N - Series N] Title{Author}(Year, Publisher){Id}, second half of the brackets is often mangled
        new Regex(
            @"^\[\s*(?:(?<Series>[^\]]*?)\s+)?_?(?<Volume>\d+(?:\.\d+)?)\s+-\s+[^\]]*\]\s*[^{\]]*?\s*\{",
            MatchOptions, RegexTimeout),
        new Regex(
            @"^(?<Series>.+?)\s+\d+(?:-\d+)?\s+as\s+v(?<Volume>\d+(?:-\d+)?)",
            MatchOptions, RegexTimeout),
        // Thai Volume: เล่ม n -> Volume n
        new Regex(
            @"(?<Series>.+?)(เล่ม|เล่มที่)(\s)?(\.?)(\s|_)?(?<Volume>\d+(\-\d+)?(\.\d+)?)",
            MatchOptions, RegexTimeout),
        // Russian Volume: Том n -> Volume n, Тома n -> Volume
        new Regex(
            @"(?<Series>.+?)Том(а?)(\.?)(\s|_)?(?<Volume>\d+(?:(\-)\d+)?)",
            MatchOptions, RegexTimeout),
        // Russian Volume: n Том -> Volume n
        new Regex(
            @"(?<Series>.+?)(\s|_)?(?<Volume>\d+(?:(\-)\d+)?)(\s|_)Том(а?)",
            MatchOptions, RegexTimeout),
        // Russian Chapter: n Главa -> Chapter n
        new Regex(
            @"(?<Series>.+?)(?!Том)(?<!Том\.)\s\d+(\s|_)?(?<Chapter>\d+(?:\.\d+|-\d+)?)(\s|_)(Глава|глава|Главы|Глава)",
            MatchOptions, RegexTimeout),
        // Russian Chapter: Главы n -> Chapter n
        new Regex(
            @"(?<Series>.+?)(Глава|глава|Главы|Глава)(\.?)(\s|_)?(?<Chapter>\d+(?:.\d+|-\d+)?)",
            MatchOptions, RegexTimeout),
        // Grand Blue Dreaming - SP02
        new Regex(
            @"(?<Series>.*)(\b|_|-|\s)(?:sp)\d",
            MatchOptions, RegexTimeout),
        // Mad Chimera World - Volume 005 - Chapter 026.cbz (couldn't figure out how to get Volume negative lookaround working on below regex),
        // The Duke of Death and His Black Maid - Vol. 04 Ch. 054.5 - V4 Omake
        new Regex(
            @"(?<Series>.+?)(\s|_|-)+(?:Vol(ume|\.)?(\s|_|-)+\d+)(\s|_|-)+(?:(Ch|Chapter|Ch)\.?)(\s|_|-)+(?<Chapter>\d+)",
            MatchOptions,
            RegexTimeout),
        // [SugoiSugoi]_NEEDLESS_Vol.2_-_Disk_The_Informant_5_[ENG].rar, Yuusha Ga Shinda! - Vol.tbd Chapter 27.001 V2 Infection ①.cbz,
        // Nagasarete Airantou - Vol. 30 Ch. 187.5 - Vol.30 Omake
        new Regex(
            @"^(?<Series>.+?)(?:\s*|_|\-\s*)+(?:Ch(?:apter|\.|)\s*\d+(?:\.\d+)?(?:\s*|_|\-\s*)+)?Vol(?:ume|\.|)\s*(?:\d+|tbd)(?:\s|_|\-\s*).+",
            MatchOptions, RegexTimeout),
        // Ichiban_Ushiro_no_Daimaou_v04_ch34_[VISCANS].zip, VanDread-v01-c01.zip
        new Regex(
            @"(?<Series>.*)(\b|_)v(?<Volume>\d+-?\d*)(\s|_|-)",
            MatchOptions,
            RegexTimeout),
        // Gokukoku no Brynhildr - c001-008 (v01) [TrinityBAKumA], Black Bullet - v4 c17 [batoto]
        new Regex(
            @"(?<Series>.+?)( - )(?:v|vo|c|chapters|tome|t|ch)\d",
            MatchOptions, RegexTimeout),
        // Kedouin Makoto - Corpse Party Musume, Chapter 19 [Dametrans].zip
        new Regex(
            @"(?<Series>.*)(?:, Chapter )(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // Please Go Home, Akutsu-San! - Chapter 038.5 - Volume Announcement.cbz, My Charms Are Wasted on Kuroiwa Medaka - Ch. 37.5 - Volume Extras
        new Regex(
            @"(?<Series>.+?)(\s|_|-)(?!Vol)(\s|_|-)((?:Chapter)|(?:Ch\.))(\s|_|-)(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // [dmntsf.net] One Piece - Digital Colored Comics Vol. 20 Ch. 177 - 30 Million vs 81 Million.cbz
        new Regex(
            @"(?<Series>.+?):? (\b|_|-)(vol|tome)\.?(\s|-|_)?\d+",
            MatchOptions, RegexTimeout),
        // [xPearse] Kyochuu Rettou Chapter 001 Volume 1 [English] [Manga] [Volume Scans]
        new Regex(
            @"(?<Series>.+?):?(\s|\b|_|-)Chapter(\s|\b|_|-)\d+(\s|\b|_|-)(vol)(ume)",
            MatchOptions,
            RegexTimeout),
        // Kyochuu Rettou T3, Kyochuu Rettou - Tome 3
        new Regex(
            @"(?<Series>.+?):? (\b|_|-)(t\d+|tome(\b|_)\d+)",
            MatchOptions,
            RegexTimeout),
        // [xPearse] Kyochuu Rettou Volume 1 [English] [Manga] [Volume Scans]
        new Regex(
            @"(?<Series>.+?):? (\b|_|-)(vol)(ume)",
            MatchOptions,
            RegexTimeout),
        //Knights of Sidonia c000 (S2 LE BD Omake - BLAME!) [Habanero Scans]
        new Regex(
            @"(?<Series>.*?)(?<!\()\bc\d+\b",
            MatchOptions, RegexTimeout),
        //Tonikaku Cawaii [Volume 11], Darling in the FranXX - Volume 01.cbz
        new Regex(
            @"(?<Series>.*)(?: _|-|\[|\()\s?(vol(ume)?|tome|t\d+)",
            MatchOptions, RegexTimeout),
        // Momo The Blood Taker - Chapter 027 Violent Emotion.cbz, Grand Blue Dreaming - SP02 Extra (2019) (Digital) (danke-Empire).cbz
        new Regex(
            @"^(?<Series>(?!Vol).+?)(?:(ch(apter|\.)(\b|_|-|\s))|sp)\d",
            MatchOptions, RegexTimeout),
        // Historys Strongest Disciple Kenichi_v11_c90-98.zip, Killing Bites Vol. 0001 Ch. 0001 - Galactica Scanlations (gb)
        new Regex(
            @"(?<Series>.*) (\b|_|-)(v|ch\.?|c|s)\d+",
            MatchOptions, RegexTimeout),
        // Hinowa ga CRUSH! 018 (2019) (Digital) (LuCaZ).cbz
        new Regex(
            @"(?<Series>.*)\s+(?<Chapter>\d+)\s+(?:\(\d{4}\))\s",
            MatchOptions, RegexTimeout),
        // Goblin Slayer - Brand New Day 006.5 (2019) (Digital) (danke-Empire)
        new Regex(
            @"(?<Series>.*) (-)?(?<Chapter>\d+(?:.\d+|-\d+)?) \(\d{4}\)",
            MatchOptions, RegexTimeout),
        // Noblesse - Episode 429 (74 Pages).7z
        new Regex(
            @"(?<Series>.*)(\s|_)(?:Episode|Ep\.?)(\s|_)(?<Chapter>\d+(?:.\d+|-\d+)?)",
            MatchOptions, RegexTimeout),
        // Akame ga KILL! ZERO (2016-2019) (Digital) (LuCaZ)
        new Regex(
            @"(?<Series>.*)\(\d",
            MatchOptions, RegexTimeout),
        // Tonikaku Kawaii (Ch 59-67) (Ongoing)
        new Regex(
            @"(?<Series>.*)(\s|_)\((c\s|ch\s|chapter\s)",
            MatchOptions, RegexTimeout),
        // Fullmetal Alchemist chapters 101-108
        new Regex(
            @"(?<Series>.+?)(\s|_|\-)+?chapters(\s|_|\-)+?\d+(\s|_|\-)+?",
            MatchOptions, RegexTimeout),
        // It's Witching Time! 001 (Digital) (Anonymous1234)
        new Regex(
            @"(?<Series>.+?)(\s|_|\-)+?\d+(\s|_|\-)\(",
            MatchOptions, RegexTimeout),
        //Ichinensei_ni_Nacchattara_v01_ch01_[Taruby]_v1.1.zip must be before [Suihei Kiki]_Kasumi_Otoko_no_Ko_[Taruby]_v1.1.zip
        // due to duplicate version identifiers in file.
        new Regex(
            @"(?<Series>.*)(v|s)\d+(-\d+)?(_|\s)",
            MatchOptions, RegexTimeout),
        //[Suihei Kiki]_Kasumi_Otoko_no_Ko_[Taruby]_v1.1.zip
        new Regex(
            @"(?<Series>.*)(v|s)\d+(-\d+)?",
            MatchOptions, RegexTimeout),
        // Black Bullet (This is very loose, keep towards bottom)
        new Regex(
            @"(?<Series>.*)(_)(v|vo|c|volume)( |_)\d+",
            MatchOptions, RegexTimeout),
        // [Hidoi]_Amaenaideyo_MS_vol01_chp02.rar
        new Regex(
            @"(?<Series>.*)( |_)(vol\d+)?( |_)(?:Chp\.? ?\d+)",
            MatchOptions, RegexTimeout),
        // Mahoutsukai to Deshi no Futekisetsu na Kankei Chp. 1
        new Regex(
            @"(?<Series>.*)( |_)(?:Chp.? ?\d+)",
            MatchOptions, RegexTimeout),
        // Corpse Party -The Anthology- Sachikos game of love Hysteric Birthday 2U Chapter 01
        new Regex(
            @"^(?!Vol)(?<Series>.*)( |_)Chapter( |_)(\d+)",
            MatchOptions, RegexTimeout),

        // Fullmetal Alchemist chapters 101-108.cbz
        new Regex(
            @"^(?!vol)(?<Series>.*)( |_)(chapters( |_)?)\d+-?\d*",
            MatchOptions, RegexTimeout),
        // Umineko no Naku Koro ni - Episode 1 - Legend of the Golden Witch #1
        new Regex(
            @"^(?!Vol\.?)(?<Series>.*)( |_|-)(?<!-)(episode|chapter|(ch\.?) ?)\d+-?\d*",
            MatchOptions, RegexTimeout),
        // Baketeriya ch01-05.zip
        new Regex(
            @"^(?!Vol)(?<Series>.*)ch\d+-?\d?",
            MatchOptions, RegexTimeout),
        // Magi - Ch.252-005.cbz
        new Regex(
            @"(?<Series>.*)( ?- ?)Ch\.\d+-?\d*",
            MatchOptions, RegexTimeout),
        // Korean catch all for symbols 죠시라쿠! 2년 후 1권
        new Regex(
            @"^(?!Vol)(?!Chapter)(?<Series>.+?)(-|_|\s|#)\d+(-\d+)?(권|화|話)",
            MatchOptions, RegexTimeout),
        // [BAA]_Darker_than_Black_Omake-1, Bleach 001-002, Kodoja #001 (March 2016)
        new Regex(
            @"^(?!Vol)(?!Chapter)(?<Series>.+?)(-|_|\s|#)\d+(-\d+)?",
            MatchOptions, RegexTimeout),
        // Baketeriya ch01-05.zip, Akiiro Bousou Biyori - 01.jpg, Beelzebub_172_RHS.zip, Cynthia the Mission 29.rar, A Compendium of Ghosts - 031 - The Third Story_ Part 12 (Digital) (Cobalt001)
        new Regex(
            @"^(?!Vol\.?)(?!Chapter)(?<Series>.+?)(\s|_|-)(?<!-)(ch|chapter)?\.?\d+-?\d*",
            MatchOptions, RegexTimeout),
        // [BAA]_Darker_than_Black_c1 (This is very greedy, make sure it's close to last)
        new Regex(
            @"^(?!Vol)(?<Series>.*)( |_|-)(ch?)\d+",
            MatchOptions, RegexTimeout),
        // Japanese Volume: n巻 -> Volume n
        new Regex(
            @"(?<Series>.+?)第(?<Volume>\d+(?:(\-)\d+)?)巻",
            MatchOptions, RegexTimeout)

    ];

    private static readonly Regex[] ComicSeriesRegex =
    [
        // Thai Volume: เล่ม n -> Volume n
        new Regex(
            @"(?<Series>.+?)(เล่ม|เล่มที่)(\s)?(\.?)(\s|_)?(?<Volume>\d+(\-\d+)?(\.\d+)?)",
            MatchOptions, RegexTimeout),
        // Russian Volume: Том n -> Volume n, Тома n -> Volume
        new Regex(
            @"(?<Series>.+?)Том(а?)(\.?)(\s|_)?(?<Volume>\d+(?:(\-)\d+)?)",
            MatchOptions, RegexTimeout),
        // Russian Volume: n Том -> Volume n
        new Regex(
            @"(?<Series>.+?)(\s|_)?(?<Volume>\d+(?:(\-)\d+)?)(\s|_)Том(а?)",
            MatchOptions, RegexTimeout),
        // Russian Chapter: n Главa -> Chapter n
        new Regex(
            @"(?<Series>.+?)(?!Том)(?<!Том\.)\s\d+(\s|_)?(?<Chapter>\d+(?:\.\d+|-\d+)?)(\s|_)(Глава|глава|Главы|Глава)",
            MatchOptions, RegexTimeout),
        // Russian Chapter: Главы n -> Chapter n
        new Regex(
            @"(?<Series>.+?)(Глава|глава|Главы|Глава)(\.?)(\s|_)?(?<Chapter>\d+(?:.\d+|-\d+)?)",
            MatchOptions, RegexTimeout),
        // Tintin - T22 Vol 714 pour Sydney
        new Regex(
            @"(?<Series>.+?)\s?(\b|_|-)\s?((vol|tome|t)\.?)(?<Volume>\d+(-\d+)?)",
            MatchOptions, RegexTimeout),
        // Invincible Vol 01 Family matters (2005) (Digital)
        new Regex(
            @"(?<Series>.+?)(\b|_)((vol|tome|t)\.?)(\s|_)(?<Volume>\d+(-\d+)?)",
            MatchOptions, RegexTimeout),
        // Batman Beyond 2.0 001 (2013)
        new Regex(
            @"^(?<Series>.+?\S\.\d) (?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // 04 - Asterix the Gladiator (1964) (Digital-Empire) (WebP by Doc MaKS)
        new Regex(
            @"^(?<Volume>\d+)\s(-\s|_)(?<Series>.*(\d{4})?)( |_)(\(|\d+)",
            MatchOptions, RegexTimeout),
        // 01 Spider-Man & Wolverine 01.cbr
        new Regex(
            @"^(?<Volume>\d+)\s(?:-\s)(?<Series>.*) (\d+)?",
            MatchOptions, RegexTimeout),
        // Batman & Wildcat (1 of 3)
        new Regex(
            @"(?<Series>.*(\d{4})?)( |_)(?:\((?<Volume>\d+) of \d+)",
            MatchOptions, RegexTimeout),
        // Teen Titans v1 001 (1966-02) (digital) (OkC.O.M.P.U.T.O.-Novus), Aldebaran-Antares-t6
        new Regex(
            @"^(?<Series>.+?)(?: |_|-)(v|t)\d+",
            MatchOptions, RegexTimeout),
        // Amazing Man Comics chapter 25
        new Regex(
            @"^(?<Series>.+?)(?: |_)c(hapter) \d+",
            MatchOptions, RegexTimeout),
        // Amazing Man Comics issue #25
        new Regex(
            @"^(?<Series>.+?)(?: |_)i(ssue) #\d+",
            MatchOptions, RegexTimeout),
        // Batman Wayne Family Adventures - Ep. 001 - Moving In
        new Regex(
            @"^(?<Series>.+?)(\s|_|-)(?:Ep\.?)(\s|_|-)+\d+",
            MatchOptions, RegexTimeout),
        // Batgirl Vol.2000 #57 (December, 2004)
        new Regex(
            @"^(?<Series>.+?)Vol\.?\s?#?(?:\d+)",
            MatchOptions, RegexTimeout),
        // Batman & Robin the Teen Wonder #0
        new Regex(
            @"^(?<Series>.*)(?: |_)#\d+",
            MatchOptions, RegexTimeout),
        // Batman & Catwoman - Trail of the Gun 01, Batman & Grendel (1996) 01 - Devil's Bones, Teen Titans v1 001 (1966-02) (digital) (OkC.O.M.P.U.T.O.-Novus)
        new Regex(
            @"^(?<Series>.+?)(?: \d+)",
            MatchOptions, RegexTimeout),
        // Scott Pilgrim 02 - Scott Pilgrim vs. The World (2005)
        new Regex(
            @"^(?<Series>.+?)(?: |_)(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // The First Asterix Frieze (WebP by Doc MaKS)
        new Regex(
            @"^(?<Series>.*)(?: |_)(?!\(\d{4}|\d{4}-\d{2}\))\(",
            MatchOptions, RegexTimeout),
        // spawn-123, spawn-chapter-123 (from https://github.com/Girbons/comics-downloader)
        new Regex(
            @"^(?<Series>.+?)-(chapter-)?(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // MUST BE LAST: Batman & Daredevil - King of New York
        new Regex(
            @"^(?<Series>.*)",
            MatchOptions, RegexTimeout)
    ];

    private static readonly Regex[] MangaVolumeRegex =
    [
        // Libgen: [Series N - Series N] Title{Author}(Year, Publisher){Id}, second half of the brackets is often mangled
        new Regex(
            @"^\[\s*(?:(?<Series>[^\]]*?)\s+)?_?(?<Volume>\d+(?:\.\d+)?)\s+-\s+[^\]]*\]\s*[^{\]]*?\s*\{",
            MatchOptions, RegexTimeout),
        new Regex(
            @"\bas\s+v(?<Volume>\d+(?:-\d+)?)",
            MatchOptions, RegexTimeout),
        // Thai Volume: เล่ม n -> Volume n
        new Regex(
            @"(เล่ม|เล่มที่)(\s)?(\.?)(\s|_)?(?<Volume>\d+(\-\d+)?(\.\d+)?)",
            MatchOptions, RegexTimeout),
        // Dance in the Vampire Bund v16-17, Dance in the Vampire Bund Tome 1
        new Regex(
            @"(?<Series>.*)(\b|_)(v|tome(\s|_)?|t)(?<Volume>\d+-?\d+)(\s|_)",
            MatchOptions, RegexTimeout),
        // Nagasarete Airantou - Vol. 30 Ch. 187.5 - Vol.31 Omake
        new Regex(
            @"^(?<Series>.+?)(\s*Chapter\s*\d+)?(\s|_|\-\s)+((Vol(ume)?|tome)\.?(\s|_)?)(?<Volume>\d+(\.\d+)?)(.+?|$)",
            MatchOptions, RegexTimeout),
        // Historys Strongest Disciple Kenichi_v11_c90-98.zip or Dance in the Vampire Bund v16-17
        new Regex(
            @"(?<Series>.*)(\b|_)(?!\[)v(?<Volume>" + NumberRange + @")(?!\])(\b|_)",
            MatchOptions, RegexTimeout),
        // Kodomo no Jikan vol. 10, [dmntsf.net] One Piece - Digital Colored Comics Vol. 20.5-21.5 Ch. 177
        new Regex(
            @"(?<Series>.*)(\b|_)(vol\.? ?)(?<Volume>\d+(\.\d)?(-\d+)?(\.\d)?)",
            MatchOptions, RegexTimeout),
        // Killing Bites Vol. 0001 Ch. 0001 - Galactica Scanlations (gb)
        new Regex(
            @"(vol\.? ?)(?<Volume>\d+(\.\d)?)",
            MatchOptions, RegexTimeout),
        // Tonikaku Cawaii [Volume 11].cbz
        new Regex(
            @"((volume|tome)\s)(?<Volume>\d+(\.\d)?)",
            MatchOptions, RegexTimeout),
            // Tower Of God S01 014 (CBT) (digital).cbz, Tower Of God T01 014 (CBT) (digital).cbz,
        new Regex(
            @"(?<Series>.*)(\b|_)((S|T)(?<Volume>\d+)(\b|_))",
            MatchOptions, RegexTimeout),
        // vol_001-1.cbz for MangaPy default naming convention
        new Regex(
            @"(vol_)(?<Volume>\d+(\.\d)?)",
            MatchOptions, RegexTimeout),

        // Chinese Volume: 第n卷 -> Volume n, 第n册 -> Volume n, 幽游白书完全版 第03卷 天下 or 阿衰online 第1册
        new Regex(
            @"第(?<Volume>\d+)(卷|册)",
            MatchOptions, RegexTimeout),
        // Chinese Volume: 卷n -> Volume n, 册n -> Volume n
        new Regex(
            @"(卷|册)(?<Volume>\d+)",
            MatchOptions, RegexTimeout),
        // Korean Volume: 제n화|회|장 -> Volume n, n화|권|장 -> Volume n, 63권#200.zip -> Volume 63 (no chapter, #200 is just files inside)
        new Regex(
            @"제?(?<Volume>\d+(\.\d+)?)(권|화|장)",
            MatchOptions, RegexTimeout),
        // Korean Season: 시즌n -> Season n,
        new Regex(
            @"시즌(?<Volume>\d+(\-\d+)?)",
            MatchOptions, RegexTimeout),
        // Korean Season: 시즌n -> Season n, n시즌 -> season n
        new Regex(
            @"(?<Volume>\d+(\-|~)?\d+?)시즌",
            MatchOptions, RegexTimeout),
        // Korean Season: 시즌n -> Season n, n시즌 -> season n
        new Regex(
            @"시즌(?<Volume>\d+(\-|~)?\d+?)",
            MatchOptions, RegexTimeout),
        // Japanese Volume: n巻 -> Volume n
        new Regex(
            @"(?<Volume>\d+(?:(\-)\d+)?)巻",
            MatchOptions, RegexTimeout),
        // Russian Volume: Том n -> Volume n, Тома n -> Volume
        new Regex(
            @"Том(а?)(\.?)(\s|_)?(?<Volume>\d+(?:(\-)\d+)?)",
            MatchOptions, RegexTimeout),
        // Russian Volume: n Том -> Volume n
        new Regex(
            @"(\s|_)?(?<Volume>\d+(?:(\-)\d+)?)(\s|_)Том(а?)",
            MatchOptions, RegexTimeout)
    ];

    private static readonly Regex[] ComicVolumeRegex =
    [
        // Thai Volume: เล่ม n -> Volume n
        new Regex(
            @"(เล่ม|เล่มที่)(\s)?(\.?)(\s|_)?(?<Volume>\d+(\-\d+)?(\.\d+)?)",
            MatchOptions, RegexTimeout),
        // Teen Titans v1 001 (1966-02) (digital) (OkC.O.M.P.U.T.O.-Novus)
        new Regex(
            @"^(?<Series>.+?)(?: |_)(t|v)(?<Volume>" + NumberRange + @")",
            MatchOptions, RegexTimeout),
        // Batgirl Vol.2000 #57 (December, 2004)
        new Regex(
            @"^(?<Series>.+?)(?:\s|_)(v|vol|tome|t)\.?(\s|_)?(?<Volume>\d+)",
            MatchOptions, RegexTimeout),
        // Chinese Volume: 第n卷 -> Volume n, 第n册 -> Volume n, 幽游白书完全版 第03卷 天下 or 阿衰online 第1册
        new Regex(
            @"第(?<Volume>\d+)(卷|册)",
            MatchOptions, RegexTimeout),
        // Chinese Volume: 卷n -> Volume n, 册n -> Volume n
        new Regex(
            @"(卷|册)(?<Volume>\d+)",
            MatchOptions, RegexTimeout),
        // Korean Volume: 제n권 -> Volume n, n권  -> Volume n, 63권#200.zip
        new Regex(
            @"제?(?<Volume>\d+)권",
            MatchOptions, RegexTimeout),
        // Japanese Volume: n巻 -> Volume n
        new Regex(
            @"(?<Volume>\d+(?:(\-)\d+)?)巻",
            MatchOptions, RegexTimeout),
        // Russian Volume: Том n -> Volume n, Тома n -> Volume
        new Regex(
            @"Том(а?)(\.?)(\s|_)?(?<Volume>\d+(?:(\-)\d+)?)",
            MatchOptions, RegexTimeout),
        // Russian Volume: n Том -> Volume n
        new Regex(
            @"(\s|_)?(?<Volume>\d+(?:(\-)\d+)?)(\s|_)Том(а?)",
            MatchOptions, RegexTimeout)
    ];

    private static readonly Regex[] ComicChapterRegex =
    [
        // Thai Volume: บทที่ n -> Chapter n, ตอนที่ n -> Chapter n
        new Regex(
            @"(บทที่|ตอนที่)(\s)?(\.?)(\s|_)?(?<Chapter>\d+(\-\d+)?(\.\d+)?)",
            MatchOptions, RegexTimeout),
        // Batman & Wildcat (1 of 3)
        new Regex(
            @"(?<Series>.*(\d{4})?)( |_)(?:\((?<Chapter>\d+) of \d+)",
            MatchOptions, RegexTimeout),
        // Batman Beyond 04 (of 6) (1999)
        new Regex(
            @"(?<Series>.+?)(?<Chapter>\d+)(\s|_|-)?\(of",
            MatchOptions, RegexTimeout),
        // Batman Beyond 2.0 001 (2013)
        new Regex(
            @"^(?<Series>.+?\S\.\d) (?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // Teen Titans v1 001 (1966-02) (digital) (OkC.O.M.P.U.T.O.-Novus)
        new Regex(
            @"^(?<Series>.+?)(?: |_)v(?<Volume>\d+)(?: |_)(c? ?)(?<Chapter>(\d+(\.\d)?)-?(\d+(\.\d)?)?)(c? ?)",
            MatchOptions, RegexTimeout),
        // Batman & Robin the Teen Wonder #0
        new Regex(
            @"^(?<Series>.+?)(?:\s|_)#(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // Batman 2016 - Chapter 01, Batman 2016 - Issue 01, Batman 2016 - Issue #01, Blade Runner 2019 - Ch. 01
        new Regex(
            @"^(?<Series>.+?)((chapter|ch|c)\.?|issue)(_|\s)#?(?<Chapter>(\d+(\.\d)?)-?(\d+(\.\d)?)?)",
            MatchOptions, RegexTimeout),
        // Invincible 070.5 - Invincible Returns 1 (2010) (digital) (Minutemen-InnerDemons).cbr
        new Regex(
            @"^(?<Series>.+?)(?<!Vol)(?<!Vol.)(?<!Volume)(?<!Tome)(?:\s|_)(c? ?(chapter)?)(?<Chapter>(\d+(\.\d)?)-?(\d+(\.\d)?)?)(?!\d)(?![\s_]*-?[\s_]*(?:vol(?:ume)?|tome)(?![a-zA-Z]))(c? ?)-",
            MatchOptions, RegexTimeout),
        // Batgirl Vol.2000 #57 (December, 2004)
        new Regex(
            @"^(?<Series>.+?)(?:vol\.?\d+)\s#(?<Chapter>\d+)",
            MatchOptions,
            RegexTimeout),
        // Russian Chapter: Главы n -> Chapter n
        new Regex(
            @"(Глава|глава|Главы|Глава)(\.?)(\s|_)?(?<Chapter>\d+(?:.\d+|-\d+)?)",
            MatchOptions, RegexTimeout),
        // Russian Chapter: n Главa -> Chapter n
        new Regex(
            @"(?!Том)(?<!Том\.)\s\d+(\s|_)?(?<Chapter>\d+(?:\.\d+|-\d+)?)(\s|_)(Глава|глава|Главы|Глава)",
            MatchOptions, RegexTimeout),
        // Batman & Catwoman - Trail of the Gun 01, Batman & Grendel (1996) 01 - Devil's Bones, Teen Titans v1 001 (1966-02) (digital) (OkC.O.M.P.U.T.O.-Novus)
        new Regex(
            @"^(?<Series>.+?)(?<!Vol)(?<!Vol.)(?<!Volume)(?<!Tome)(?: (?<Chapter>\d+))(?!\d)(?![\s_]*-?[\s_]*(?:vol(?:ume)?|tome)(?![a-zA-Z]))",
            MatchOptions, RegexTimeout),
        // Saga 001 (2012) (Digital) (Empire-Zone)
        new Regex(
            @"(?<Series>.+?)(?: |_)(c? ?)(?<Chapter>(\d+(\.\d)?)-?(\d+(\.\d)?)?)\s\(\d{4}",
            MatchOptions, RegexTimeout),
        // Amazing Man Comics chapter 25
        new Regex(
            @"^(?!Vol)(?<Series>.+?)( |_)c(hapter)( |_)(?<Chapter>\d*)",
            MatchOptions, RegexTimeout),
        // Amazing Man Comics issue #25
        new Regex(
            @"^(?!Vol)(?<Series>.+?)( |_)i(ssue)( |_) #(?<Chapter>\d*)",
            MatchOptions, RegexTimeout),
        // spawn-123, spawn-chapter-123 (from https://github.com/Girbons/comics-downloader)
        new Regex(
            @"^(?<Series>.+?)-(chapter-)?(?<Chapter>\d+)",
            MatchOptions, RegexTimeout)
    ];

    private static readonly Regex[] MangaChapterRegex =
    [
        // Thai Chapter: บทที่ n -> Chapter n, ตอนที่ n -> Chapter n, เล่ม n -> Volume n, เล่มที่ n -> Volume n
        new Regex(
            @"(?<Volume>((เล่ม|เล่มที่))?(\s|_)?\.?\d+)(\s|_)(บทที่|ตอนที่)\.?(\s|_)?(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // Historys Strongest Disciple Kenichi_v11_c90-98.zip, ...c90.5-100.5
        // Trailing (?(Range)|(?![a-zA-Z])) keeps this from matching inside ripper/scanlator tags like "(c1fi7)"
        // (a bare short number glued to more letters) while still allowing ranges like c001-006x1.
        new Regex(
            @"(\b|_)(c|ch)(\.?\s?)(?<Chapter>(?>\d+(\.\d)?)(?<Range>-c?\d+(\.\d)?)?)(?(Range)|(?:x\d+)?(?![a-zA-Z]))",
            MatchOptions, RegexTimeout),
        // [Suihei Kiki]_Kasumi_Otoko_no_Ko_[Taruby]_v1.1.zip
        new Regex(
            @"v\d+\.(\s|_)(?<Chapter>\d+(?:.\d+|-\d+)?)",
            MatchOptions, RegexTimeout),
        // Umineko no Naku Koro ni - Episode 3 - Banquet of the Golden Witch #02.cbz (Rare case, if causes issue remove)
        new Regex(
            @"^(?<Series>.*)(?: |_)#(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // Green Worldz - Chapter 027, Kimi no Koto ga Daidaidaidaidaisuki na 100-nin no Kanojo Chapter 11-10
        new Regex(
            @"^(?!Vol)(?<Series>.*)\s?(?<!vol\. )\sChapter\s(?<Chapter>\d+(?:\.?[\d-]+)?)",
            MatchOptions, RegexTimeout),
        // Russian Chapter: Главы n -> Chapter n
        new Regex(
            @"(Глава|глава|Главы|Глава)(\.?)(\s|_)?(?<Chapter>\d+(?:.\d+|-\d+)?)",
            MatchOptions, RegexTimeout),

        // Hinowa ga CRUSH! 018 (2019) (Digital) (LuCaZ).cbz, Hinowa ga CRUSH! 018.5 (2019) (Digital) (LuCaZ).cbz
        new Regex(
            @"^(?<Series>.+?)(?<!Vol)(?<!Vol.)(?<!Volume)(?<!Tome)\s(\d\s)?(?<Chapter>\d+(?:\.\d+|-\d+)?)(?![\d.권])(?:\s\(\d{4}\))?(?!\d)(?![\s_]*-?[\s_]*(?:vol(?:ume)?|tome)(?![a-zA-Z]))(?!.*\bv\.?\d)(?!.*\b(?:vol(?:ume)?|tome)\.?\s*\d)(?<!\bv\.?\d.*)(?<!\b(?:vol(?:ume)?|tome)\.?\s*\d.*)(\b|_|-)",
            MatchOptions, RegexTimeout),
        // Tower Of God S01 014 (CBT) (digital).cbz
        new Regex(
            @"(?<Series>.*)\sS(?<Volume>\d+)\s(?<Chapter>\d+(?:.\d+|-\d+)?)",
            MatchOptions, RegexTimeout),
        // Beelzebub_01_[Noodles].zip, Beelzebub_153b_RHS.zip
        new Regex(
            @"^((?!v|vo|vol|Volume).)*(\s|_)(?<Chapter>\.?\d+(?:.\d+|-\d+)?)(?<Part>b)?(?!\d)(?![\s_]*-?[\s_]*(?:vol(?:ume)?|tome)(?![a-zA-Z]))(?!.*\bv\.?\d)(?!.*\b(?:vol(?:ume)?|tome)\.?\s*\d)(\s|_|\[|\()",
            MatchOptions, RegexTimeout),
        // Yumekui-Merry_DKThias_Chapter21.zip
        new Regex(
            @"Chapter(?<Chapter>\d+(-\d+)?)", //(?:.\d+|-\d+)?
            MatchOptions, RegexTimeout),
        // [Hidoi]_Amaenaideyo_MS_vol01_chp02.rar
        new Regex(
            @"(?<Series>.*)(\s|_)(vol\d+)?(\s|_)Chp\.? ?(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // Vol 1 Chapter 2
        new Regex(
            @"(?<Volume>((vol|volume|v))?(\s|_)?\.?\d+)(\s|_)(Chp|Chapter)\.?(\s|_)?(?<Chapter>\d+)",
            MatchOptions, RegexTimeout),
        // Chinese Chapter: 第n话 -> Chapter n, 【TFO汉化&Petit汉化】迷你偶像漫画第25话
        new Regex(
            @"第(?<Chapter>\d+)话",
            MatchOptions, RegexTimeout),
        // Korean Chapter: 제n화 -> Chapter n, 가디언즈 오브 갤럭시 죽음의 보석.E0008.7화#44
        new Regex(
            @"제?(?<Chapter>\d+\.?\d+)(회|화|장)",
            MatchOptions, RegexTimeout),
        // Korean Chapter: 第10話 -> Chapter n, [ハレム]ナナとカオル ～高校生のSMごっこ～　第1話
        new Regex(
            @"第?(?<Chapter>\d+(?:\.\d+|-\d+)?)話",
            MatchOptions, RegexTimeout),
        // Russian Chapter: n Главa -> Chapter n
        new Regex(
            @"(?!Том)(?<!Том\.)\s\d+(\s|_)?(?<Chapter>\d+(?:\.\d+|-\d+)?)(\s|_)(Глава|глава|Главы|Глава)",
            MatchOptions, RegexTimeout)
    ];

    private static readonly Regex MangaEditionRegex = new Regex(
        // Tenjo Tenge {Full Contact Edition} v01 (2011) (Digital) (ASTC).cbz
        // To Love Ru v01 Uncensored (Ch.001-007)
        @"\b(?:Omnibus(?:\s?Edition)?|Uncensored)\b",
        MatchOptions, RegexTimeout
    );

    // Matches anything between balanced parenthesis, tags between brackets, {} and {Complete}
    private static readonly Regex CleanupRegex = new Regex(
        $@"(?:\({BalancedParen}\)|{TagsInBrackets}|\{{\}}|\{{Complete\}})",
        MatchOptions, RegexTimeout
    );

    // If SP\d+ is in the filename, we force treat it as a special regardless if volume or chapter might have been found.
    private static readonly Regex SpecialMarkerRegex = new Regex(
        @"SP\d+",
        MatchOptions, RegexTimeout
    );

    private static readonly Regex EmptySpaceRegex = new Regex(
        @"\s{2,}",
        MatchOptions, RegexTimeout
    );

    // Don't strip parens for cases like rent-a-(really shy)-girlfriend
    private static readonly Regex GluedParenRegex = new Regex(
        $@"(?<=[a-z0-9]-?)\({BalancedParen}\)(?=-?[a-z0-9])",
        MatchOptions, RegexTimeout
    );

    public Format ParseFormat(string filePath)
    {
        if (IsArchive(filePath)) return Format.Archive;
        if (IsEpub(filePath)) return Format.Epub;

        return Format.Unsupported;
    }

    public string ParseEdition(string filePath)
    {
        filePath = ReplaceUnderscores(filePath);
        var match = MangaEditionRegex.Match(filePath);
        return match.Success ? match.Value : string.Empty;
    }

    private string ParseMangaSeries(string filename)
    {
        foreach (var regex in MangaSeriesRegex)
        {
            var matches = regex.Matches(filename);
            var group = matches
                .Select(match => match.Groups["Series"])
                .FirstOrDefault(group => group.Success && group != Match.Empty);

            if (group != null)
            {
                return CleanTitle(group.Value);
            }
        }

        return string.Empty;
    }

    private string ParseComicSeries(string filename)
    {
        foreach (var regex in ComicSeriesRegex)
        {
            var matches = regex.Matches(filename);
            var group = matches
                .Select(match => match.Groups["Series"])
                .FirstOrDefault(group => group.Success && group != Match.Empty);
            if (group != null) return CleanTitle(group.Value, true);
        }

        return string.Empty;
    }

    private string ParseMangaVolume(string filename)
    {
        filename = RemoveDuplicateVolumeIfExists(filename);

        foreach (var regex in MangaVolumeRegex)
        {
            var matches = regex.Matches(filename);
            foreach (var group in matches.Select(match => match.Groups))
            {
                if (!group["Volume"].Success || group["Volume"] == Match.Empty) continue;

                var value = group["Volume"].Value;
                var hasPart = group["Part"].Success;
                return FormatValue(value, hasPart);
            }
        }

        return LooseLeafVolume;
    }

    private string ParseComicVolume(string filename)
    {
        foreach (var regex in ComicVolumeRegex)
        {
            var matches = regex.Matches(filename);
            foreach (var group in matches.Select(match => match.Groups))
            {
                if (!group["Volume"].Success || group["Volume"] == Match.Empty) continue;

                var value = group["Volume"].Value;
                var hasPart = group["Part"].Success;
                return FormatValue(value, hasPart);
            }
        }

        return LooseLeafVolume;
    }


    private string FormatValue(string value, bool hasPart)
    {
        if (!value.Contains('-'))
        {
            return RemoveLeadingZeroes(hasPart ? AddChapterPart(value) : value);
        }

        var tokens = value.Split("-");
        var from = RemoveLeadingZeroes(tokens[0]);

        if (tokens.Length != 2) return from;

        // Occasionally users will use c01-c02 instead of c01-02, clean any leftover c
        if (tokens[1].StartsWith("c", StringComparison.InvariantCultureIgnoreCase))
        {
            tokens[1] = tokens[1].Replace("c", string.Empty, StringComparison.InvariantCultureIgnoreCase);
        }
        var to = RemoveLeadingZeroes(hasPart ? AddChapterPart(tokens[1]) : tokens[1]);
        return $"{from}-{to}";
    }

    private static string RemoveLeadingZeroes(string title)
    {
        var ret = title.TrimStart(LeadingZeroesTrimChars);
        return string.IsNullOrEmpty(ret) ? "0" : ret;
    }

    public Regex FileExtensionsForFormat(Format format)
    {
        return format switch
        {
            Format.Archive => ArchiveFileRegex,
            Format.Epub => EpubFileRegex,
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null)
        };
    }

    public string ParseSeries(string filename, ContentFormat type)
    {
        var series = type switch
        {
            ContentFormat.Manga => ParseMangaSeries(filename),
            ContentFormat.Comic => ParseComicSeries(filename),
            ContentFormat.Book or ContentFormat.LightNovel => ParseMangaSeries(filename),
            _ => string.Empty
        };

        if (!string.IsNullOrEmpty(series)) return series;

        return CleanTitle(FileExtensionSuffixRegex.Replace(filename, string.Empty));
    }

    public List<string> ParseSeriesCollection(string series)
    {
        const StringSplitOptions splitOptions = StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries;
        var matchedSeries = new List<string>();

        foreach (var splitCharacter in SeriesSplitCharacters)
        {
            if (!series.Contains(splitCharacter)) continue;

            var split = series.Split(splitCharacter, splitOptions);

            matchedSeries.AddRange(split);
        }

        return matchedSeries
            .Append(series)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct()
            .ToList();
    }

    public string ParseVolume(string filename, ContentFormat type)
    {
        return type switch
        {
            ContentFormat.Manga => ParseMangaVolume(filename),
            ContentFormat.Comic => ParseComicVolume(filename),
            ContentFormat.Book or ContentFormat.LightNovel => ParseMangaVolume(filename),
            _ => LooseLeafVolume
        };
    }

    public string ParseChapter(string filename, ContentFormat type)
    {
        return type switch
        {
            ContentFormat.Manga => ParseMangaChapter(filename),
            ContentFormat.Comic => ParseComicChapter(filename),
            ContentFormat.Book or ContentFormat.LightNovel => ParseMangaChapter(filename),
            _ => DefaultChapter
        };
    }

    private string ParseMangaChapter(string filename)
    {
        filename = RemoveDuplicateChapterIfExists(filename);

        foreach (var regex in MangaChapterRegex)
        {
            var matches = regex.Matches(filename);
            foreach (var groups in matches.Select(match => match.Groups))
            {
                if (!groups["Chapter"].Success || groups["Chapter"] == Match.Empty) continue;

                var value = groups["Chapter"].Value;
                var hasPart = groups["Part"].Success;

                return FormatValue(value, hasPart);
            }
        }

        return DefaultChapter;
    }

    private string AddChapterPart(string value)
    {
        if (value.Contains('.'))
        {
            return value;
        }

        return $"{value}.5";
    }

    private string ParseComicChapter(string filename)
    {
        foreach (var regex in ComicChapterRegex)
        {
            var matches = regex.Matches(filename);
            foreach (var groups in matches.Select(match => match.Groups))
            {
                if (!groups["Chapter"].Success || groups["Chapter"] == Match.Empty) continue;
                var value = groups["Chapter"].Value;
                var hasPart = groups["Part"].Success;
                return FormatValue(value, hasPart);

            }
        }

        return DefaultChapter;
    }

    private string RemoveEditionTagHolders(string title)
    {
        title = CleanupRegex.Replace(title, m =>
        {
            var glued = GluedParenRegex.Match(title, m.Index);
            return glued.Success && glued.Index == m.Index ? m.Value : string.Empty;
        });

        title = MangaEditionRegex.Replace(title, string.Empty);

        return title;
    }


    /// <summary>
    /// Translates _ -> spaces, trims front and back of string, removes release groups
    /// <example>
    /// Hippos_the_Great [Digital], -> Hippos the Great
    /// </example>
    /// </summary>
    /// <param name="title"></param>
    /// <param name="isComic"></param>
    /// <returns></returns>
    private string CleanTitle(string title, bool isComic = false)
    {

        title = ReplaceUnderscores(title);

        title = RemoveEditionTagHolders(title);

        title = title.Trim(SpacesAndSeparators);

        title = EmptySpaceRegex.Replace(title, " ");

        return title;
    }

    private bool IsArchive(string filePath)
    {
        return ArchiveFileRegex.IsMatch(Path.GetExtension(filePath));
    }

    public bool IsImage(string filePath)
    {
        return !filePath.StartsWith('.') && ImageRegex.IsMatch(Path.GetExtension(filePath));
    }

    public bool IsSupportedFile(string filePath)
    {
        return SupportedExtensionsRegex().IsMatch(filePath);
    }

    public bool IsXml(string filePath)
    {
        return XmlRegex.IsMatch(Path.GetExtension(filePath));
    }


    public float MinNumberFromRange(string range)
    {
        try
        {
            // Check if the range string is not null or empty
            if (string.IsNullOrEmpty(range) || !Regex.IsMatch(range, @"^[\d\-.]+$", MatchOptions, RegexTimeout))
            {
                return 0.0f;
            }

            // Check if there is a range or not
            if (NumberRangeRegex().IsMatch(range))
            {

                var tokens = range.Replace("_", string.Empty).Split("-", StringSplitOptions.RemoveEmptyEntries);
                return tokens.Min(t => t.AsFloat());
            }

            return range.AsFloat();
        }
        catch (Exception)
        {
            return 0.0f;
        }
    }


    public float MaxNumberFromRange(string range)
    {
        try
        {
            // Check if the range string is not null or empty
            if (string.IsNullOrEmpty(range) || !Regex.IsMatch(range, @"^[\d\-.]+$", MatchOptions, RegexTimeout))
            {
                return 0.0f;
            }

            // Check if there is a range or not
            if (NumberRangeRegex().IsMatch(range))
            {

                var tokens = range.Replace("_", string.Empty).Split("-", StringSplitOptions.RemoveEmptyEntries);
                return tokens.Max(t => t.AsFloat());
            }

            return range.AsFloat();
        }
        catch (Exception)
        {
            return 0.0f;
        }
    }

    public ParseResult FullParse(string input, ContentFormat type)
    {
        var fullSeriesName = ParseSeries(input, type);
        // Remove series name before parsing volume & chapter for safety
        // e.g. The Long Summer of August _31st_
        var inputWithoutSeries = string.IsNullOrEmpty(fullSeriesName)
            ? input : input.Replace(fullSeriesName, string.Empty);

        var series = ParseSeriesCollection(fullSeriesName);
        var volume = ParseVolume(inputWithoutSeries, type);
        var chapter = ParseChapter(inputWithoutSeries, type);

        return new ParseResult(
            input,
            series,
            new NumberRange(volume, MinNumberFromRange(volume), MaxNumberFromRange(volume)),
            new NumberRange(chapter, MinNumberFromRange(chapter), MaxNumberFromRange(chapter))
            );
    }

    /// <summary>
    /// Responsible for preparing special title for rendering to the UI. Replaces _ with ' ' and strips out SP\d+
    /// </summary>
    /// <param name="name"></param>
    /// <returns>Always returns a non-null string</returns>
    public string CleanSpecialTitle(string? name)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;
        var cleaned = SpecialTokenRegex.Replace(name.Replace('_', ' '), string.Empty).Trim();

        return string.IsNullOrEmpty(cleaned) ? name : cleaned;
    }


    /// <summary>
    /// Tests whether the file is a cover image such that: contains "cover", is named "folder", and is an image
    /// </summary>
    /// <remarks>If the path has "backcover" in it, it will be ignored</remarks>
    /// <param name="filename">Filename with extension</param>
    /// <returns></returns>
    public bool IsCoverImage(string filename)
    {
        return IsImage(filename) && CoverImageRegex.IsMatch(filename);
    }

    /// <summary>
    /// Validates that a Path doesn't start with certain blacklisted folders, like __MACOSX, @Recently-Snapshot, etc. and that if a full path, the filename
    /// doesn't start with ._, which is a metadata file on MACOSX.
    /// </summary>
    /// <param name="path"></param>
    /// <returns></returns>
    public bool HasBlacklistedFolderInPath(string path)
    {
        return path.Contains("__MACOSX") || path.StartsWith("@Recently-Snapshot") || path.StartsWith("@recycle")
               || path.StartsWith("._") || Path.GetFileName(path).StartsWith("._") || path.Contains(".qpkg")
               || path.StartsWith("#recycle")
               || path.Contains(".yacreaderlibrary")
               || path.Contains(".caltrash");
    }


    private bool IsEpub(string filePath)
    {
        return Path.GetExtension(filePath).Equals(".epub", StringComparison.InvariantCultureIgnoreCase);
    }

    private string ReplaceUnderscores(string name)
    {
        return string.IsNullOrEmpty(name) ? string.Empty : name.Replace('_', ' ');
    }

    /// <summary>
    /// Checks for a duplicate volume marker and removes it
    /// </summary>
    /// <param name="filename"></param>
    /// <returns></returns>
    private string RemoveDuplicateVolumeIfExists(string filename)
    {
        // First check if this contains a volume range pattern - if so, don't process as duplicate (v1-v2, edge case)
        if (VolumeRangeRegex.IsMatch(filename))
            return filename;

        var duplicateMatch = DuplicateVolumeRegex.Match(filename);
        if (!duplicateMatch.Success) return filename;

        // Find the start position of the first volume marker
        var firstVolumeStart = duplicateMatch.Groups[1].Index;

        // Find the volume number after the first marker
        var volumeNumberMatch = VolumeNumberRegex.Match(filename, firstVolumeStart);
        if (!volumeNumberMatch.Success) return filename;

        var volumeNumberEnd = volumeNumberMatch.Index + volumeNumberMatch.Length;

        // Find the second volume marker after the first volume number
        var secondVolumeMatch = VolumeNumberRegex.Match(filename, volumeNumberEnd);
        if (secondVolumeMatch.Success)
        {
            // Truncate the filename at the second volume marker
            return filename.Substring(0, secondVolumeMatch.Index).TrimEnd(' ', '-', '_');
        }

        return filename;
    }

    /// <summary>
    /// Removes duplicate chapter markers from filename, keeping only the first occurrence
    /// </summary>
    /// <param name="filename">Original filename</param>
    /// <returns>Processed filename with duplicate chapter markers removed</returns>
    private string RemoveDuplicateChapterIfExists(string filename)
    {
        // First check if this contains a chapter range pattern - if so, don't process as duplicate (c1-c2, edge case)
        if (ChapterRangeRegex.IsMatch(filename))
            return filename;

        var duplicateMatch = DuplicateChapterRegex.Match(filename);
        if (!duplicateMatch.Success) return filename;

        // Find the start position of the first chapter marker
        var firstChapterStart = duplicateMatch.Groups[1].Index;

        // Find the chapter number after the first marker
        var chapterNumberMatch = ChapterNumberRegex.Match(filename, firstChapterStart);
        if (!chapterNumberMatch.Success) return filename;

        var chapterNumberEnd = chapterNumberMatch.Index + chapterNumberMatch.Length;

        // Find the second chapter marker after the first chapter number
        var secondChapterMatch = ChapterNumberRegex.Match(filename, chapterNumberEnd);
        if (secondChapterMatch.Success)
        {
            // Truncate the filename at the second chapter marker
            return filename.Substring(0, secondChapterMatch.Index).TrimEnd(' ', '-', '_');
        }

        return filename;
    }

    /// <summary>
    /// Checks if code is an Amazon ASIN
    /// </summary>
    /// <param name="asin"></param>
    /// <returns></returns>
    public bool IsLikelyValidAsin(string? asin)
    {
        if (string.IsNullOrEmpty(asin)) return false;
        return AsinRegex.Match(asin).Success;
    }

    public T? FindMatch<T>(IList<T> items, IHasPositionMarkers item, bool allowPartialVolumeMatch = true) where T : IHasPositionMarkers
    {
        // If both markers are missing, no match can be made
        if (EmptyOrDefault(item.VolumeMarker) && EmptyOrDefault(item.ChapterMarker))
        {
            return default;
        }

        // Matching Volume-only chapters
        if (EmptyOrDefault(item.ChapterMarker))
        {
            var volumeMatches = items.Where(c => c.VolumeMarker == item.VolumeMarker).ToList();

            if (volumeMatches.Count == 1)
                return volumeMatches[0];

            return volumeMatches.FirstOrDefault(c => EmptyOrDefault(c.ChapterMarker));
        }

        // Matching Chapter-only chapters
        if (EmptyOrDefault(item.VolumeMarker))
        {
            var chapterOnly = items.FirstOrDefault(c => EmptyOrDefault(c.VolumeMarker) && c.ChapterMarker == item.ChapterMarker);
            if (chapterOnly != null)
            {
                return chapterOnly;
            }

            var chapterRangeMatch = FindInRange(items, item);
            if (chapterRangeMatch != null)
            {
                return chapterRangeMatch;
            }

            if (!allowPartialVolumeMatch)
            {
                return default;
            }

            // The other side carries a volume marker the chapter doesn't (volume removed or never set)
            var chapterMatches = items
                .Where(c => !EmptyOrDefault(c.VolumeMarker) && c.ChapterMarker == item.ChapterMarker)
                .ToList();
            return chapterMatches.Count == 1 ? chapterMatches[0] : default;
        }

        // Exact Match (both Volume and Chapter set)
        var exactMatch = items.FirstOrDefault(c => c.ChapterMarker == item.ChapterMarker && c.VolumeMarker == item.VolumeMarker);
        if (exactMatch != null)
            return exactMatch;

        var rangeMatch = FindInRange(items, item);
        if (rangeMatch != null)
        {
            return rangeMatch;
        }

        if (!allowPartialVolumeMatch)
        {
            return default;
        }

        // The chapter has no volume marker while the other side does (volume removed or never set)
        var looseLeafMatches = items
            .Where(c => EmptyOrDefault(c.VolumeMarker) && c.ChapterMarker == item.ChapterMarker)
            .ToList();
        if (looseLeafMatches.Count == 1)
        {
            return looseLeafMatches[0];
        }

        // Fallback: single partial match on volume. A range file only covers its own range
        var partialMatches = items
            .Where(c => c.VolumeMarker == item.VolumeMarker && !IsRangeMarker(c.ChapterMarker))
            .ToList();
        return partialMatches.Count == 1 ? partialMatches[0] : default;

        bool EmptyOrDefault(string s) =>string.IsNullOrEmpty(s) || IsLooseLeafVolume(s) || IsDefaultChapter(s);
    }

    private T? FindInRange<T>(IList<T> items, IHasPositionMarkers item) where T : IHasPositionMarkers
    {
        if (!float.TryParse(item.ChapterMarker, NumberStyles.Float, CultureInfo.InvariantCulture, out var chapter))
        {
            return default;
        }

        var matches = items
            .Where(c => IsRangeMarker(c.ChapterMarker) && ChapterInRange(c.ChapterMarker, chapter))
            .ToList();

        var sameVolume = matches.Where(c => c.VolumeMarker == item.VolumeMarker).ToList();
        if (sameVolume.Count == 1)
        {
            return sameVolume[0];
        }

        if (matches.Count == 1 && (string.IsNullOrEmpty(item.VolumeMarker) || string.IsNullOrEmpty(matches[0].VolumeMarker)))
        {
            return matches[0];
        }

        return default;

        bool ChapterInRange(string marker, float number)
        {
            return number >= MinNumberFromRange(marker) && number <= MaxNumberFromRange(marker);
        }
    }

    private static bool IsRangeMarker(string marker)
    {
        if (!marker.Contains('-')) return false;
        if (float.TryParse(marker, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) return false;

        var tokens = marker.Split('-', StringSplitOptions.RemoveEmptyEntries);
        return tokens.Length == 2 &&
               float.TryParse(tokens[0], NumberStyles.Float, CultureInfo.InvariantCulture, out _) &&
               float.TryParse(tokens[1], NumberStyles.Float, CultureInfo.InvariantCulture, out _);
    }

    public IEnumerable<T> Sort<T>(IEnumerable<T> items) where T : IHasPositionMarkers
    {
        var groups = items
            .GroupBy(c => c.VolumeMarker)
            .OrderBy(g => GetSortKey(g.Key));

        foreach (var group in groups)
        {
            foreach (var item in group.OrderBy(c => GetSortKey(c.ChapterMarker)))
            {
                yield return item;
            }
        }

        yield break;

        float GetSortKey(string f) => float.TryParse(f, out var result) ? result : float.MaxValue;
    }


    [GeneratedRegex(SupportedExtensions)]
    private static partial Regex SupportedExtensionsRegex();
    [GeneratedRegex(@"\d-{1}\d")]
    private static partial Regex NumberRangeRegex();

    public bool IsDefaultChapter(string? chapterNumber)
    {
        // Note: If chapterNumber is using minNumber, it will have a .0 at the end.
        return !string.IsNullOrEmpty(chapterNumber) && (chapterNumber.Equals(DefaultChapter) || chapterNumber.Equals(DefaultChapter + ".0"));
    }

    public string EmptyIfDefaultChapter(string? val)
    {
        return string.IsNullOrEmpty(val) || IsDefaultChapter(val) ? string.Empty : val;
    }

    public bool IsLooseLeafVolume(string? volumeNumber)
    {
        return !string.IsNullOrEmpty(volumeNumber) && (volumeNumber.Equals(LooseLeafVolume) || volumeNumber.Equals(LooseLeafVolume + ".0"));
    }

    public string EmptyIfLooseLeafVolume(string? volumeNumber)
    {
        return string.IsNullOrEmpty(volumeNumber) || IsLooseLeafVolume(volumeNumber) ? string.Empty : volumeNumber;
    }
}
