# Databeskyttelse: et ark til jeres fortegnelse

Til fortegnelsen over behandlingsaktiviteter efter GDPR. Arket siger, hvad TrackVice gør med personoplysninger, og har tomme felter til det, kun I ved. Det beskriver programmet og er ikke juridisk rådgivning: lad jeres DPO læse det. Den engelske udgave er [DATA-PROTECTION.md](../DATA-PROTECTION.md), og alle detaljer er i [PRIVACY.md](../PRIVACY.md). De engelske sider gælder, hvis der er forskel.

## Udfyld

| | |
|---|---|
| Organisation (dataansvarlig) | |
| Kontakt eller DPO | |
| Konsulent (databehandler) og dato for databehandleraftalen | |
| Hvor data ligger: storage account og region, eller filshare | |
| Hvor mange dage data gemmes | |
| Hvad der er slået til: MDM pack, beskeder i Teams, live view, brugsdata | |
| TrackVice-version, dato, godkendt af | |

## Formål

At følge opsætningen af organisationens enheder, mens den sker, og at finde det, der fejlede.

## Roller

| Hvem | Rolle | Hvorfor |
|---|---|---|
| Kunden (organisationen, hvis enheder sættes op) | Dataansvarlig | Kunden bestemmer formålet, og hvor data ligger |
| En konsulent, der følger enhederne for kunden | Handler for kunden, normalt som databehandler | Konsulenten læser data på sin egen pc og har kopier der, også når lagerpladsen er kundens egen. Det kræver en databehandleraftale |
| Microsoft | Kundens leverandør af Azure, Intune, Entra ID og Teams | Efter kundens egen aftale med Microsoft |
| Forfatteren af TrackVice | Ingen rolle i disse data | Forfatteren behandler ingen af dem og modtager dem ikke. Den eneste undtagelse er brugsdata om selve programmet, som er slået fra, indtil nogen slår det til, se [nederst](#brugsdata-til-forfatteren) |

Følger jeres egen it-afdeling jeres egne enheder, er der ingen konsulent og ingen databehandleraftale.

## Hvilke oplysninger

| Om hvem | Hvad |
|---|---|
| Brugeren, som enheden sættes op til | **Navn og loginnavn (UPN)** |
| Enheden, som peger på brugeren | **Computernavn, serienummer**, model, enheds-id'er i Entra og Intune, tenant og tidszone |
| Det, der skete på enheden | Navne på apps, politikker og scripts, kommandolinjer, fejlkoder, tidspunkter og loglinjer |
| Administratorer | Loginnavnet på et gemt Intune-login og Windows-brugernavnet i loggen over hentede filer, på deres egen pc |

**Logfilerne kan indeholde mere:** navne, e-mailadresser, IP-adresser, servernavne og stier, fordi Windows og Intune skriver dem der.

**Skjult og ikke skjult.** Adgangskoder, nøgler og tokens, som TrackVice genkender, erstattes med `***`, før noget forlader enheden. Navne, loginnavne, serienumre og e-mailadresser skjules ikke. Har enheden MDM-fejl, sendes også Windows' MDM-hændelseslogge, og de sendes **uden maskering**. Det kan slås fra ([The MDM pack](../AGENT.md#the-mdm-pack)).

**Følsomme oplysninger** indsamles ikke med vilje. Navnet på en app eller en profil kan antyde noget, for eksempel en afdeling eller et sundhedssystem.

## Hvor, hvor længe, og hvem kan læse

| Hvor | Hvor længe | Hvem kan læse |
|---|---|---|
| Enheden, mens agenten kører | Indtil 48 timer efter opsætningen, højst 30 dage | Enhedens administratorer |
| Kundens storage account (standard), i den region kunden valgte | 30 dage, eller 90, 180 eller 365, hvis I vælger det | Den, der har læselinket (viewer link), en rolle med adgang til data eller kontoens nøgle |
| Historik samme sted: computernavn, profil, tid og resultat, ingen bruger | 400 dage | De samme |
| Et filshare i stedet for Azure | Intet slettes af sig selv. **Check my setup** tæller de uploads, der er ældre end 30 dage, og en administrator sletter dem med **Delete old uploads…** samme sted, efter en bekræftelse. Gør ingen det, bliver data liggende | De konti, der har rettigheder til mappen |
| Hver administrators pc | Hentede logge 30 dage, seneste enheder 90 dage. Resten: [On your PC](../PRIVACY.md#on-your-pc) | Den Windows-konto og pc'ens administratorer |
| Teams, kun med et link til beskeder: computernavn, profil og hvad der fejlede | Så længe Teams gemmer beskeder | Kanalens medlemmer |

**Overførsel ud af EU:** TrackVice sender kun data til stederne ovenfor. Hvor Azure, Intune og Teams gemmer dem, afhænger af den region, I har valgt, og af Microsofts vilkår.

## En anmodning om indsigt eller sletning

1. **Find** personens enheder på listen over enheder med agenten.
2. **Indsigt:** åbn enheden, og vælg **Save > Save the session** eller **Export**. Loggene er under **Vice tools > Logs from the device**. Læs dem først, for de kan indeholde oplysninger om andre.
3. **Sletning:** [One device](../PRIVACY.md#one-device) har trinene for lagerpladsen, hver pc og enheden.
4. **Ikke omfattet:** rapporter og filer, nogen har gemt, beskeder i Teams, og det Intune, Entra ID og SCCM selv gemmer.

## Når det slutter

[REMOVE.md](../REMOVE.md) har trinene og en tjekliste til sagen.

## Brugsdata til forfatteren

Slået fra, indtil en person slår det til i TrackVice. Så sendes version, Windows-build, hvilke funktioner der blev brugt, og typen af et programnedbrud, én gang om dagen, med et tilfældigt installations-id. Det er **pseudonymt**: det nævner ingen, men id'et binder beskederne fra én pc sammen. Der er intet om kunder, enheder eller brugere. Forfatteren, Daniel L. Baldissera, er dataansvarlig for det. En organisation kan slå det fra for alle med politikken `DisableUsageData` = 1.

[Til den danske start](README.md) · [Til forsiden](../../README.md)
