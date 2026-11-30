/*
    GeoDistance.cs – avstand mellom to punkter på kartet

    Hva filen gjør: HaversineKm regner ut avstanden i luftlinje, der jorda regnes som en kule
    med radius 6371 km.
    Det er nøyaktig nok til å finne hvilken ressurs som er nærmest. BoundingBox lager firkanten
    rundt et punkt som brukes til det grove utvalget i databasen.

    På nettsiden: Avstanden "X km unna" på matchingsidene.

    Oppgavekrav: 10, 22
*/

namespace FirstWebAppInDocker.Services.Matching;

/*
    Avstandsberegning mellom to punkter på jorden.

    Dette gjøres deterministisk i C#, ikke av språkmodellen.
    Sami får ferdig beregnede avstander og skal bare forklare
    og rangere dem.
*/
public static class GeoDistance
{
    /*
        Jordens radius i kilometer. Formelen under regner ut en vinkel, og radius gjør den om til
        kilometer.
    */
    private const double EarthRadiusKm = 6371.0;

    // Haversine-formelen: avstand i luftlinje (km) mellom to koordinater.
    public static double HaversineKm(
        double latitude1,
        double longitude1,
        double latitude2,
        double longitude2)
    {
        /*
            Forskjellen i breddegrad og lengdegrad, gjort om til radianer. Begrep: radianer er en
            annen måte å måle vinkler på, som Math.Sin og Math.Cos krever.
        */
        double deltaLatitude = ToRadians(latitude2 - latitude1);
        double deltaLongitude = ToRadians(longitude2 - longitude1);

        // Første del av Haversine-formelen. Den tar hensyn til at jorden er rund, ikke flat.
        double a =
            Math.Sin(deltaLatitude / 2) * Math.Sin(deltaLatitude / 2)
            + Math.Cos(ToRadians(latitude1))
            * Math.Cos(ToRadians(latitude2))
            * Math.Sin(deltaLongitude / 2) * Math.Sin(deltaLongitude / 2);

        // Vinkelen mellom de to punktene sett fra jordens sentrum.
        double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));

        /*
            Vinkel ganger radius gir avstanden langs jordoverflaten. På nettsiden: tallet «12 km
            unna».
        */
        return EarthRadiusKm * c;
    }

    /*
        Et grovt rektangel rundt et punkt. Brukes til å filtrere i
        databasen før den nøyaktige Haversine-beregningen, slik at
        vi slipper å hente alle ressurser i landet.
    */
    public static (double MinLatitude, double MaxLatitude, double MinLongitude, double MaxLongitude)
        BoundingBox(double latitude, double longitude, double radiusKm)
    {
        // Én breddegrad er omtrent 111 km. Så mange grader nord og sør går firkanten.
        double latitudeDelta = radiusKm / 111.0;

        /*
            En lengdegrad blir kortere jo lenger nord man kommer.

            Math.Max med 0,01 hindrer deling på null helt oppe ved Nordpolen.
        */
        double cosLatitude = Math.Max(Math.Cos(ToRadians(latitude)), 0.01);
        double longitudeDelta = radiusKm / (111.0 * cosLatitude);

        // Returnerer fire tall samtidig (en tuple): minste og største breddegrad og lengdegrad.
        return (
            latitude - latitudeDelta,
            latitude + latitudeDelta,
            longitude - longitudeDelta,
            longitude + longitudeDelta);
    }

    private static double ToRadians(double degrees)
    {
        // 180 grader er det samme som π radianer.
        return degrees * Math.PI / 180.0;
    }
}
