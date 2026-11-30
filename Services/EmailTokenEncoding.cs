/*
    EmailTokenEncoding.cs – engangskoder som tåler å stå i en lenke

    Hva filen gjør: Identity lager engangskoder (token) som kan inneholde tegn som + og /. De
    betyr noe spesielt i en nettadresse. Her gjøres koden om til Base64Url før den legges i en
    lenke, og tilbake igjen når lenken åpnes. Før sto dette skrevet flere steder i
    AccountController og EmailVerificationController.

    På nettsiden: Lenkene i e-postene for å bekrefte e-post, bytte e-post og lage nytt passord.

    Oppgavekrav: 8, 14
*/

using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace FirstWebAppInDocker.Services;

public static class EmailTokenEncoding
{
    // Gjør en token fra Identity om til tekst som er trygg å ha i en lenke.
    public static string Encode(string token)
    {
        /*
            Gjør teksten om til bytes (UTF8), og så til Base64Url: bare bokstaver, tall, - og _.
            Begrep: Base64Url er en måte å skrive vilkårlige data med tegn som tåles i en
            nettadresse.
        */
        return WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
    }

    /*
        Gjør teksten fra lenken om til den ekte token. Er lenken klippet i stykker eller endret,
        returneres null i stedet for å kaste en exception.
    */
    public static string? Decode(string? encodedToken)
    {
        // Ingen kode i lenken: ugyldig.
        if (string.IsNullOrWhiteSpace(encodedToken))
        {
            return null;
        }

        try
        {
            // Motsatt vei: fra lenketekst tilbake til bytes...
            byte[] tokenBytes = WebEncoders.Base64UrlDecode(encodedToken);

            // ...og fra bytes tilbake til den opprinnelige teksten fra Identity.
            return Encoding.UTF8.GetString(tokenBytes);
        }

        // Ugyldige tegn i koden, for eksempel hvis lenken ble endret for hånd.
        catch (FormatException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
