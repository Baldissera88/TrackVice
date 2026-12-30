# TrackVice på dansk: kom godt i gang

TrackVice viser, hvordan opsætningen af en Windows-pc går, mens den sker: med Intune Autopilot eller en SCCM-opgavesekvens (task sequence). Du ser det fra din egen pc. Programmet er på engelsk, så navne på knapper og menuer står her, som de står i programmet.

Alt kører i jeres eget miljø. Der er ingen TrackVice-server og ingen konto: [Sikkerhed](SIKKERHED.md).

## Det hurtigste første kig: cirka 3 minutter

Du installerer ikke noget og ændrer ikke noget i Intune.

1. [Hent](https://github.com/Baldissera88/TrackVice/releases/latest) `TrackVice.exe`, og start det på din egen pc. Windows (SmartScreen) advarer første gang, fordi filen ikke er kodesigneret.
2. Vælg **Sign in and see your Autopilot devices** på første side, eller **Devices > Intune / cloud > Autopilot in Intune**.
3. Log ind med en konto, der må læse enheder i Intune.

Du ser de enheder, Intune er ved at sætte op. Det er nogle få minutter bagud, og uden loglinjer.

**Beder Microsoft om en administrators godkendelse?** Det kan ske første gang i en tenant. Tryk **Copy message to admin**, og send teksten til jeres administrator. Det skal kun godkendes én gang.

**Har du ingen tenant ved hånden?** Vælg **Look around (demo)** på første side. Så afspilles en opdigtet opsætning.

## Følg hvert trin: tre trin

Vil du se hvert trin og hver loglinje, mens det sker, skal enhederne have agenten. Det er et lille program, som kører, mens enheden sættes op, og som fjerner sig selv 48 timer efter.

1. **Hent og start TrackVice** på din egen pc.
2. **Vælg Set up a customer.** Ét vindue laver lagerpladsen (en storage account) i kundens egen Azure, kunden i TrackVice og scriptet i Intune. Jeres egen organisation tæller også som en kunde. Det tager cirka 10 minutter, når du har rollerne. Mangler du en rolle, så tryk **Copy request to the customer**, og send teksten.
3. **Sæt en testenhed op** med Autopilot. Den dukker op på listen, mens den sættes op.

Begynd med en gruppe med én testenhed.

## Uden Azure

- **A file share in your network:** enhederne skriver til et filshare på jeres eget netværk. Det passer til opgavesekvenser og Hybrid Autopilot, men ikke til enheder, der sættes op derhjemme.
- **Status through Intune:** ingen agent og ingen lagerplads, men kun en status cirka én gang i timen.

## Hvis noget driller

[Troubleshooting](../TROUBLESHOOTING.md) (på engelsk) har det, du ser, den typiske årsag og løsningen. På en enhed med agenten: kør `TrackVice.exe /agent-check` som administrator.

## Mere

| På dansk | |
|---|---|
| [Sikkerhed](SIKKERHED.md) | Hvad der kører hvor, hvilke adresser der bruges, og hvordan det fjernes. Til den, der skal godkende |
| [Databeskyttelse](DATABESKYTTELSE.md) | Hvilke personoplysninger der behandles, hvor længe, og hvem der har hvilken rolle. Til jeres DPO |

På engelsk: [Quick start](../QUICKSTART.md) med hvert klik, [Requirements](../REQUIREMENTS.md) og [hele dokumentationen](../README.md). De engelske sider gælder, hvis der er forskel.

[Til forsiden](../../README.md)
