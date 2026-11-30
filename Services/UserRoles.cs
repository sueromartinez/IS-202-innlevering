/*
    UserRoles.cs – én felles regel for hovedrollen til en bruker

    Hva filen gjør: En bruker kan i teorien ha flere roller. Når portalen trenger én rolle (meny,
    dashbord, knapper, Sami og Session), gjelder fast prioritet: administrator, så offentlig aktør,
    ellers ressursleverandør. Regelen står her, så alle deler av koden bruker den samme.

    På nettsiden: Rolleteksten øverst til høyre, hvilket dashbord man ser, og hvilke verktøy Sami
    får bruke.

    Oppgavekrav: 4, 14
*/

using System.Security.Claims;
using FirstWebAppInDocker.Data;

namespace FirstWebAppInDocker.Services;

/*
    Hjelpemetoder for roller. Rollenavnene selv står i IdentitySeeder.
*/
public static class UserRoles
{
    /*
        Velger hovedrollen fra en liste med rollenavn, for eksempel fra
        UserManager.GetRolesAsync(user). Brukes når vi har brukeren fra databasen.
    */
    public static string PrimaryRole(IEnumerable<string> roles)
    {
        List<string> roleList = roles.ToList();

        if (roleList.Contains(IdentitySeeder.AdminRole))
        {
            return IdentitySeeder.AdminRole;
        }

        if (roleList.Contains(IdentitySeeder.PublicActorRole))
        {
            return IdentitySeeder.PublicActorRole;
        }

        return IdentitySeeder.ResourceProviderRole;
    }

    /*
        Velger hovedrollen til den innloggede brukeren ut fra rollene i innloggings-cookien.
        Brukes slik i controllere og views: User.GetPrimaryRole()
    */
    public static string GetPrimaryRole(this ClaimsPrincipal user)
    {
        if (user.IsInRole(IdentitySeeder.AdminRole))
        {
            return IdentitySeeder.AdminRole;
        }

        if (user.IsInRole(IdentitySeeder.PublicActorRole))
        {
            return IdentitySeeder.PublicActorRole;
        }

        return IdentitySeeder.ResourceProviderRole;
    }

    // Norsk visningsnavn for en rolle, for eksempel "Offentlig aktør".
    public static string DisplayName(string role)
    {
        return role switch
        {
            IdentitySeeder.AdminRole => "Administrator",
            IdentitySeeder.PublicActorRole => "Offentlig aktør",
            _ => "Ressursleverandør"
        };
    }
}
