# Norrsken

Ett ramverk för sidor i React, SolidJS eller C# på ASP.NET Core. C# äger routing och data, och komponenterna äger allt som
syns. En endpoint returnerar en viewmodel, och Norrsken gör den till en sida som renderas på servern och sedan tas över
i webbläsaren.

Norrsken är ett arbetsnamn, och inget är publicerat på NuGet eller npm.

```csharp
[Page("Orders/Index")]
public record OrdersIndex(IReadOnlyList<OrderRow> Orders);

app.MapPage("/orders", (OrderStore store) => new OrdersIndex(store.GetOrders()));
```

Typerna i `models.ts` skapas från viewmodellerna när appen körs.

```tsx
// Pages/Orders/Index.tsx
import type { OrdersIndex } from '../models.ts'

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

För sidor i C# räcker .NET 10 SDK:

```sh
dotnet run --project samples/Orders.Glimt
```

För React och SolidJS behöver du även Node 22.18 eller senare. Node används bara för att bygga, inte i drift.

```sh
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

### Medan du utvecklar

Sidan ändras i webbläsaren när du sparar.

- **C#:** kör `dotnet watch --project samples/Orders.Glimt`. Sidan laddas om, så det som är ifyllt försvinner.
- **React och SolidJS:** kör `npm run dev -w samples/Orders` i en terminal och `dotnet watch --project samples/Orders` i en
  annan. Öppna adressen till .NET-appen, inte den till Vite. React behåller det som är ifyllt.

Utan `npm run dev` används det senaste bygget.

## Tester

```sh
npm run typecheck
dotnet test
```

Testerna använder exempelapparnas klientbyggen, så kör `npm run build` först. Webbläsartesterna laddar ner Chromium första
gången. Sätt `CHROMIUM_PATH` om du vill använda en webbläsare som redan är installerad.

## Så hänger det ihop

- `src/Norrsken.AspNetCore` innehåller `AddNorrsken`, `UseNorrsken` och `MapPage`. Det har inga beroenden utanför .NET.
- `src/Norrsken.V8` renderar React och SolidJS på servern i en pool av V8-instanser. Lägg till det med `AddNorrskenV8()`.
  Glimt behöver det inte.
- `src/react` och `src/solid` är npm-paketen `@norrsken/react` och `@norrsken/solid`. En app väljer ett av dem,
  eller Glimt.
- `src/Norrsken.Glimt` och `src/Norrsken.Glimt.Generator` är tillsammans Glimt. Koden för webbläsaren ligger i mappen `client`.
- `src/core` är det som npm-paketen har gemensamt: Vite-tillägget och det lilla som V8 saknar.

### React och SolidJS

Vite bygger sidorna två gånger: uppdelade i filer för webbläsaren (`dist/client`) och som en enda fil för servern
(`dist/server.js`).

Med `npm run dev` byggs inget. Då ber .NET Vite att rendera varje sida, och hittar Vite genom filen `dist/dev-server`.
Det gäller bara i miljön Development.

Där skrivs även `Pages/models.ts`, när appen startar och när `dotnet watch` ändrar den. Typerna följer appens egna
JSON-inställningar, så en enum blir till exempel `'new' | 'shipped'`. Checka in filen, så går det att bygga utan att först
starta appen. Det som bara en egen `JsonConverter` vet blir `unknown`.

### Glimt

Glimt behöver varken Node eller npm, och lägger inte till några NuGet-paket i appen. Allt sker i `dotnet build`, i en
generator:

1. `JsxLowering.cs` gör om JSX i `.csjsx`-filerna till vanlig C#. Den kör servern som den är.
2. `Translator.cs` översätter sidans `Page`-metod, och det som den använder i projektet, till JavaScript. Den går efter vad
   C#-kompilatorn har förstått av koden, så typer och överlagringar blir rätt.
3. JavaScript och CSS blir strängar i appen, som `UseNorrsken` skickar till webbläsaren.

I webbläsaren finns två små bibliotek i mappen `client`: `glimt.js` uppdaterar sidan, och `dotnet.js` gör det som .NET gör
med till exempel `decimal`, datum och LINQ. `glimt.js` tar över den HTML som `Server.cs` skriver, så de två måste ändras
tillsammans.

En sida är en klass med samma namn som filen och en metod som heter `Page`. Viewmodellen behöver inga attribut utöver
`[Page]`. Bara de egenskaper som sidan läser skickas till webbläsaren.

Det här fungerar i en sida:

- `int`, `long`, `double`, `decimal`, datum, enum, text, tupler, listor, `Dictionary` och `HashSet`
- det mesta av LINQ, strängar och `Math`, mönstermatchning, lambdor och lokala funktioner
- egna klasser och records som inte ärver från någon annan
- `ToString` och interpolering med format som `N2`, `C`, `P1` och `d MMMM yyyy`

Text blir likadan i webbläsaren som på servern, med serverns `CurrentCulture`. Välj språk med `UseRequestLocalization`.

Annat stoppar bygget med ett fel på raden där det står, till exempel `HttpClient`, `DateTime.Now`, `Regex`, `async` och arv.
Hämta data i endpointen. Behöver du något som bara finns i JavaScript märker du en statisk metod med
`[JavaScript("navigator.language")]`. Servern kör då metodens C#, som ska ge samma svar.

Klick som görs innan sidan är redo sparas av ett litet skript i sidans `<head>` och körs sedan. Om en Content Security
Policy stoppar skript i sidan går de klicken förlorade, men sidan fungerar.

Komponenter från npm fungerar inte i Glimt. Använd React eller SolidJS för sidor som behöver dem. Editorer förstår ännu inte
`.csjsx`.

Klasser som bara gäller ibland skriver du som `class:active={villkor}`.

## Bra att veta

- I SolidJS sätter du sidans titel med `<Title>` från `@solidjs/meta`, och i Glimt med `<Title>`. I React räcker `<title>`.
- `@norrsken/solid` använder SolidJS 1.9. Vite-tillägget för SolidJS 2 är fortfarande en förhandsversion.
- `RenderTimeout` stoppar en sida som fastnar i V8, men inte en Glimt-sida.
- V8 är inte Node. `fetch`, timers, `URL` och filsystem saknas när en sida renderas på servern. Hämta data i C#.
  Med `npm run dev` renderas sidan i Node, där de finns, så prova även bygget innan du är klar.
- Variabler utanför komponenterna lever kvar mellan förfrågningar och delas av alla besökare. Lägg aldrig användardata där.
- I React och SolidJS skickas hela viewmodellen till webbläsaren, även fält som sidan inte visar.
- I React och SolidJS blir `decimal` och `long` till `number`, som kan tappa precision.
