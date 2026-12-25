# Norrsken

Ett ramverk för sidor i React, SolidJS eller C# på ASP.NET Core. C# äger routing och data, och komponenterna äger allt som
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

Med Glimt skriver du även sidan i C#, med JSX:

```csharp
// Pages/Orders/Index.csjsx
public static class Index
{
    public static View Page(OrdersIndex model)
    {
        var filter = Signal("");
        return <main>
            <input value={filter} oninput={e => filter.Value = e.Value} />
            …
        </main>;
    }
}
```

## Kom igång

Du behöver .NET 10 SDK och Node 22.18 eller senare. Node används bara för att bygga, inte i drift.

```sh
dotnet tool restore
npm install
npm run build
dotnet run --project samples/Orders
```

Samma app finns med tre sorters sidor. Byt projekt i det sista kommandot för att starta en annan.

| Projekt | Sidorna skrivs i | Adress |
| --- | --- | --- |
| `samples/Orders` | React | http://localhost:5080/orders |
| `samples/Orders.Solid` | SolidJS | http://localhost:5081/orders |
| `samples/Orders.Glimt` | C# med JSX | http://localhost:5082/orders |

När du har ändrat i en sida kör du `npm run build` igen och startar om appen.

## Tester

```sh
npm run typecheck
dotnet test
```

Testerna använder exempelapparnas klientbyggen, så kör `npm run build` först. Webbläsartesterna laddar ner Chromium första
gången. Sätt `CHROMIUM_PATH` om du vill använda en webbläsare som redan är installerad.

## Så hänger det ihop

- `src/Norrsken.AspNetCore` innehåller `AddNorrsken`, `UseNorrsken`, `MapPage` och poolen av V8-instanser som renderar.
- `src/react` och `src/solid` är npm-paketen `@norrsken/react` och `@norrsken/solid`. En app väljer ett av dem,
  eller Glimt.
- `src/Norrsken.Glimt`, `src/Norrsken.Glimt.Generator` och `src/glimt` är tillsammans Glimt.
- `src/core` är det som npm-paketen har gemensamt: Vite-bygget och det lilla som V8 saknar.

Vite bygger sidorna två gånger: uppdelade i filer för webbläsaren (`dist/client`) och som en enda fil för servern
(`dist/server.js`).

### Glimt

1. Generatorn tar hand om JSX i `.csjsx`-filerna, så att resten är vanlig C#. Fel i C# visas på rätt rad i filen.
2. [Metano](https://github.com/danfma/metano) översätter C# till TypeScript i `obj/glimt`.
3. Vite bygger resultatet som vanliga Solid-sidor för webbläsaren.

En sida är en klass med samma namn som filen och en metod som heter `Page`. Typer som används på båda sidor märks med
`[Transpile]`, och viewmodellen läggs till i en `JsonSerializerContext`. Då är den samma typ i webbläsaren som på servern,
med exakta `decimal` och riktiga datum.

Bara en del av .NET går att översätta. `ToString("N2")`, `Regex` och `DateTime.Now` stoppar bygget, men `HttpClient` släpps
igenom utan varning och fungerar inte. Det som saknas skriver du som JavaScript med `[Emit]`, se
`samples/Orders.Glimt/Pages/Format.cs`. Editorer förstår ännu inte `.csjsx`.

Servern kör sidorna som vanlig C# och skriver samma HTML som SolidJS skulle göra, så V8 behövs inte. Därför behöver en
metod med `[Emit]` även C#-kod som ger exakt samma text.

.NET kan inte köra npm-komponenter. En sida som använder dem renderas i V8 om du skriver `[Page("Orders/Map", UseV8 = true)]`.
Exemplet i `tests/Glimt.App/Pages/Npm.csjsx` visar hur du når en npm-komponent från C#.

Klasser som bara gäller ibland skriver du som `class:active={villkor}`.

## Bra att veta

- I SolidJS sätter du sidans titel med `<Title>` från `@solidjs/meta`, och i Glimt med `<Title>`. I React räcker `<title>`.
- `@norrsken/solid` använder SolidJS 1.9. Vite-tillägget för SolidJS 2 är fortfarande en förhandsversion.
- `RenderTimeout` stoppar en sida som fastnar i V8, men inte en Glimt-sida som .NET renderar.
- V8 är inte Node. `fetch`, timers, `URL` och filsystem saknas när en sida renderas på servern. Hämta data i C#.
- Variabler utanför komponenterna lever kvar mellan förfrågningar och delas av alla besökare. Lägg aldrig användardata där.
- Viewmodeller skickas till webbläsaren i sin helhet, även fält som sidan inte visar.
- I React och SolidJS blir `decimal` och `long` till `number`, som kan tappa precision.
