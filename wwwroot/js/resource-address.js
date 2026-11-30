/*
    resource-address.js – adressesøk i skjemaet

    Hva filen gjør: Mens brukeren skriver, søkes det hos Kartverket og forslag vises. Velger man
    en adresse, flyttes markøren dit. Klikker man i kartet, slås nærmeste adresse opp.

    På nettsiden: Forslagslisten under adressefeltet i «Registrer ressurs».

    Oppgavekrav: 11, 19
*/

// Kobler adressefeltene til samme kart og lagrer samlet adresse i det eksisterende feltet.
function setupResourceAddress(map, onAddressSelected) {
    // Henter feltene i skjemaet. ID-ene lages av asp-for i Views/Resource/RegisterResource.cshtml.
    const street = document.getElementById('StreetAddress');
    const postal = document.getElementById('PostalLocation');
    const municipality = document.getElementById('Municipality');
    const address = document.getElementById('Address');
    const status = document.getElementById('addressLookupStatus');
    const suggestions = document.getElementById('addressSuggestions');

    /*
        timer: venter litt mens brukeren skriver. controller: kan avbryte et søk. version: et
        løpenummer som øker for hvert nytt søk.
    */
    let timer, controller, version = 0, lastAutomaticAddress = null;

    // Skjuler forslagslisten under adressefeltet.
    function closeSuggestions() {
        suggestions.replaceChildren();
        suggestions.hidden = true;
        street.setAttribute('aria-expanded', 'false');
    }

    // Avbryter et søk som pågår, så et gammelt svar ikke dukker opp.
    function cancelRequest() {
        clearTimeout(timer);
        version++;
        if (controller) controller.abort();
    }

    /*
        Setter sammen gate, postnummer og kommune i det skjulte feltet Address, som sendes til
        serveren.
    */
    function syncAddress() {
        const first = [street.value.trim(), postal.value.trim()].filter(Boolean).join(', ');
        address.value = [first, municipality.value.trim() ? municipality.value.trim() + ' kommune' : ''].filter(Boolean).join(' – ');

        // setCustomValidity gir en feilmelding i nettleseren hvis den samlede adressen er for lang.
        street.setCustomValidity(address.value.length > 200 ? 'Den samlede adressen kan ha maksimalt 200 tegn.' : '');
    }

    // Fyller feltene med en adresse fra Kartverket.
    function fillAddress(item) {
        street.value = item.adressetekst || '';
        postal.value = [item.postnummer, item.poststed].filter(Boolean).join(', ');
        municipality.value = item.kommunenavn || '';
        syncAddress();
        lastAutomaticAddress = address.value;
    }

    function validAddress(item) {
        // En gyldig adresse har gatetekst, et firesifret postnummer, poststed og kommune.
        return item.adressetekst && /^\d{4}$/.test(item.postnummer) && item.poststed && item.kommunenavn;
    }

    // Avbrudd og løpenummer hindrer at et gammelt svar overskriver et nyere valg eller manuell retting.
    async function request(url, currentVersion) {
        // Begrep: AbortController lar oss avbryte en fetch midt i.
        controller = new AbortController();
        const currentController = controller;

        // Gir opp etter 10 sekunder.
        const timeout = setTimeout(() => currentController.abort(), 10000);
        try {
            /*
                Begrep: fetch sender en forespørsel fra nettleseren uten å laste siden på nytt. Her
                går den rett til Kartverkets API.
            */
            const response = await fetch(url, { signal: currentController.signal });
            if (!response.ok) throw new Error('Adresseoppslag feilet');
            const data = await response.json();

            /*
                Har brukeren skrevet noe nytt i mellomtiden, er svaret utdatert, og vi returnerer
                null.
            */
            return currentVersion === version ? data.adresser || [] : null;
        } finally {
            clearTimeout(timeout);
        }
    }

    // Forslag viser også poststed og kommune, slik at like gatenavn kan skilles fra hverandre.
    async function search(currentVersion) {
        // Teksten under feltet forteller hva som skjer. Skjermlesere leser den også opp.
        status.textContent = 'Søker etter adresser ...';

        // Bygger søkeadressen: hva brukeren skrev, maks 8 treff, og vanlige GPS-koordinater.
        const query = new URLSearchParams({ sok: street.value.trim(), treffPerSide: '8', utkoordsys: '4326' });
        try {
            const items = await request('https://api.kartverket.no/adresser/v1/sok?' + query, currentVersion);
            if (!items) return;
            closeSuggestions();

            // Lager én knapp per forslag.
            for (const item of items) {
                const point = item.representasjonspunkt;
                if (!validAddress(item) || !point || !Number.isFinite(point.lat) || !Number.isFinite(point.lon)) continue;
                const button = document.createElement('button');
                button.type = 'button';
                button.className = 'resource-address-option';
                button.setAttribute('role', 'option');
                button.textContent = `${item.adressetekst}, ${item.postnummer} ${item.poststed} – ${item.kommunenavn} kommune`;

                // Når brukeren velger et forslag: fyll feltene og flytt markøren på kartet.
                button.addEventListener('click', () => {
                    cancelRequest();
                    fillAddress(item);
                    closeSuggestions();
                    status.textContent = 'Adresse valgt. Du kan korrigere feltene manuelt.';

                    /*
                        onAddressSelected kommer fra siden og flytter markøren og kartet til
                        adressen.
                    */
                    onAddressSelected(point.lat, point.lon);
                });
                suggestions.append(button);
            }
            suggestions.hidden = !suggestions.childElementCount;
            street.setAttribute('aria-expanded', String(!suggestions.hidden));
            status.textContent = suggestions.hidden ? 'Ingen registrert adresse funnet. Du kan skrive inn adresse eller område manuelt.' : 'Velg riktig adresse fra forslagene for å plassere markøren.';
        } catch {
            if (currentVersion === version) status.textContent = 'Kunne ikke hente adresser. Du kan fylle ut feltene manuelt.';
        }
    }

    // Når brukeren skriver i et av feltene...
    for (const field of [street, postal, municipality]) {
        field.addEventListener('input', () => {
            cancelRequest();
            closeSuggestions();
            syncAddress();
            lastAutomaticAddress = null;
            status.textContent = 'Manuell adresse. Koordinatene beholdes til du velger en adresse eller klikker i kartet.';
            if (field === street && street.value.trim().length >= 3) {
                const currentVersion = version;

                /*
                    Venter 350 ms etter siste tastetrykk før vi søker, så vi ikke sender ett søk per
                    bokstav.
                */
                timer = setTimeout(() => search(currentVersion), 350);
            }
        });
    }

    // Piltast ned flytter fokus til forslagene, Escape lukker dem. Gjør feltet brukbart uten mus.
    street.addEventListener('keydown', event => {
        if (event.key === 'ArrowDown' && !suggestions.hidden) {
            event.preventDefault();
            suggestions.firstElementChild?.focus();
        }
        if (event.key === 'Escape') closeSuggestions();
    });
    suggestions.addEventListener('keydown', event => {
        if (event.key === 'Escape') { closeSuggestions(); street.focus(); }
        if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
            event.preventDefault();
            (event.key === 'ArrowDown' ? document.activeElement.nextElementSibling : document.activeElement.previousElementSibling)?.focus();
        }
    });

    /*
        Kartklikk beholder de nøyaktige koordinatene og viser nærmeste adresse som et forslag innen
        100 meter.

        Kalles når brukeren klikker i kartet. Finner nærmeste adresse innen 100 meter.
    */
    async function lookup(latitude, longitude) {
        cancelRequest();
        closeSuggestions();
        const currentVersion = version;
        // Fjerner et gammelt automatisk forslag ved nytt kartpunkt, men beholder manuell tekst.
        if (lastAutomaticAddress !== null && address.value === lastAutomaticAddress) {
            street.value = ''; postal.value = ''; municipality.value = '';
            syncAddress();
        }
        lastAutomaticAddress = null;
        status.textContent = 'Henter adresse ...';
        const query = new URLSearchParams({ lat: latitude, lon: longitude, radius: '100', koordsys: '4326', treffPerSide: '10' });
        try {
            const items = await request('https://api.kartverket.no/adresser/v1/punktsok?' + query, currentVersion);
            if (!items) return;

            // Bare gyldige adresser innen 100 meter, sortert slik at den nærmeste kommer først.
            const nearest = items.filter(item => validAddress(item) && Number.isFinite(item.meterDistanseTilPunkt)
                && item.meterDistanseTilPunkt >= 0 && item.meterDistanseTilPunkt <= 100)
                .sort((a, b) => a.meterDistanseTilPunkt - b.meterDistanseTilPunkt)[0];
            if (nearest) {
                fillAddress(nearest);
                status.textContent = `Adresseforslag, omtrent ${Math.round(nearest.meterDistanseTilPunkt)} meter fra markøren. Kontroller og korriger ved behov.`;
            } else {
                status.textContent = 'Ingen registrert adresse funnet. Koordinatene beholdes. Du kan skrive inn adresse eller område manuelt.';
            }
        } catch {
            if (currentVersion === version) status.textContent = 'Kunne ikke hente adresse. Kontroller feltene manuelt. Koordinatene er beholdt.';
        }
    }

    // Beholder en eldre samlet adresse dersom skjemaet kommer tilbake med valideringsfeil.
    if (!street.value && !postal.value && !municipality.value && address.value) street.value = address.value;
    syncAddress();

    // Gir siden tilgang til lookup, så kartklikk kan slå opp adressen.
    return { lookup };
}
