# Kodestil

Seks personer har skrevet koden. Disse reglene gjør at den ser lik ut uansett hvem som skrev hva.

## Rekkefølge i en controller eller service

```csharp
public class ResourceController : Controller
{
    #region Felt og konstruktør
    #endregion

    #region Registrer ressurs     // én region per side, GET først og så POST
    #endregion

    #region Hjelpemetoder         // private metoder til slutt
    #endregion
}
```

Tips: **Ctrl+K Ctrl+0** i VS Code lukker alle regioner, så du ser oversikten.

## Felles regler står ett sted

- Hvilken rolle en bruker har: `Services/UserRoles.cs`
- Hva som lagres i Session etter innlogging: `Services/UserSession.cs`
- Koder i e-postlenker: `Services/EmailTokenEncoding.cs`
- Norske navn på statuser og typer: `EnumDisplay`
- Felles oppsett for testene: `FirstWebAppInDocker.Tests/TestSupport.cs`

## Navn

- Databasen heter alltid `_context`.
- Private felt starter med `_`, for eksempel `_userManager`.
- Meldinger etter en handling heter `<Område>Success` eller `<Område>Error`, for eksempel
  `TempData["ResourceSuccess"]`.
- Asynkrone metoder slutter på `Async`, for eksempel `FindNearbyResourcesAsync`.
- Kommentarer og tekst til brukeren er på norsk.

## Formatering

- Skriv typen i stedet for `var` (unntak: testene og anonyme typer).
- 4 mellomrom innrykk, og `{` på egen linje.
- Linjer er maks ca. 100 tegn.

## Kommentarer

Øverst i hver fil står samme forklaring: *Hva filen gjør* og *På nettsiden*. Hvilke krav filen
oppfyller, står i [kravoversikt.md](kravoversikt.md).

Klasser, metoder og egenskaper dokumenteres med `///` (XML-dokumentasjon). Den forklarer
hensikten og ansvaret, ikke hver linje. Teksten vises når man holder musepekeren over navnet i
Rider, Visual Studio og VS Code, og den kan brukes til å lage dokumentasjon senere. Skriver du
`///` over en metode, fyller editoren ut skallet med `<summary>` og `<param>`.

Over hver action står adressen og hva den gjør:

```csharp
/// <summary>
/// POST /Resource/RegisterResource
/// På nettsiden: kjøres når den frivillige trykker «Registrer ressurs».
/// </summary>
```

Inne i metodene brukes `// tekst` bare der koden ikke forklarer seg selv: *hvorfor* noe gjøres,
sikkerhetshensyn eller ting som er lette å overse. Vi kommenterer ikke det koden allerede sier.

I `///` må `<` og `>` skrives som `&lt;` og `&gt;`, for eksempel `List&lt;Need&gt;`.

Enumer får bare `= 0` på første verdi, for å vise at den er standardverdien med vilje. Verdiene
lagres som tall i databasen, så nye verdier legges alltid til nederst.
