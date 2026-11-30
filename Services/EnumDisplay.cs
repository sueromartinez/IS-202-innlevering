/*
    EnumDisplay.cs – norske navn på kategorier

    Hva filen gjør: Henter det norske navnet fra [Display(Name=...)], for eksempel Generator →
    "Strøm / aggregat".
*/

using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace FirstWebAppInDocker.Services;

/*
    Henter det norske visningsnavnet fra [Display(Name = "...")]
    på en enum-verdi, f.eks. ResourceType.Generator → "Strøm / aggregat".
*/
public static class EnumDisplay
{
    /*
        Begrep: en static class kan ikke lages med new. Man kaller metodene direkte, for eksempel
        EnumDisplay.Name(...), fra controllere og views.
    */
    public static string Name(Enum value)
    {
        /*
            Begrep: reflection betyr at koden leser informasjon om seg selv mens den kjører. Her
            finner vi enum-verdien som et «medlem», så vi kan lese [Display]-attributtet på den.
        */
        MemberInfo? member =
            value.GetType()
                .GetMember(value.ToString())
                .FirstOrDefault();

        /*
            Leser Name fra [Display(Name = "...")]. Mangler den, brukes det engelske navnet
            (value.ToString()). På nettsiden: det er derfor typene står på norsk i lister og kort.
        */
        return member?
            .GetCustomAttribute<DisplayAttribute>()?
            .GetName()
            ?? value.ToString();
    }
}
