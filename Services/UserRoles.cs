/*
    UserRoles.cs – én felles regel for hovedrollen til en bruker

    Hva filen gjør: En bruker kan i teorien ha flere roller. Når portalen trenger én rolle (meny,
    dashbord, knapper, Sami og Session), gjelder fast prioritet: administrator, så offentlig aktør,
    ellers ressursleverandør. Regelen står her, så alle deler av koden bruker den samme.

    På nettsiden: Rolleteksten øverst til høyre, hvilket dashbord man ser, og hvilke verktøy Sami
    får bruke.
*/

// Gir tilgang til ClaimsPrincipal, som representerer en bruker
// og informasjonen som er knyttet til brukerens identitet.
using System.Security.Claims;

// Gir tilgang til IdentitySeeder, der navnene på rollene er definert.
using FirstWebAppInDocker.Data;

// Forteller hvilket navnerom filen tilhører.
// Klassen organiseres dermed sammen med prosjektets tjenester.
namespace FirstWebAppInDocker.Services;

/*
    Hjelpemetoder for roller. Rollenavnene selv står i IdentitySeeder.
*/

// Definerer klassen UserRoles.
// static betyr at klassen ikke trenger å opprettes som et objekt
// før metodene kan brukes.
public static class UserRoles
{
    /*
        Velger hovedrollen fra en liste med rollenavn, for eksempel fra
        UserManager.GetRolesAsync(user). Brukes når vi har brukeren fra databasen.
    */

    // Tar imot en samling med rollenavn og returnerer én rolle som tekst.
    public static string PrimaryRole(IEnumerable<string> roles)
    {
        // Gjør samlingen med roller om til en liste.
        // Da kan listen sjekkes flere ganger med Contains().
        List<string> roleList = roles.ToList();

        // Sjekker om listen inneholder administratorrollen.
        if (roleList.Contains(IdentitySeeder.AdminRole))
        {
            // Returnerer administratorrollen dersom brukeren har den.
            // Metoden avsluttes her, så de neste rollene blir ikke sjekket.
            return IdentitySeeder.AdminRole;
        }

        // Hvis brukeren ikke er administrator, sjekkes det
        // om listen inneholder rollen offentlig aktør.
        if (roleList.Contains(IdentitySeeder.PublicActorRole))
        {
            // Returnerer rollen offentlig aktør dersom brukeren har den.
            return IdentitySeeder.PublicActorRole;
        }

        // Hvis ingen av rollene over ble funnet, returneres
        // ressursleverandør som standardrolle.
        return IdentitySeeder.ResourceProviderRole;
    }

    /*
        Velger hovedrollen til den innloggede brukeren ut fra rollene i innloggings-cookien.
        Brukes slik i controllere og views: User.GetPrimaryRole()
    */

    // Tar imot en ClaimsPrincipal og returnerer brukerens hovedrolle.
    // this gjør metoden til en utvidelsesmetode, slik at den kan kalles
    // direkte på brukeren med User.GetPrimaryRole().
    public static string GetPrimaryRole(this ClaimsPrincipal user)
    {
        // Sjekker om den innloggede brukeren har administratorrollen.
        if (user.IsInRole(IdentitySeeder.AdminRole))
        {
            // Returnerer administratorrollen dersom brukeren har den.
            return IdentitySeeder.AdminRole;
        }

        // Hvis brukeren ikke er administrator, sjekkes det
        // om brukeren har rollen offentlig aktør.
        if (user.IsInRole(IdentitySeeder.PublicActorRole))
        {
            // Returnerer rollen offentlig aktør dersom brukeren har den.
            return IdentitySeeder.PublicActorRole;
        }

        // Hvis brukeren ikke har noen av rollene over,
        // returneres ressursleverandør som standardrolle.
        return IdentitySeeder.ResourceProviderRole;
    }

    // Norsk visningsnavn for en rolle, for eksempel "Offentlig aktør".

    // Tar imot et rollenavn og returnerer teksten som skal vises på norsk.
    public static string DisplayName(string role)
    {
        // Sammenligner rollen med alternativene under
        // og returnerer teksten som passer til rollen.
        return role switch
        {
            // Hvis rollen er administrator, returneres "Administrator".
            IdentitySeeder.AdminRole => "Administrator",

            // Hvis rollen er offentlig aktør, returneres "Offentlig aktør".
            IdentitySeeder.PublicActorRole => "Offentlig aktør",

            // _ betyr alle andre verdier.
            // Disse får visningsnavnet "Ressursleverandør".
            _ => "Ressursleverandør"
        };
    }

    // Her slutter UserRoles-klassen.
}
