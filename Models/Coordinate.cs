/*
    Coordinate.cs – en kartposisjon

    Hva filen gjør: En liten type som holder breddegrad og lengdegrad sammen, slik at vi kan
    sende én verdi i stedet for to tall.
*/

namespace FirstWebAppInDocker.Models;

/// <summary>
/// Representerer en geografisk posisjon med breddegrad og lengdegrad i desimalgrader.
/// </summary>
/// <param name="Latitude">Geografisk breddegrad i intervallet -90 til 90.</param>
/// <param name="Longitude">Geografisk lengdegrad i intervallet -180 til 180.</param>
public readonly record struct Coordinate(double Latitude, double Longitude);
