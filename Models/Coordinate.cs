/*
    Coordinate.cs – en kartposisjon

    Hva filen gjør: En liten type som holder breddegrad og lengdegrad sammen, slik at vi kan
    sende én verdi i stedet for to tall.
*/

namespace FirstWebAppInDocker.Models;

/*
    Representerer en geografisk posisjon med breddegrad og lengdegrad i desimalgrader.

    Latitude:
    Geografisk breddegrad i intervallet -90 til 90.

    Longitude:
    Geografisk lengdegrad i intervallet -180 til 180.

    Begrep: en record struct er en liten verdi-type, som et tall. readonly betyr at den ikke kan
    endres etter at den er laget. Den brukes til å sende og sammenligne posisjoner, for eksempel når
    avstanden mellom et behov og en ressurs skal regnes ut.
*/
public readonly record struct Coordinate(double Latitude, double Longitude);
