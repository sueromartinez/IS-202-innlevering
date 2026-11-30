# Sami og matching

Dette dokumentet forklarer hvordan AI-assistenten Sami og matchingen mellom behov og ressurser
fungerer. Diagrammene vises som bilder på GitHub.

## Hvordan delene henger sammen

```mermaid
flowchart LR
    W[Sami-chatten] --> SC[SamiController]
    SC --> SA[SamiAssistantService]
    SA --> CM[AI-modell<br/>Ollama eller Claude]
    SA --> ST[SamiTools<br/>verktøy per rolle]
    ST --> MS[ResourceMatchingService<br/>finner nærmeste ressurser]

    P[Portalsidene] --> MC[MatchController<br/>Finn ressurser / Send forespørsel]
    MC --> MS
    MC --> AS[AssignmentService<br/>forespørsler og status]
    AS --> NS[NotificationService<br/>varsel og e-post]

    MS --> DB[(MariaDB)]
    AS --> DB
    NS --> MP[Mailpit]
```

## Status for et behov

```mermaid
stateDiagram-v2
    [*] --> Ny
    Ny --> Vurderes: Forespørsel sendt
    Vurderes --> Tildelt: Frivillig bekrefter
    Vurderes --> Ny: Alle forespørsler avslått
    Tildelt --> Løst: Markert som løst
    Ny --> Løst
    Vurderes --> Løst
    Løst --> [*]
```

## Viktige valg

- **Matchingen gjøres i koden, ikke av AI-en.** Avstand og filtrering regnes ut i C#. AI-en får
  ferdige forslag og forklarer dem, så den kan ikke finne på ressurser som ikke finnes.
- **Mennesket bestemmer.** Sami kan bare foreslå. Forespørselen sendes først når den offentlige
  aktøren trykker på knappen, og gjelder først når den frivillige bekrefter.
- **Personvern.** AI-en får aldri e-post eller telefonnummer.
- **Verktøy per rolle.** Hver rolle får bare sine egne verktøy, og hvert verktøy sjekker rollen
  på nytt. Rollen hentes alltid fra serveren, aldri fra nettleseren.
- **AI-modellen kan byttes.** Ollama (lokal og gratis) eller Claude, valgt i `.env`.
