# Norrsken

Ett ramverk för sidor i React eller SolidJS på ASP.NET Core. C# äger routing och data, och komponenterna äger allt som
syns. En endpoint returnerar en viewmodel, och Norrsken gör den till en sida som renderas på servern och tas över av
React eller Solid i webbläsaren.

Norrsken är ett arbetsnamn, och inget är publicerat på NuGet eller npm.

```csharp
[Page("Orders/Index")]
public record OrdersIndex(IReadOnlyList<OrderRow> Orders);

app.MapPage("/orders", (OrderStore store) => new OrdersIndex(store.GetOrders()));
```

```tsx
// Pages/Orders/Index.tsx
export default function Index({ orders }: OrdersIndex) {
  const [filter, setFilter] = useState('')
  …
}
```

## Kom igång

Du behöver .NET 10 SDK och Node 22.18 eller senare. Node används bara för att bygga, inte i drift.

```sh
npm install
npm run build
dotnet run --project samples/Orders
```

Öppna http://localhost:5080/orders. Samma app med sidor i SolidJS startar du med
`dotnet run --project samples/Orders.Solid`, och den finns på http://localhost:5081/orders.

När du har ändrat i en TSX-fil kör du `npm run build` igen och startar om appen.

## Tester

```sh
npm run typecheck
dotnet test
```

Testerna använder exempelapparnas klientbyggen, så kör `npm run build` först. Webbläsartesterna laddar ner Chromium första
gången. Sätt `CHROMIUM_PATH` om du vill använda en webbläsare som redan är installerad.

## Så hänger det ihop

- `src/Norrsken.AspNetCore` innehåller `AddNorrsken`, `UseNorrsken`, `MapPage` och poolen av V8-instanser som renderar.
- `src/react` och `src/solid` är npm-paketen `@norrsken/react` och `@norrsken/solid`. En app väljer ett av dem.
- `src/core` är det som de två har gemensamt: Vite-bygget och det lilla som V8 saknar.
- `samples/Orders` och `samples/Orders.Solid` är samma app med samma C#, men med sidor i React respektive SolidJS.

Vite bygger sidorna två gånger: uppdelade i filer för webbläsaren (`dist/client`) och som en enda fil för servern
(`dist/server.js`).

## Bra att veta

- I SolidJS sätter du sidans titel med `<Title>` från `@solidjs/meta`. I React räcker `<title>`.
- `@norrsken/solid` använder SolidJS 1.9. Vite-tillägget för SolidJS 2 är fortfarande en förhandsversion.
- V8 är inte Node. `fetch`, timers, `URL` och filsystem saknas när en sida renderas på servern. Hämta data i C#.
- Variabler utanför komponenterna lever kvar mellan förfrågningar och delas av alla besökare. Lägg aldrig användardata där.
- Viewmodeller skickas till webbläsaren i sin helhet, även fält som sidan inte visar.
- `decimal` och `long` blir `number` i JavaScript och kan tappa precision.
