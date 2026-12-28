# Metadata Providers

Mnema knows of two different kind of providers: Metadata Providers (Hardcover & Mangabaka) and Content Providers (Mangadex, Nyaa, Webtoons, ...). Both groups have some options you can configure alongside a group of default options.

![metadata_providers.png](metadata_providers.png)

You can configure which metadata to pull from each metadata provider, as well their priority. When downloading metadata is merged in your configured order. `Upstream` is metadata from the content provider.

## Hardcover

Hardcover lists every edition of a book, in many languages. The following extra options are available.

### Only use subtitle as chapter title

By default the book title is used as chapter title when no subtitle can be found (I.e. `SeriesName Vol. X`). Enable this to only ever use the subtitle.

### Edition languages

Books without an edition in one of the configured languages are not added. Languages are checked by name (`English`) or by [ISO 639-1](https://en.wikipedia.org/wiki/List_of_ISO_639-1_codes) code (`en`), in order of preference.

Defaults to `English`. Leave it empty to use editions in any language.

> The content format (Manga, Light novel, ...) is always taken from Mangabaka when it's linked, as Hardcover often reports manga as regular books.

## Mangabaka

Mangabaka has a ton of Metadata, not all of it may interest you. Tags & Genres can be configured in [](Preferences.md), the following extra options are available.

![mangabaka_metadata_settings.png](mangabaka_metadata_settings.png)

### Database

Mnema searches a local copy of the MangaBaka database. It is downloaded on first start, and checked for a newer version every week.

### Collection medium

Mangabaka groups its volume and chapter records into collections (Paperback, hardcover, digital). You can pick a preference.

No collection is picked for series that allow chapter downloads. You can choose a specific collection, or none at all, from the menu on the series' page.

### Series Name and Localized Series Name

For both (ComicInfo) fields you can supply a comma separated list of languages to use for them, the native language of the series can be supplied via the [formatting system](Naming.md). They're processed in order.

The following input would English, French, Romanised Native title, then the Native Title.
```
en, fr, {Native}-latn, {Native}
```

### Filter Weblinks

A lot of links are provided, to keep your web links clean you can filter out those you want by supplying a list of filter rules. 

Each rule is set to `Include` or `Exclude`. A link is included if it matches no rules or at least one `Include` rule. (I.e. `Include` is stronger than `Exclude`).

You can filter on the following attributes

| Type     | Input                                       |
|----------|---------------------------------------------|
| Hostname | hostname to filter, ignored www. subdomain. |
| Language | language of the title (Supports Native)     |
