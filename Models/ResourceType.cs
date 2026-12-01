/*
    ResourceType.cs – listen over kategorier

    Hva filen gjør: Felles kategoriliste for både ressurser og behov. Fordi begge bruker den
    samme listen, kan matchingen sammenligne dem direkte.

    På nettsiden: Valgene i nedtrekkslisten «Type» i skjemaene, med de norske navnene fra
    [Display].
*/

using System.ComponentModel.DataAnnotations;

namespace FirstWebAppInDocker.Models;

/// <summary>
/// Ressurskategoriene som kan registreres og brukes til matching mellom behov og ressurser.
/// [Display(Name = ...)] gir det norske navnet i nedtrekkslisten «Ressurstype», og
/// EnumDisplay.Name() leser det.
/// Bare første verdi har et tall (= 0) for å vise at den er standardverdien med vilje.
/// De neste får 1, 2, 3 … automatisk i den rekkefølgen de står. Verdiene lagres som tall i
/// databasen, så nye verdier legges alltid til nederst, og rekkefølgen endres aldri.
/// </summary>
public enum ResourceType
{
    // Transportressurser.
    [Display(Name = "Transport")]
    Transport = 0,

    // Droner og droneoperatører.
    [Display(Name = "Drone / droneoperatør")]
    Drone,

    // Strømforsyning og aggregater.
    [Display(Name = "Strøm / aggregat")]
    Generator,

    // Maskiner og maskinelt utstyr.
    [Display(Name = "Maskiner")]
    Machinery,

    // Sambands- og kommunikasjonsutstyr.
    [Display(Name = "Sambandsutstyr")]
    CommunicationEquipment,

    // Mannskap og frivillige.
    [Display(Name = "Mannskap / frivillige")]
    Personnel,

    // Lokaler og bygninger.
    [Display(Name = "Lokaler")]
    Premises,

    // Sand, grus og tilsvarende masser.
    [Display(Name = "Sand / grus")]
    SandAndGravel,

    // Båter og maritime ressurser.
    [Display(Name = "Båt")]
    Boat,

    // Ressurser som ikke passer i de øvrige kategoriene.
    [Display(Name = "Annet")]
    Other
}
