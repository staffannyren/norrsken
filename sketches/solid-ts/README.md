# C# till TypeScript, med SolidJS i botten

Samma komponentfil som i [WebAssembly-skissen](../solid), [`App.csjsx`](../solid/Demo/App.csjsx), men här översätts den
till TSX och körs av SolidJS. Ingen .NET-kod laddas ner till webbläsaren.

```text
App.csjsx ──► C# ──► App.tsx ──► JavaScript
   vår generator  Metano   Vite och Solid
```

- `Solid.cs` beskriver SolidJS för C#. `web/src/solid.ts` är koden bakom.
- [Metano](https://github.com/danfma/metano) översätter C# till TypeScript.
- `web/src/gen` skapas vid bygget och ligger inte i repot. Titta på `gen/demo/app.tsx` för att se resultatet.

## Prova

Du behöver .NET 10 SDK och Node 22.18 eller senare.

```sh
dotnet tool restore
cd web
npm install
npm run dev
```

När du har ändrat i `App.csjsx` kör du `npm run generate`, så laddar Vite om sidan.

## Saknas

- Redigeringsstöd för `.csjsx`.
- Source maps tillbaka till C#. I webbläsaren felsöker du TSX.
- Serverrendering och hydrering.
- Solid 2. Skissen använder 1.9, eftersom Vite-tillägget för 2 fortfarande är en förhandsversion.
