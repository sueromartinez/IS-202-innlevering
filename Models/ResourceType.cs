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
    /// <summary>Transportressurser.</summary>
    [Display(Name = "Transport")]
    Transport = 0,

    /// <summary>Droner og droneoperatører.</summary>
    [Display(Name = "Drone / droneoperatør")]
    Drone,

    /// <summary>Strømforsyning og aggregater.</summary>
    [Display(Name = "Strøm / aggregat")]
    Generator,

    /// <summary>Maskiner og maskinelt utstyr.</summary>
    [Display(Name = "Maskiner")]
    Machinery,

    /// <summary>Sambands- og kommunikasjonsutstyr.</summary>
    [Display(Name = "Sambandsutstyr")]
    CommunicationEquipment,

    /// <summary>Mannskap og frivillige.</summary>
    [Display(Name = "Mannskap / frivillige")]
    Personnel,

    /// <summary>Lokaler og bygninger.</summary>
    [Display(Name = "Lokaler")]
    Premises,

    /// <summary>Sand, grus og tilsvarende masser.</summary>
    [Display(Name = "Sand / grus")]
    SandAndGravel,

    /// <summary>Båter og maritime ressurser.</summary>
    [Display(Name = "Båt")]
    Boat,

    /// <summary>Ressurser som ikke passer i de øvrige kategoriene.</summary>
    [Display(Name = "Annet")]
    Other
}
