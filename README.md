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

### I editorn

I mappen `src/csjsx` finns ett tillägg till VS Code för `.csjsx`-filer. Det ger färger, förslag, felmarkeringar medan du
skriver, hovringstext, *Go to Definition*, *Find All References* och *Rename Symbol*, i både C#-koden och markupen. De tre
sista fungerar åt båda hållen, så ett namn som du ändrar i en `.cs`-fil ändras även i `.csjsx`-filerna.

Du behöver .NET 10 SDK, och C#-tillägget från Microsoft i version 11.9 eller senare. Kör sedan i `src/csjsx`:

```sh
npx @vscode/vsce package --skip-license
code --install-extension csjsx-0.0.0.vsix
```

Statusraden visar varför om det bara blir färger: håll pekaren över `{}` bredvid *C# JSX*. Mer står i *Output* under *C# JSX*.

Snabbkorrigeringar, hjälp med parametrar i metodanrop och formatering finns inte än.

I Visual Studio blir det bara färger. Kopiera `csjsx.tmLanguage.json` till `%userprofile%\.vs\Extensions\csjsx\Syntaxes`.
Skapa mapparna om de saknas, och öppna filen på nytt.

## Headless komponenter

Biblioteket Headless har det svåra i vanliga komponenter: tangentbord, fokus och det som skärmläsare behöver. Du skriver
markupen och CSS:en själv. Det är samma bibliotek i React, SolidJS och C#, och i Glimt skriver servern HTML:en utan JavaScript.

Varje komponent är ett objekt med attribut och händelser för sina delar, som du sprider ut på egna element.

```tsx
// React
import { useMenu } from '@norrsken/headless/react'

const menu = useMenu()
<button {...menu.button}>Mer</button>
<div {...menu.list}>
  <button {...menu.item()} onClick={copy}>Kopiera</button>
  <button {...menu.item()} onClick={print}>Skriv ut</button>
</div>
```

```csharp
// Glimt
var menu = Headless.Menu();
<button {...menu.Button}>Mer</button>
<div {...menu.List}>
    <button {...menu.Item()} onclick={Copy}>Kopiera</button>
    <button {...menu.Item()} onclick={Print}>Skriv ut</button>
</div>
```

I SolidJS heter funktionen `createMenu` och finns i `@norrsken/headless/solid`. Resten är likadant.

| Komponent | Delar | För |
| --- | --- | --- |
| `Menu` | `button`, `list`, `item()` | en knapp med saker att göra |
| `Listbox` | `label`, `button`, `list`, `option(värde)` | att välja ett värde i en lista, som `<select>` |
| `Combobox` | `label`, `input`, `button`, `list`, `option(värde)` | att söka bland värden. Visa de som passar med `query` |
| `Dialog` | `openButton`, `element`, `title`, `description`, `closeButton` | en dialog, eller en fråga med `isAlert` |
| `Popover` | `button`, `panel` | något som öppnas bredvid en knapp |
| `Tooltip` | `trigger`, `tip` | en kort förklaring |
| `Tabs` | `list`, `tab(värde)`, `panel(värde)` | flikar |
| `Disclosure` | `button`, `panel` | att visa och dölja något i sidan |
| `Sorting` | `header(kolumn)`, `button(kolumn)` | rubriker som sorterar en tabell |
| `Editable` | `button`, `input` | en text som blir ett fält när man vill ändra den |

I C# börjar delarna med stor bokstav. Alla exempelappar visar komponenterna på `/components`, utom de två sista som finns i
orderlistan på `/orders`.

Komponenten håller själv reda på om den är öppen och vad som är valt. Vill du äga det skickar du med det:

| | Öppen | Valt värde |
| --- | --- | --- |
| React | `useDialog({ isOpen, onOpenChange })` | `useListbox({ value, onChange })` |
| SolidJS | `createDialog({ isOpen, onOpenChange })` | `createListbox({ value, onChange })` |
| Glimt | `Headless.Dialog(isOpen)`, en `Signal<bool>` | `Headless.Listbox(value)`, en `Signal<string?>` |

I SolidJS är `isOpen` och `value` funktioner, som `createSignal` ger. Med `open()`, `close()` och `isOpen` styr du komponenten
från annan kod.

CSS:en utgår från attributen, till exempel `[role='menuitem']:focus`, `[aria-selected='true']` och `[data-active]` för
alternativet som Enter väljer i en combobox. Det som öppnas placerar du bredvid sin knapp så här:

```css
[popover] {
  inset: auto;
  margin: 4px 0;
  position-area: bottom span-right;
  position-try-fallbacks: flip-block;
}
```

