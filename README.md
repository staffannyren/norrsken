# Norrsken

Ett React-ramverk för ASP.NET Core. C# äger routing och data, React äger allt som syns. En endpoint returnerar en
viewmodel, och Norrsken gör den till en sida som renderas på servern och tas över av React i webbläsaren.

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

Öppna http://localhost:5080/orders. När du har ändrat i en TSX-fil kör du `npm run build` igen och startar om appen.

## Tester

```sh
npm run typecheck
dotnet test
```

Testerna använder exempelappens klientbygge, så kör `npm run build` först. Webbläsartesterna laddar ner Chromium första
gången. Sätt `CHROMIUM_PATH` om du vill använda en webbläsare som redan är installerad.

## Så hänger det ihop

- `src/Norrsken.AspNetCore` innehåller `AddNorrsken`, `UseNorrsken`, `MapPage` och poolen av V8-instanser som renderar.
- `src/client` är npm-paketet `@norrsken/react`, med ett Vite-tillägg och koden som startar React på båda sidor.
- `samples/Orders` är exempelappen.

Vite bygger sidorna två gånger: uppdelade i filer för webbläsaren (`dist/client`) och som en enda fil för servern
(`dist/server.js`).

## Bra att veta

- V8 är inte Node. `fetch`, timers, `URL` och filsystem saknas när en sida renderas på servern. Hämta data i C#.
- Variabler utanför komponenterna lever kvar mellan förfrågningar och delas av alla besökare. Lägg aldrig användardata där.
- Viewmodeller skickas till webbläsaren i sin helhet, även fält som sidan inte visar.
- `decimal` och `long` blir `number` i JavaScript och kan tappa precision.
