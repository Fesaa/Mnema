# Contributing

Pull requests are welcome. See [CONTRIBUTING.md](https://github.com/Fesaa/Mnema/blob/main/CONTRIBUTING.md) for the tools you need, and how to run Mnema locally.

## Adding a provider

The examples below add a provider called `MySite`. Use the exact same name everywhere, translations are looked up by it.

### Backend

1. Add `MySite` to the `Provider` enum in `Mnema.Models/Enums/Provider.cs`. Use the next free number, and never change or reuse an existing one as they're saved in the database.
2. Create `Mnema.Providers/Repositories/MySite/MySiteRepository.cs`, and implement `IRepository`. If the website has a JSON api, you can extend `AbstractRepository` for some QOL methods.

   | Method | Returns |
   |--------|---------|
   | `Search` | Results for the search page |
   | `Modifiers` | Extra filters for the search form |
   | `DownloadMetadata` | Options a user can set per download |
   | `SeriesInfo` | The series, with all chapters that can be downloaded |
   | `ChapterUrls` | The image urls of one chapter, in reading order. Called right before the chapter is downloaded |
   | `GetRecentlyUpdated` | New releases, used to start downloads for monitored series |

3. Register it in `Mnema.Providers/Extensions/ServiceProviderExtensions.cs`:

```c#
#region MySite

services.AddKeyedSingleton<IContentManager, PublicationManager>(Provider.MySite);
services.AddRepository<MySiteRepository>(Provider.MySite);
services.AddKeyedScoped<IIoHandler, ImageIoWorker>(Provider.MySite);
services.AddHttpClient(nameof(Provider.MySite), ConfigureDefaultClient("https://mysite.com"));

#endregion
```

<warning>
    The HttpClient must be named <code>nameof(Provider.MySite)</code>, images are downloaded with it as well. Add your authentication and headers to this client.
</warning>

A release from `GetRecentlyUpdated` must have these set:

- `ReleaseId`: The id of the chapter. Releases with an id that has been processed before are skipped
- `ContentId`: The id of the series, must be equal to the external id of the monitored series

If the website has no page for recent updates, load the latest chapter for each monitored series. See `WebtoonRepository` for an example.

A chapter from `SeriesInfo` has two fields for an image:

- `CoverUrl`: Added to the download as cover page
- `ThumbnailUrl`: Only shown in the UI, when there is no cover. Use this if the website only has small images

### Frontend

All paths are relative to `Mnema.Frontend/Web`.

1. Add `MySite` to the `Provider` enum in `src/app/_models/downloads/page.ts`, with the same name and number as the backend.
2. Add it to `InUseProviders` in the same file. Otherwise, it can't be selected for pages and manual downloads.
3. Add its display name under `pipes.provider-name-pipe` in `public/assets/i18n/en.json`, with `MySite` as key.

### Optional

- Link to the website from the page of a monitored series, by adding the url of a series to `src/app/_pipes/subscription-external-url.pipe.ts` in the frontend.
- Support **Add from URL** by matching the website in `ParseTarget` in `Mnema.Services/UrlParserService.cs`.
- Support buying chapters, see [](#chapters-that-have-to-be-bought).
- Add a section to [](Providers.md) if there is anything users should know.

You do not need a migration. The settings for a new provider are created on startup, and it can be used for monitored series right away.

### Chapters that have to be bought

Leave chapters the user can't read yet out of `SeriesInfo`, otherwise Mnema tries to download them. The exception is when `RequestConstants.IncludeLockedChapters`
is set on the request, which is only done to refresh a monitored series. Include them with `IsLocked` and `Price` set, and they're listed as `Locked`.

Implement `IChapterStore` on your repository to let users buy them from the monitored series. `BuyChapter` gets the price the user agreed to, never spend more than that.
Save a `ChapterPurchase` before you buy anything, and update its state afterwards. See `TappyToonRepository` and `TappyToonPurchaser` for an example.

## Adding provider settings

Every provider has the **Disable** and **Block Automatic Downloads** settings. Follow these steps if yours needs more, like a login.

### 1. Define the settings

Implement `IConfigurationProvider`, on your repository or in its own class. Each setting has a key, and a field in the form:

```c#
public class MySiteConfigurationProvider : IConfigurationProvider
{
    internal static readonly IMetadataKey<string> ApiKey = MetadataKeys.String("apiKey");

    public Task<List<FormFieldDefinition>> GetFormControls(CancellationToken cancellationToken)
    {
        return Task.FromResult<List<FormFieldDefinition>>([
            new TextFieldDefinition
            {
                Key = ApiKey.Key,
                Validators = FormValidatorsBuilder.Required,
            }
        ]);
    }

    public Task ReloadConfiguration(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
```

The other field types, such as `SwitchFieldDefinition` and `DropDownFieldDefinition`, are in `Mnema.Models/DTOs/UI`.

`ReloadConfiguration` is called each time the settings are saved. Use it to clear anything you've cached based on them, like a token.

<note>
    <code>ValidateConfiguration</code> is not called for provider settings. Use validators on the fields instead.
</note>

### 2. Register it

Add it to the region of your provider in `ServiceProviderExtensions`:

```c#
services.AddKeyedScoped<IConfigurationProvider, MySiteConfigurationProvider>(Provider.MySite);
```

The form in the UI is generated from this, you do not have to change any components.

### 3. Add the translations

Add a title and tooltip for each key under the name of your provider, in `settings.provider-settings-form` in `en.json`. The options of a dropdown go in an object with the key of the field.

```json
"MySite": {
  "apiKey-title": "Api key",
  "apiKey-tooltip": "You can find this in your account on mysite.com"
}
```

### 4. Use the settings

Load them with the `IUnitOfWork`:

```c#
var settings = await unitOfWork.ProviderSettingsRepository
    .GetSettingsForProvider(Provider.MySite, cancellationToken);

var apiKey = settings.GetKey(MySiteConfigurationProvider.ApiKey);
```

To send a login with every request, add a `DelegatingHandler` to the HttpClient. `MadokamiBasicAuthHandler` is a simple example with a username and password. `TappyToonAuthHandler` and `TappyToonSession` show how to work with a session that has to be renewed.

You can save values that aren't in the form in the same settings, like a renewed token. They're kept when a user saves the form.
