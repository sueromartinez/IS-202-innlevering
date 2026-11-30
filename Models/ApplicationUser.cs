/*
    ApplicationUser.cs – en bruker

    Hva filen gjør: Arver IdentityUser, som allerede har e-post, passord-hash og telefon, og
    legger til navn og når kontoen ble opprettet. Rollen lagres i Identity sine rolletabeller,
    ikke her.

    På nettsiden: Navnet vises øverst i menyen og på profilsiden. Lagres i tabellen AspNetUsers
    når noen registrerer seg.

    Oppgavekrav: 8
*/

using Microsoft.AspNetCore.Identity;

namespace FirstWebAppInDocker.Models;

/*
    Representerer en bruker i Beredskapsportalen.

    ASP.NET Core Identity håndterer blant annet:
    - unik bruker-ID
    - e-post
    - brukernavn
    - passordhash
    - tofaktorautentisering
    - lockout
    - sikkerhetstokens

    Begrep: arv (: IdentityUser). ApplicationUser får alle feltene Identity har fra før (Id, Email,
    PasswordHash, PhoneNumber osv.), og vi legger bare til våre egne under. Lagres i tabellen
    AspNetUsers.
*/
public class ApplicationUser : IdentityUser
{
    /*
        Begrep: { get; set; } er en property, et felt som kan leses og settes. = string.Empty gir
        tom tekst som startverdi. Navnet vises i menyen og på dashbordet.
    */
    public string Name { get; set; } = string.Empty;

    /*
        Tidspunkt brukeren ble opprettet.
        Lagres i UTC.
    */
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
