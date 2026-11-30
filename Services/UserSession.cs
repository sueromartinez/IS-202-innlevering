/*
    UserSession.cs – navnene på Session-verdiene og utfylling etter innlogging

    Hva filen gjør: Samler navnene (nøklene) på alt vi lagrer i Session, og fyller Session med
    navn, rolle, e-post og telefon når noen har logget inn. Før sto nøklene og utfyllingen skrevet
    både i AccountController og TwoFactorController.

    På nettsiden: Navnet og rollen øverst til høyre, og telefonnummeret som er ferdig utfylt på
    profilsiden.

    Oppgavekrav: 9
*/

using FirstWebAppInDocker.Models;

namespace FirstWebAppInDocker.Services;

/*
    Navnene på verdiene i Session. Konstanter betyr at en skrivefeil gir kompileringsfeil i
    stedet for en verdi som stille forsvinner.
*/
public static class SessionKeys
{
    public const string UserEmail = "UserEmail";

    public const string UserName = "UserName";

    public const string UserRole = "UserRole";

    public const string ContactEmail = "ContactEmail";

    public const string PhoneCountryCode = "PhoneCountryCode";

    public const string PhoneNumber = "PhoneNumber";

    public const string PendingRegistrationUserId = "PendingRegistrationUserId";

    public const string PendingTwoFactorRememberMe = "PendingTwoFactorRememberMe";

    public const string TwoFactorEmailSentToUser = "TwoFactorEmailSentToUser";

    public const string TwoFactorEmailLastSentUtc = "TwoFactorEmailLastSentUtc";
}

/*
    Fyller Session etter innlogging. Det er fortsatt innloggings-cookien fra Identity som
    bestemmer om brukeren er innlogget og hvilke roller hen har. Session er bare en hurtigbuffer
    for det menyen og profilsiden viser.
*/
public static class UserSession
{
    private static readonly string[] SupportedCountryCodes =
    {
        "+47",
        "+45",
        "+46"
    };

    /*
        Tømmer Session og lagrer navn, rolle, e-post og telefon for brukeren som nettopp logget
        inn. Midlertidige verdier fra innloggingen (tofaktor, «Husk meg») forsvinner også.
    */
    public static void Fill(ISession session, ApplicationUser user, string role)
    {
        session.Clear();

        string email =
            user.Email
            ?? user.UserName
            ?? string.Empty;

        string name =
            string.IsNullOrWhiteSpace(user.Name)
                ? email
                : user.Name;

        session.SetString(SessionKeys.UserEmail, email);

        session.SetString(SessionKeys.UserName, name);

        session.SetString(SessionKeys.UserRole, role);

        session.SetString(SessionKeys.ContactEmail, email);

        (string CountryCode, string? Number) phone = SplitPhoneNumber(user.PhoneNumber);

        session.SetString(SessionKeys.PhoneCountryCode, phone.CountryCode);

        if (string.IsNullOrWhiteSpace(phone.Number))
        {
            session.Remove(SessionKeys.PhoneNumber);
        }
        else
        {
            session.SetString(SessionKeys.PhoneNumber, phone.Number);
        }
    }

    /*
        Deler et lagret telefonnummer i landskode og nummer, for eksempel "+4712345678" →
        ("+47", "12345678"). Uten kjent landskode brukes +47.
    */
    public static (string CountryCode, string? Number) SplitPhoneNumber(string? phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber))
        {
            return ("+47", null);
        }

        foreach (string countryCode in SupportedCountryCodes)
        {
            if (phoneNumber.StartsWith(countryCode, StringComparison.Ordinal))
            {
                return (countryCode, phoneNumber[countryCode.Length..]);
            }
        }

        return ("+47", phoneNumber);
    }
}
