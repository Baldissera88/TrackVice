# Sikkerhed: kører i jeres eget miljø

En kort side til den, der skal godkende TrackVice. Den engelske udgave er [SECURITY-SUMMARY.md](../SECURITY-SUMMARY.md), og alle detaljer er i [SECURITY.md](../../SECURITY.md). De engelske sider gælder, hvis der er forskel.

## Det korte

- **Ingen TrackVice-server og ingen konto.** TrackVice er et program på en administrators pc og, hvis I vælger det, en agent på enhederne, mens de sættes op.
- **Data bliver, hvor I vælger:** som standard i en storage account i kundens egen Azure, eller på et filshare i jeres netværk. Intet om jeres enheder eller brugere sendes til forfatteren.
- **Agenten spørger ikke GitHub om noget,** medmindre I selv slår det til.
- **TrackVice læser kun,** indtil en administrator trykker på en knap, der laver eller ændrer noget. Det starter, gentager eller stopper aldrig en opsætning.

## Hvad kører hvor

| Hvor | Hvad | Som hvem |
|---|---|---|
| Administratorens pc | `TrackVice.exe` | Brugeren selv, med brugerens egne rettigheder i Intune, Azure og SCCM |
| Enheden, hvis I vælger det | Agenten: samme program i `C:\Program Files\TrackVice Agent` | SYSTEM, indtil 48 timer efter opsætningen og højst 30 dage. Så fjerner den sig selv |
| Jeres storage account eller filshare | Kun filer | |

## Hvad det kan ændre

Kun når en administrator trykker på knappen til det:

- **Intune:** tilføjer et script og tildeler det, laver en enhedsgruppe og en remediation.
- **Azure:** laver en storage account i det abonnement, I vælger.
- **SCCM:** laver en pakke og sætter to trin ind i en opgavesekvens, efter et spørgsmål og med fortryd (**Undo**).
- **Enheden:** agenten tilføjer sin egen opgave, mappe og registreringsnøgler og fjerner dem igen. Én indstilling, som er slået fra som standard, slår automatisk tidszone og Windows' placeringstjeneste til. De to bliver ved med at være slået til.

## Hvilke adresser

| Fra | Til | Kan slås fra |
|---|---|---|
| Administratorens pc | Microsoft: `login.microsoftonline.com`, `graph.microsoft.com`, `management.azure.com` | Bruges kun, når du logger ind på Intune eller Azure |
| Pc og enheder | `<konto>.blob.core.windows.net`, jeres egen storage account, eller jeres filshare | Vælg den anden |
| Administratorens pc | Jeres SCCM-server | Opret ikke forbindelse |
| Administratorens pc | GitHub, for at se om der er en ny version | Ja: **Settings > Updates**, eller politikken `DisableUpdateCheck` = 1 |
| Administratorens pc | Forfatterens brugsdata (Azure i EU), uden navne | Slået fra, indtil nogen slår det til. Politikken `DisableUsageData` = 1 låser det |
| Enheder | Et link til en Teams-kanal, hvis I har angivet et | Lad feltet være tomt |

Hele listen og listen til firewallen: [YOUR-ENVIRONMENT.md](../YOUR-ENVIRONMENT.md).

**Et lukket netværk** kan også bruges: følg opgavesekvenser med et filshare, og slå versionstjekket fra.

## Hvad enheden sender

Opsætningens forløb og logfilerne, med computernavn, serienummer og brugerens navn og loginnavn. Adgangskoder, nøgler og tokens, som TrackVice genkender, skjules. Har enheden MDM-fejl, sendes også Windows' MDM-hændelseslogge, og de er **ikke** maskeret. Det kan slås fra. Se [Databeskyttelse](DATABESKYTTELSE.md).

## Hemmeligheder

- **Kundekoden (customer code)** ligger i scriptet i Intune og kan ofte læses af brugere på enheden. Med den kan man tilføje eller overskrive data, men ikke læse noget og ikke få en enhed til at køre noget. **Make new links** stopper den inden for 30 sekunder. Linkene i den gælder ellers i 2 år.
- **Opdateringssignaturen (update signature)** ligger krypteret på administratorens pc, og i jeres Key Vault, hvis I gemmer den der. Den kan bruges til at sende en ny version af programmet til enhederne. Pas på den som på en administratorkonto.
- **Administratorens godkendelse i Entra** gælder Microsofts egen app, ikke kun TrackVice. Vil I holde det snævert, så brug jeres egen app-registrering: [App registration](../AGENT.md#app-registration).

## Kendte begrænsninger

- Filerne er ikke kodesigneret endnu. SmartScreen advarer, og App Control eller AppLocker skal have en regel for hver versions SHA-256.
- Sådan tjekker I en hentet fil, trin for trin: [Checking a download](../../SECURITY.md#checking-a-download).
- TrackVice laves af én person. Hjælp gives efter bedste evne, uden en supportaftale: [SUPPORT.md](../SUPPORT.md).

## Fjern det igen

Fjern tildelingen af scriptet i Intune, så får ingen nye enheder agenten. Brug så **More > Remove…** på kunden, og til sidst **Settings > Data and privacy > Remove TrackVice from this PC**. Hele listen, også det I selv skal fjerne: [REMOVE.md](../REMOVE.md). Opsætningen af jeres enheder er ikke afhængig af TrackVice.

[Til den danske start](README.md) · [Til forsiden](../../README.md)
