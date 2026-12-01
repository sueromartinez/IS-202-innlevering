/*
    ResourceOverviewViewModel.cs

    Hva filen gjør: Én ressurs slik den vises i ressursoversikten («Ressurser» i menyen).
*/

using FirstWebAppInDocker.Models;

namespace FirstWebAppInDocker.ViewModels;

/// <summary>
/// Representerer en ressurs som vises
/// i ressursoversikten.
/// </summary>
public class ResourceOverviewViewModel
{
    /// <summary>
    /// Bare feltene kortene og kartet på «Ressurser» trenger. ResourceController fyller dem med
    /// Select direkte fra databasen.
    /// </summary>
    public int Id { get; init; }

    public ResourceType ResourceType { get; init; }

    public string ResourceName { get; init; }
    = string.Empty;

    public int Quantity { get; init; } = 1;

    public string? Capacity { get; init; }

    public string? Availability { get; init; }

    /// <summary>
    /// Statusen som vises. Er perioden utløpt, vises ressursen som utilgjengelig, selv om status i
    /// databasen er Tilgjengelig.
    /// </summary>
    public ResourceStatus EffectiveStatus => FirstWebAppInDocker.Services.ResourceAvailability
        .EffectiveStatus(Status, Availability, DateTime.UtcNow);

    public string? Address { get; init; }

    public string Description { get; init; }
        = string.Empty;

    /// <summary>Brukes til markøren på kartet.</summary>
    public Coordinate Position { get; init; }

    public string? ContactEmail { get; init; }

    public string? ContactPhoneCountryCode { get; init; }

    public string? ContactPhoneNumber { get; init; }

    public string OwnerEmail { get; init; }
        = string.Empty;

    public DateTime CreatedAt { get; init; }

    public ResourceStatus Status { get; init; }
        = ResourceStatus.Available;
}