### Tabeller

En tabell skriver du som en vanlig `<table>`. `Sorting` håller reda på kolumn och riktning, och du sorterar listan.

```tsx
const sorting = useSorting({
  defaultValue: { column: 'placed', isDescending: false },
  onChange: ({ column, isDescending }) => setOrders(sort(orders, column, isDescending)),
})
<th {...sorting.header('placed')}><button {...sorting.button('placed')}>Lagd</button></th>
```

`Editable` visar en knapp med texten, eller ett fält medan den ändras. Enter sparar, och det gör man även genom att gå vidare
med Tab eller ett klick. Escape ångrar. Vad som händer med värdet bestämmer du i `onSave`. I exemplet ändras bara sidan, så
allt är som förut när den laddas om.

```tsx
const total = useEditable({ value: String(order.total), onSave: text => save({ ...order, total: Number(text) }) })
<td>
  {total.isEditing
    ? <input {...total.input} type="number" min="0" step="0.01" required aria-label="Summa" />
    : <button {...total.button}>{order.total} kr</button>}
</td>
```

```csharp
// Glimt
var sorting = Headless.Sorting("placed", onChange: (column, isDescending) =>
    orders.Value = Sort(orders.Value, column, isDescending));
var total = Headless.Editable(
    () => order.Total.Value.ToString(CultureInfo.InvariantCulture),
    text => order.Total.Value = decimal.Parse(text, CultureInfo.InvariantCulture));
```

- Fältets egna regler, som `required` och `min`, gäller. Det som inte är giltigt sparas inte, och fältet är kvar tills det är
  rättat eller ångrat.
- Ge fältet ett namn med `aria-label`, och skriv något på knappen även när värdet är tomt.
- Sortera i `onChange`, så ligger raderna still medan man ändrar i dem. Vill du att de flyttar sig direkt sorterar du i
  stället efter `column` och `isDescending` varje gång listan visas.
- En rad ska vara samma rad efter att den har ändrats, annars tappar den fokus. Använd `key` i React och `createStore` i
  SolidJS. I Glimt lägger du det som ändras i en `Signal`, som klassen `Order` i orderlistan.
- Orderlistan är skriven för mobilen först. CSS:en gör varje rad till ett kort, och `@container (min-width: …)` gör den till en
  tabell när den får plats. Det är samma HTML, så det är en tabell för skärmläsare i båda fallen.
- Filter behöver ingen komponent. Det är ett vanligt fält och `filter` eller `Where`.

### Bra att veta

- Rendera alltid elementet som öppnas, även när det är stängt. Webbläsaren döljer det. Innehållet kan du rendera när du vill.
- Ge inte `<dialog>` någon egen `display`, för då syns den även när den är stängd. Skriv `dialog[open]` i så fall.
- Ge inte delarna något eget `id`, för de hittar varandra genom sina id.
- I React ersätter en egen `onClick` komponentens på samma element. På `item()`, `option()` och `tab()` går det bra, för de har
  inga egna händelser.
- Värden är text. Använd id:t och slå upp resten.
- Undermenyer, val av flera värden och piltangenter mellan cellerna i en tabell finns inte än.
- Kryssrutor, radioknappar, reglage och dragspel finns redan i HTML, som `<input type="checkbox" role="switch">` och
  `<details name="…">`. De går att ge ett eget utseende med CSS och fungerar i formulär.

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
- `src/csjsx` är tillägget till VS Code. Svaren i `.csjsx`-filer kommer från `src/Norrsken.Glimt.Editor`.
- `src/headless` är npm-paketet `@norrsken/headless`, och `src/Norrsken.Glimt.Headless` är detsamma för Glimt.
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
- `async` och `await` i händelser och i `Effect`, med `Task.Delay` och `Task.WhenAll`

Text blir likadan i webbläsaren som på servern, med serverns `CurrentCulture`. Välj språk med `UseRequestLocalization`.

Annat stoppar bygget med ett fel på raden där det står, till exempel `HttpClient`, `DateTime.Now`, `Regex` och arv.
Hämta data i endpointen. Behöver du något som bara finns i JavaScript märker du en statisk metod med
`[JavaScript("navigator.language")]`. Servern kör då metodens C#, som ska ge samma svar.

En sådan metod kan returnera en `Task`, och då väntar sidan på den. Så hämtar du text medan sidan är öppen:

