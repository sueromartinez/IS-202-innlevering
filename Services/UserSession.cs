/*
    UserSession.cs – navnene på Session-verdiene og utfylling etter innlogging

    Hva filen gjør: Samler navnene (nøklene) på alt vi lagrer i Session, og fyller Session med
    navn, rolle, e-post og telefon når noen har logget inn. Før sto nøklene og utfyllingen skrevet
    både i AccountController og TwoFactorController.

    På nettsiden: Navnet og rollen øverst til høyre, og telefonnummeret som er ferdig utfylt på
    profilsiden.
*/

// Gir tilgang til modellene i prosjektet.
// Her brukes ApplicationUser for å hente informasjon om brukeren.
using FirstWebAppInDocker.Models;

// Forteller hvilket navnerom filen tilhører.
// Klassene organiseres dermed sammen med prosjektets tjenester.
namespace FirstWebAppInDocker.Services;

/*
    Navnene på verdiene i Session. Konstanter betyr at en skrivefeil gir kompileringsfeil i
    stedet for en verdi som stille forsvinner.
*/

// Definerer klassen som samler navnene på nøklene som brukes i Session.
// static betyr at klassen kan brukes uten å opprette et objekt av den.
public static class SessionKeys
{
    // Nøkkelen som brukes til å lagre brukerens e-post i Session.
    public const string UserEmail = "UserEmail";

    // Nøkkelen som brukes til å lagre brukerens navn i Session.
    public const string UserName = "UserName";

    // Nøkkelen som brukes til å lagre brukerens rolle i Session.
    public const string UserRole = "UserRole";

    // Nøkkelen som brukes til å lagre kontaktadressen for e-post i Session.
    public const string ContactEmail = "ContactEmail";

    // Nøkkelen som brukes til å lagre landskoden til telefonnummeret.
    public const string PhoneCountryCode = "PhoneCountryCode";

    // Nøkkelen som brukes til å lagre selve telefonnummeret.
    public const string PhoneNumber = "PhoneNumber";

    // Nøkkelen som brukes til å lagre ID-en til en bruker
    // som er i en mellomfase av registreringen.
    public const string PendingRegistrationUserId = "PendingRegistrationUserId";

    // Nøkkelen som brukes til å huske valget om «Husk meg»
    // mens tofaktorinnloggingen pågår.
    public const string PendingTwoFactorRememberMe = "PendingTwoFactorRememberMe";

    // Nøkkelen som brukes til informasjon om hvilken bruker
    // tofaktor-e-posten er sendt til.
    public const string TwoFactorEmailSentToUser = "TwoFactorEmailSentToUser";

    // Nøkkelen som brukes til tidspunktet da tofaktor-e-posten sist ble sendt.
    // Utc viser til at tidspunktet håndteres som koordinert universaltid.
    public const string TwoFactorEmailLastSentUtc = "TwoFactorEmailLastSentUtc";

    // Her slutter SessionKeys-klassen.
}

/*
    Fyller Session etter innlogging. Det er fortsatt innloggings-cookien fra Identity som
    bestemmer om brukeren er innlogget og hvilke roller hen har. Session er bare en hurtigbuffer
    for det menyen og profilsiden viser.
*/

// Definerer klassen som inneholder hjelpemetoder for å fylle Session
// og dele opp telefonnummeret til brukeren.
public static class UserSession
{
    // Oppretter en liste over landskoder som metoden SplitPhoneNumber kjenner igjen.
    // private betyr at feltet bare kan brukes inne i denne klassen.
    // static betyr at feltet tilhører klassen.
    // readonly betyr at feltet ikke kan få en ny referanse etter initialisering.
    private static readonly string[] SupportedCountryCodes =
    {
        // Norges landskode.
        "+47",

        // Danmarks landskode.
        "+45",

        // Sveriges landskode.
        "+46"
    };

    /*
        Tømmer Session og lagrer navn, rolle, e-post og telefon for brukeren som nettopp logget
        inn. Midlertidige verdier fra innloggingen (tofaktor, «Husk meg») forsvinner også.
    */

