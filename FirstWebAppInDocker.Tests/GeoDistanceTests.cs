/*
    GeoDistanceTests.cs – automatiske tester

    Hva filen gjør: Tester firkanten (bounding box) som brukes til det grove søket i databasen,
    og Haversine på en kjent strekning. Firkanten må alltid dekke hele sirkelen, ellers kunne en
    ressurs innenfor radius bli borte før den nøyaktige avstanden regnes ut.
*/

using FirstWebAppInDocker.Services.Matching;
using Xunit;

namespace FirstWebAppInDocker.Tests;

public class GeoDistanceTests
{
    private const double KristiansandLatitude = 58.1467;

    private const double KristiansandLongitude = 7.9956;

    /// <summary>Kristiansand–Oslo er ca. 252 km i luftlinje.</summary>
    [Fact]
    public void Haversine_KristiansandToOslo_IsAbout252Km()
    {
        double distance = GeoDistance.HaversineKm(
            KristiansandLatitude,
            KristiansandLongitude,
            59.9139,
            10.7522);

        Assert.InRange(distance, 250, 254);
    }

    /// <summary>Firkanten går like langt nord som sør, og like langt øst som vest.</summary>
    [Fact]
    public void BoundingBox_IsCenteredOnThePoint()
    {
        var box = GeoDistance.BoundingBox(KristiansandLatitude, KristiansandLongitude, 10);

        Assert.Equal(
            KristiansandLatitude - box.MinLatitude,
            box.MaxLatitude - KristiansandLatitude,
            precision: 6);

        Assert.Equal(
            KristiansandLongitude - box.MinLongitude,
            box.MaxLongitude - KristiansandLongitude,
            precision: 6);
    }

    /// <summary>
    /// I Norge er en lengdegrad kortere enn en breddegrad, så firkanten må være bredere i grader
    /// øst–vest enn nord–sør for å dekke like mange kilometer.
    /// </summary>
    [Fact]
    public void BoundingBox_IsWiderInLongitudeThanLatitudeInNorway()
    {
        var box = GeoDistance.BoundingBox(KristiansandLatitude, KristiansandLongitude, 10);

        double latitudeSpan = box.MaxLatitude - box.MinLatitude;
        double longitudeSpan = box.MaxLongitude - box.MinLongitude;

        Assert.True(longitudeSpan > latitudeSpan);
    }

    /// <summary>
    /// Punkter like innenfor radius rett nord, sør, øst og vest ligger inne i firkanten.
    /// </summary>
    [Theory]
    [InlineData(9.5, 0)]
    [InlineData(-9.5, 0)]
    [InlineData(0, 9.5)]
    [InlineData(0, -9.5)]
    public void BoundingBox_ContainsPointsInsideRadius(double northKm, double eastKm)
    {
        var box = GeoDistance.BoundingBox(KristiansandLatitude, KristiansandLongitude, 10);

        double latitude = KristiansandLatitude + northKm / 111.0;

        double kmPerLongitudeDegree =
            111.0 * Math.Cos(KristiansandLatitude * Math.PI / 180.0);

        double longitude = KristiansandLongitude + eastKm / kmPerLongitudeDegree;

        Assert.True(
            GeoDistance.HaversineKm(KristiansandLatitude, KristiansandLongitude, latitude, longitude)
            < 10);

        Assert.InRange(latitude, box.MinLatitude, box.MaxLatitude);
        Assert.InRange(longitude, box.MinLongitude, box.MaxLongitude);
    }

    /// <summary>
    /// Helt nord på kloden går cos mot 0. Firkanten skal likevel gi vanlige tall, ikke uendelig.
    /// </summary>
    [Fact]
    public void BoundingBox_AtNorthPole_GivesFiniteValues()
    {
        var box = GeoDistance.BoundingBox(90, 0, 10);

        Assert.True(double.IsFinite(box.MinLongitude));
        Assert.True(double.IsFinite(box.MaxLongitude));
    }
}