```csharp
var isBusy = Signal(false);
var answer = Signal("");
async Task Load()
{
    isBusy.Value = true;
    try { answer.Value = await GetText("/status"); }
    catch (Exception e) { answer.Value = e.Message; }
    finally { isBusy.Value = false; }
}
…
<button disabled={isBusy.Value} onclick={Load}>Hämta</button>

[JavaScript("fetch(url).then(r => r.ok ? r.text() : Promise.reject(new Error(`Status ${r.status}`)))")]
static Task<string> GetText(string url) => throw new NotSupportedException();
```

- Det gäller bara text. JSON från `fetch` blir inte C#-objekt, för `decimal`, datum och namn ser annorlunda ut där.
- En sida kan inte vänta medan den renderas. Hämta det som ska synas från början i endpointen.
- En `Effect` körs om när något ändras som den läste före sitt första `await`. Anropa även `OnCleanup` före det.
- Svaren kan komma i en annan ordning än frågorna. Sidan `tests/Glimt.App/Pages/Waiting.csjsx` visar hur bara det senaste räknas.

Ett bibliotek kan ha en egen JavaScript-fil, som `[JavaScript]` då kan använda. Märk biblioteket med
`[assembly: JavaScriptModule("namn")]` och bädda in filen som `namn.js`.

Klick som görs innan sidan är redo sparas av ett litet skript i sidans `<head>` och körs sedan. Om en Content Security
Policy stoppar skript i sidan går de klicken förlorade, men sidan fungerar.

Komponenter från npm fungerar inte i Glimt. Använd React eller SolidJS för sidor som behöver dem.

Färgerna i editorn finns i `src/csjsx/csjsx.tmLanguage.json`. De lägger till markup i de färgregler för C# som editorn redan har.
Vad som är markup bestäms även i `JsxLowering.cs`, så ändra de två tillsammans. Ett test jämför dem.

Förslag, fel och namn i editorn kommer från Roslyn. C#-tillägget har redan startat en server med projektet i, och tillägget i
`src/csjsx` ber den att ladda `Norrsken.Glimt.Editor`. Där görs `.csjsx`-filerna om till C# med samma `JsxLowering.cs` som i
bygget. Den håller reda på varifrån varje tecken kommer, så att en fråga om en plats i filen blir en fråga om samma plats i
C#-koden. Elementen i HTML kommer från VS Codes eget stöd för HTML.

För `.cs`-filer svarar servern som vanligt, men den ser bara C#-koden som `.csjsx`-filerna blir. Tillägget byter ut de platserna
mot dem i `.csjsx`-filerna, och tar över namnbytet när namnet finns där.

Vägen in i servern är öppen för andra tillägg men märkt som experimentell, så Microsoft kan ändra den. Ett test startar samma
server och frågar den på samma sätt. NuGet laddar ner den, cirka 65 MB, första gången du bygger testerna.

Klasser som bara gäller ibland skriver du som `class:active={villkor}`.

### Headless

Allt som komponenterna gör står i en enda fil, `src/headless/src/headless.js`. React och SolidJS har var sitt tunt lager
ovanpå, och Glimt skickar samma fil till webbläsaren. I C# finns bara de attribut som servern skriver. Ett test jämför HTML:en
från alla tre, så ändra `headless.js` och `Components.cs` tillsammans. `headless.d.ts` skapas av
`npm run typecheck -w src/headless`.

Så mycket som möjligt överlåts åt webbläsaren. Det som öppnas är en `popover` eller en `<dialog>`, så det hamnar överst, stängs med
Escape och ger tillbaka fokus utan att biblioteket behöver portaler eller fokusfällor. Webbläsare som saknar `position-area`
får läget uträknat i JavaScript.

## Bra att veta

- I SolidJS sätter du sidans titel med `<Title>` från `@solidjs/meta`, och i Glimt med `<Title>`. I React räcker `<title>`.
- `@norrsken/solid` använder SolidJS 1.9. Vite-tillägget för SolidJS 2 är fortfarande en förhandsversion.
- `RenderTimeout` stoppar en sida som fastnar i V8, men inte en Glimt-sida.
- V8 är inte Node. `fetch`, timers, `URL` och filsystem saknas när en sida renderas på servern. Hämta data i C#.
  Med `npm run dev` renderas sidan i Node, där de finns, så prova även bygget innan du är klar.
- Variabler utanför komponenterna lever kvar mellan förfrågningar och delas av alla besökare. Lägg aldrig användardata där.
- I React och SolidJS skickas hela viewmodellen till webbläsaren, även fält som sidan inte visar.
- I React och SolidJS blir `decimal` och `long` till `number`, som kan tappa precision.