    // Metoden tar imot brukerens Session, brukeren og rollen som skal lagres.
    // void betyr at metoden ikke returnerer en verdi.
    public static void Fill(ISession session, ApplicationUser user, string role)
    {
        // Fjerner alle verdiene som ligger i den gjeldende Session.
        // Dette inkluderer også midlertidige verdier fra innloggingen.
        session.Clear();

        // Oppretter variabelen email, som skal inneholde e-postadressen
        // eller en annen tekst dersom e-postadressen mangler.
        string email =

            // Bruker e-postadressen som er lagret på brukeren.
            user.Email

            // Hvis Email er null, brukes brukernavnet i stedet.
            ?? user.UserName

            // Hvis både Email og UserName er null, brukes en tom streng.
            ?? string.Empty;

        // Oppretter variabelen name, som skal inneholde navnet
        // som lagres for brukeren.
        string name =

            // Sjekker om navnet mangler, er tomt eller bare består av mellomrom.
            string.IsNullOrWhiteSpace(user.Name)

                // Hvis navnet er tomt, brukes verdien fra email.
                ? email

                // Hvis navnet finnes, brukes brukerens lagrede navn.
                : user.Name;

        // Lagrer e-postverdien i Session under nøkkelen UserEmail.
        session.SetString(SessionKeys.UserEmail, email);

        // Lagrer navnet i Session under nøkkelen UserName.
        // Verdien kan blant annet brukes til å vise navnet i menyen.
        session.SetString(SessionKeys.UserName, name);

        // Lagrer rollen som ble sendt inn til metoden, i Session.
        // Verdien kan brukes til å vise rollen i brukergrensesnittet.
        session.SetString(SessionKeys.UserRole, role);

        // Lagrer e-postverdien som kontakt-e-post i Session.
        session.SetString(SessionKeys.ContactEmail, email);

        // Sender brukerens lagrede telefonnummer til SplitPhoneNumber().
        // Resultatet lagres i phone og inneholder CountryCode og Number.
        (string CountryCode, string? Number) phone = SplitPhoneNumber(user.PhoneNumber);

        // Lagrer landskoden fra resultatet i Session.
        session.SetString(SessionKeys.PhoneCountryCode, phone.CountryCode);

        // Sjekker om selve telefonnummeret mangler, er tomt
        // eller bare består av mellomrom.
        if (string.IsNullOrWhiteSpace(phone.Number))
        {
            // Fjerner nøkkelen for telefonnummeret fra Session
            // dersom det ikke finnes et nummer å lagre.
            session.Remove(SessionKeys.PhoneNumber);
        }
        else
        {
            // Hvis telefonnummeret finnes, lagres det i Session.
            // Verdien kan brukes til å fylle ut nummeret på profilsiden.
            session.SetString(SessionKeys.PhoneNumber, phone.Number);
        }

        // Her slutter Fill-metoden.
    }

    /*
        Deler et lagret telefonnummer i landskode og nummer, for eksempel "+4712345678" →
        ("+47", "12345678"). Uten kjent landskode brukes +47.
    */

    // Tar imot et telefonnummer som kan være null.
    // Returnerer to verdier sammen: CountryCode og Number.
    public static (string CountryCode, string? Number) SplitPhoneNumber(string? phoneNumber)
    {
        // Sjekker om telefonnummeret mangler, er tomt
        // eller bare består av mellomrom.
        if (string.IsNullOrWhiteSpace(phoneNumber))
        {
            // Hvis nummeret mangler, brukes +47 som standard landskode,
            // mens selve nummeret settes til null.
            return ("+47", null);
        }

        // Går gjennom hver landskode i SupportedCountryCodes.
        foreach (string countryCode in SupportedCountryCodes)
        {
            // Sjekker om telefonnummeret starter med den gjeldende landskoden.
            // StringComparison.Ordinal sammenligner tegnene direkte.
            if (phoneNumber.StartsWith(countryCode, StringComparison.Ordinal))
            {
                // Returnerer landskoden og resten av telefonnummeret.
                // countryCode.Length.. betyr at teksten hentes fra
                // posisjonen etter landskoden og frem til slutten.
                return (countryCode, phoneNumber[countryCode.Length..]);
            }
        }

        // Hvis nummeret ikke startet med en av de kjente landskodene,
        // brukes +47 som standard, og hele nummeret beholdes.
        return ("+47", phoneNumber);
    }

    // Her slutter UserSession-klassen.
}