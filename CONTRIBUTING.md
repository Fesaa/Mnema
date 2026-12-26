# Contributing

Want to add a provider, or settings for one? See the [contribution page](Mnema.Frontend/Docs/Writerside/topics/Contributing.md).

# Setting up development

## Tools required

- Rider (or an other .NET editor)
- WebStorm (or an other js/ts editor)
- dotnet 11

## Setup

### Server

By default the sqlite server will be used. Update the Development config file to use postgres & redis. You'll need to generate migrations for both, if you cannot I will do it for you.

```Bash
cp Mnema.Server/config/appsettings.Development.json.tmp Mnema.Server/config/appsettings.Development.json

dotnet tool restore
```

Run `Mnema.Server (http)` in Rider to start

### Updating generated code

**Kavita** (NSwag): Generated at build time from the OpenAPI document of a pinned Kavita commit. Neither the document nor the client is committed

- Update `KavitaRef` in `Mnema.Integrations/Mnema.Integrations.csproj` to a newer commit of [Kareadita/Kavita](https://github.com/Kareadita/Kavita) and rebuild.
- Generator settings are in `Mnema.Integrations/Kavita/nswag.json`.
- If the Kavita types are missing or the client looks stale, delete `Mnema.Integrations/obj/Kavita` and rebuild.

**Hardcover** (StrawberryShake): generated from the committed `schema.graphql` and the queries in `Mnema.Metadata/Hardcover/Queries`.

```bash
# New query/mutation using fields already in the schema:
# add a .graphql file to the queries directory and rebuild.

# Only if Hardcover's schema changed and you need the new fields:
cd Mnema.Metadata
dotnet graphql update
```

### Web UI

```bash
cd Mnema.Frontend/Web
npm ci
npm run start-proxy
```
