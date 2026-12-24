# SolidJS i C#: skiss

Ett litet testprojekt som provar JSX och signaler i C#. Komponenterna körs i webbläsaren med .NET på WebAssembly.
Det är en skiss, skild från React-spåret i Norrsken.

```csharp
static View Counter(int start)
{
    var count = Signal(start);

    return <>
        <button onclick={() => count.Value++}>Klick {count}</button>
        <p>Dubbelt: {count.Value * 2}</p>
    </>;
}
```

Komponenten körs en gång. När `count` ändras körs bara de hål som läser den, och de skriver direkt till sin plats i sidan.

Det finns också [en version som översätts till TypeScript](../solid-ts) och körs av SolidJS.

## Delarna

- `Solid` innehåller signaler, mallar och renderare. Den fungerar även utan JSX, med vanlig C#: `Html($"<b>{count}</b>")`.
- `Solid.Generator` gör om `.csjsx`-filer till sådan C# under bygget.
- `Demo` är exempelappen.

## Prova

Det räcker med .NET 10 SDK.

```sh
dotnet test --project Tests
dotnet publish Demo -c Release -o ut
```

Servera sedan `ut/wwwroot` med valfri statisk webbserver, till exempel `python3 -m http.server -d ut/wwwroot`.

## Saknas

- Redigeringsstöd för `.csjsx`: ingen färgläggning och inga förslag medan man skriver.
- Hydrering. `View.ToHtml()` ger HTML på servern, men webbläsaren bygger om sidan i stället för att ta över den.
- Asynkron data, routing och felgränser.
- Listor med dubbletter, och snabb omflyttning i långa listor.
- Attribut som blandar text och uttryck, som `class="a {b}"`. Skriv `class={$"a {b}"}`.
