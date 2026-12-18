# Vendored Kavita parser

`Parser.cs` is Kavita's `Kavita.Services/Scanner/Parser.cs`, copied without changes. `UPSTREAM` is the last used commit.

To update it, run `scripts/sync-kavita-parser.sh [path to Kavita checkout]`. 

- **Don't edit `Parser.cs`.** 
- **Build errors after a sync** mean upstream started using another Kavita type or extension. Add it to
  `KavitaStandIns.cs`, mirroring Kavita's definition.
