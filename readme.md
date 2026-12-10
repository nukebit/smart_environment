# Smart Environment

Dashboard voor het binnenklimaat van de school.
Backend: **ASP.NET Core Minimal API (C#)** · Frontend: **React + TypeScript + Tailwind CSS** · Database: **SQLite (lokaal) / Azure SQL (live) via Entity Framework Core**

Live: https://smartenv-app.thankfulforest-5e9148bc.swedencentral.azurecontainerapps.io (zie [Deployment](#deployment-azure))

## Benodigd

- **.NET 10 SDK**
- **Node.js 22.12+** met npm
- **Git**
- Optioneel: **Docker Desktop** (container lokaal testen) en **Azure CLI** (live omgeving beheren)

---

## Eerste keer instellen

Doe dit één keer op je eigen laptop.

**1. Code ophalen**

```powershell
git clone https://github.com/nukebit/smart_environment.git
cd smart_environment
```

**2. Eerste beheerdersaccount instellen** (in de map `backend`)

```powershell
cd backend
dotnet user-secrets set "Auth:InitialUser:Email" "example@test.com"
dotnet user-secrets set "Auth:InitialUser:Password" "password"
```

Deze gegevens staan in je eigen *user-secrets* op je laptop, niet in Git.
Bij de eerste start maakt de backend hiermee een account met de rol **Beheerder**.

**3. Frontend-pakketten installeren** (in de map `frontend`)

```powershell
cd ..\frontend
npm install
```

---

## Starten

Open **twee terminals** vanuit de projectmap.

**Terminal 1 – backend**

```powershell
cd backend
dotnet run
```

Wacht tot je `Now listening on: http://localhost:5080` ziet.

**Terminal 2 – frontend**

```powershell
cd frontend
npm run dev
```

Open daarna **http://localhost:5173/login**.

| Wat heb je veranderd? | Wat moet je doen? |
|---|---|
| Een bestand in `frontend` (`.tsx`, `.css`) | Niets, de pagina ververst vanzelf |
| Een bestand in `backend` (`.cs`) | Backend herstarten: **Ctrl+C**, daarna `dotnet run` |

Stoppen: druk op **Ctrl+C** in elke terminal.

---

## Inloggen en rollen

Log in met het account uit stap 2 (`example@test.com` / `password`).

| Rol | Ziet | Mag |
|---|---|---|
| **Beheerder** | Dashboard, **Beheer** en **Lokalen** | Accounts, gebouwen en lokalen beheren en een voorkeurslokaal kiezen |
| **Docent** | Dashboard en **Lokalen** | Alle lokalen bekijken en een voorkeurslokaal kiezen |

Op **Beheer** (`/beheer`) maakt een beheerder accounts aan voor docenten.
Het wachtwoord dat de beheerder invult, geeft hij persoonlijk door aan de docent.

> De backend controleert de rol bij **elk** verzoek. Een docent die zelf `/api/users` aanroept, krijgt **403**.

Kies op **Lokalen** met **Maak voorkeur** welk lokaal het dashboard gebruikt voor binnenmetingen. Deze keuze wordt per account opgeslagen.
Op **Sensordata** kiest iedere gebruiker een lokaal via de filters. Bij het openen is het eerste beschikbare lokaal geselecteerd.

---

## Database

Lokaal is de database één bestand: **`backend/auth.db`** (SQLite). De live versie gebruikt Azure SQL, zie [Deployment](#deployment-azure).

- **Iedereen heeft een eigen database** op zijn eigen laptop. `auth.db` staat in `.gitignore` en gaat niet naar GitHub.
- **De structuur is voor iedereen gelijk**, want die staat in de map **`backend/Migrations`** (die wél in Git staat).
- Bij `dotnet run` voert de backend de migrations automatisch uit en maakt hij de rollen en het eerste account aan.

### Tabellen bekijken

Installeer in VS Code de extensie **SQLite Viewer** (Florian Klampfer) en klik op `backend/auth.db`.

| Tabel | Inhoud |
|---|---|
| `AspNetUsers` | Accounts: e-mail, wachtwoord-**hash**, `FullName`, `LastLoginAt` (UTC) |
| `AspNetRoles` | De rollen `Beheerder` en `Docent` |
| `AspNetUserRoles` | Welke gebruiker welke rol heeft |
| `Gebouwen` | Gebouwen: unieke naam |
| `Lokalen` | Lokalen: naam en verwijzing naar een gebouw (`GebouwId`) |
| `__EFMigrationsHistory` | Welke migrations zijn uitgevoerd |

Wijzig niets in de tabellen terwijl de backend draait. Accounts beheer je via de Beheer-pagina.

### Database opnieuw beginnen

Stop de backend en voer in `backend` uit:

```powershell
del auth.db, auth.db-shm, auth.db-wal
dotnet run
```

Een melding dat een bestand niet bestaat, mag je negeren.

### Een nieuwe tabel of kolom toevoegen (migration)

Alleen nodig als je de database-structuur verandert (bijvoorbeeld een nieuw veld in `AppUser.cs`).

```powershell
dotnet tool install --global dotnet-ef        # eenmalig
cd backend
dotnet ef migrations add NaamVanJeWijziging
dotnet run
```

Zet de nieuwe bestanden in `Migrations` mee in je commit.

---

## Lokalen beheren

Beheerders en docenten kunnen het overzicht op **Lokalen** (`/lokalen`) bekijken.
Een beheerder kan lokalen toevoegen, wijzigen en verwijderen. Een lokaal heeft een naam en een gebouw.
Bij het verwijderen verschijnt een pop-up met de lokaal- en gebouwnaam. Het lokaal wordt pas na bevestiging verwijderd.
Via **Gebouwen beheren** kunnen beheerders gebouwen zoeken, toevoegen, hernoemen en lege gebouwen verwijderen.
**Bekijk lokalen** opent het lokalenoverzicht met een filter op dat gebouw en selecteert het gebouw bij het toevoegen van een lokaal.

De lokalen staan in de tabel **`Lokalen`** in dezelfde **`backend/auth.db`** als de accounts.
Bij het starten voert de backend de migration **`AddLokalen`** automatisch uit.
Bij het openen van de pagina worden de lokalen uit deze database ingeladen.
Toevoegen, wijzigen en verwijderen worden direct in SQLite opgeslagen en blijven na een herstart bewaard.
Alle beheerders op dezelfde backend zien hetzelfde overzicht. Iedere laptop heeft zijn eigen database.
Als de tabel leeg is, voegt de backend bij het starten drie voorbeeldlokalen toe:
**1.02**, **2.14** en **3.05** in **Voorbeeldgebouw**. Je kunt deze via de pagina aanpassen of verwijderen.
Bestaande lokalen worden behouden; een volgende start voegt geen dubbele lokalen toe.
Als je alle lokalen verwijdert, worden bij de volgende backend-start opnieuw de startgegevens toegevoegd.
Hiervoor is geen nieuwe migration nodig, omdat de tabelstructuur gelijk blijft.

De backend en de frontend-proxy gebruiken poort **5080**; op macOS kan poort 5000 al bezet zijn.

---

## API

Base URL: `http://localhost:5080`. De frontend gebruikt `/api/...`; Vite stuurt dat door naar de backend.

Verzoeken die iets veranderen (**POST, PUT, DELETE**) hebben een CSRF-token nodig in de header `X-CSRF-TOKEN`. Haal die op met `GET /api/auth/csrf`. De frontend regelt dit zelf.

### Inloggen – `backend/Auth/AuthEndpoints.cs`

| Method | Route | Toegang | Doel |
|---|---|---|---|
| GET | `/api/auth/csrf` | iedereen | CSRF-token ophalen |
| POST | `/api/auth/login` | iedereen | Inloggen (max. 20 pogingen per minuut, na 5 foute pogingen 5 min. geblokkeerd) |
| GET | `/api/auth/me` | ingelogd | Gegevens en rol van de ingelogde gebruiker |
| POST | `/api/auth/logout` | ingelogd | Uitloggen |

### Gebruikersbeheer – `backend/Users/UserEndpoints.cs`

| Method | Route | Toegang | Doel |
|---|---|---|---|
| GET | `/api/users` | Beheerder | Alle accounts |
| POST | `/api/users` | Beheerder | Account aanmaken (`fullName`, `email`, `role`, `password`) |
| PUT | `/api/users/{id}` | Beheerder | Naam, e-mail en rol wijzigen |
| DELETE | `/api/users/{id}` | Beheerder | Account verwijderen (niet je eigen account) |

### Lokaalbeheer – `backend/Lokalen/LokaalEndpoints.cs`

Beheerders en docenten mogen lokalen bekijken en een eigen voorkeurslokaal kiezen.
Alleen beheerders mogen lokaalgegevens toevoegen, wijzigen of verwijderen.
POST, PUT en DELETE vereisen ook een CSRF-token.

| Method | Route | Toegang | Doel |
|---|---|---|---|
| GET | `/api/lokalen` | Beheerder en Docent | Alle lokalen uit SQLite laden |
| GET | `/api/lokalen/{id}` | Beheerder en Docent | Eén lokaal bekijken |
| GET | `/api/lokalen/actief` | Beheerder en Docent | Voorkeurslokaal ophalen als `{ lokaal }` of `{ lokaal: null }` |
| PUT | `/api/lokalen/actief` | Beheerder en Docent | Voorkeurslokaal vervangen (`lokaalId`) voor de ingelogde gebruiker |
| POST | `/api/lokalen` | Beheerder | Lokaal toevoegen (`naam`, `gebouwId`) |
| PUT | `/api/lokalen/{id}` | Beheerder | Lokaalgegevens wijzigen |
| DELETE | `/api/lokalen/{id}` | Beheerder | Lokaal verwijderen |

Een lokaalnaam is uniek binnen een gebouw (hoofdletters maken geen verschil).
Dubbele invoer geeft **409**; ongeldige invoer geeft **400**.
De antwoorden bevatten `id`, `naam`, `gebouwId` en de gebouwnaam in `gebouw`.
Als een beheerder een lokaal verwijdert, vervalt ook de persoonlijke keuze voor dat lokaal.

### Gebouwen – `backend/Gebouwen/GebouwEndpoints.cs`

| Method | Route | Toegang | Doel |
|---|---|---|---|
| GET | `/api/gebouwen` | Beheerder en Docent | Gebouwen voor het lokalenoverzicht ophalen |
| POST | `/api/gebouwen` | Beheerder + CSRF | Gebouw toevoegen (`naam`) |
| PUT | `/api/gebouwen/{id}` | Beheerder + CSRF | Gebouwnaam wijzigen (`naam`) |
| DELETE | `/api/gebouwen/{id}` | Beheerder + CSRF | Een leeg gebouw verwijderen |

Een gebouwnaam is verplicht, maximaal 100 tekens en uniek (hoofdletters maken geen verschil).
Een gebouw met lokalen verwijderen geeft **409**: verplaats of verwijder eerst de bijbehorende lokalen.

Statuscodes: **401** = niet ingelogd · **403** = geen rechten · **400** = ongeldige invoer of CSRF-token.

---

## Projectstructuur

```
smart_environment/
├── .github/workflows/   ci-cd.yml: testen, Docker-image bouwen en deployen naar Azure
├── Dockerfile           Bouwt frontend + backend in één container
├── .dockerignore        Bestanden die niet in de container horen
├── backend/
│   ├── Auth/            Inloggen: endpoints, instellingen (cookies, CSRF, lockout)
│   ├── Common/          Gedeelde hulpfuncties voor alle endpoints (CSRF, validatie, foutmeldingen)
│   ├── Data/            Database: AppUser, Roles, AuthDbContext, opstarten van de database
│   ├── Migrations/      Bouwplan van de database (gemaakt door EF Core, niet zelf aanpassen)
│   ├── Users/           Gebruikersbeheer (CRUD) voor de Beheerder
│   ├── appsettings.json Verbinding met de database
│   └── Program.cs       Start de server en koppelt alle onderdelen
├── frontend/
│   ├── public/          Logo en andere afbeeldingen
│   └── src/
│       ├── components/  Stukken die op meerdere pagina's terugkomen (AppHeader)
│       ├── hooks/       Herbruikbare logica (useDarkMode)
│       ├── pages/       Eén bestand per pagina: LoginPage, DashboardPage, BeheerPage
│       ├── index.css    Tailwind en eigen kleuren
│       └── main.tsx     Kiest de pagina op basis van de URL
└── tests/
    └── SmartEnvironment.Api.Tests/
        ├── Unit/          Unit testen (los, zonder server)
        ├── Integration/   HTTP-integratietesten en security testen
        └── TestApp.cs     Start de backend met een eigen test-database
```

Nieuwe onderdelen (bijvoorbeeld sensordata) krijgen in `backend` een eigen map, zoals `Sensors/`, en in `frontend/src/pages` een eigen pagina.

---

## Testen

De backend heeft automatische testen met **xUnit** in `tests/SmartEnvironment.Api.Tests`.

```powershell
dotnet test tests/SmartEnvironment.Api.Tests
```

De testen starten de backend zelf, met een **eigen tijdelijke database**. Je eigen `auth.db` en user-secrets worden niet gebruikt of aangepast. **Stop eerst de backend** (Ctrl+C), anders kan Windows de bestanden niet opnieuw bouwen.

| Map / bestand | Soort test | Wat wordt getest |
|---|---|---|
| `Unit/ValidatieTests.cs` | Unit test | Invoercontrole (`ApiFilters.Validate`), foutmeldingen, rollen |
| `Unit/ClassroomValidationTests.cs` | Unit test | Grenswaarden: verplichte velden, gelijke/omgekeerde grenzen, fysieke grenzen en niet-eindige getallen |
| `Unit/WarningEvaluatorTests.cs` | Unit test | Onder/boven/exact op de grens, ongeldige sensorwaarden en tijdstippen |
| `Integration/WarningMonitorTests.cs` | SQLite-integratietest | Bevestiging na één minuut, geen dubbele meldingen, herstel, bronfouten en grenzen per lokaal |
| `Integration/WarningEndpointsTests.cs` | HTTP-integratietest | Bevestigde meldingen, persoonlijke leesstatus, verwijderen, autorisatie en CSRF |
| `Integration/WeatherEndpointsTests.cs` | HTTP-integratietest | Echte WeatherService met een vaste Open-Meteo-testbron: waarden, toegang, bronfouten, ongeldige data en hergebruik van de cache |
| `Integration/AuthEndpointsTests.cs` | HTTP-integratietest | Inloggen, CSRF, `/me`, uitloggen |
| `Integration/UserEndpointsTests.cs` | HTTP-integratietest | Rolbeleid (401 / 403) en CRUD van accounts |
| `Integration/LockoutTests.cs` | Security test | Account geblokkeerd na 5 foute wachtwoorden |
| `Integration/RateLimitTests.cs` | Security test | Maximaal 20 login-verzoeken per minuut (429) |
| `TestApp.cs` | Hulpklasse | Start de backend met test-database en testaccounts |

Testnamen volgen `Methode_Scenario_Verwachting`, bijvoorbeeld `GetUsers_AlsDocent_Geeft403`.
Nieuwe testbestanden zet je **in** de map `tests/SmartEnvironment.Api.Tests` (bijvoorbeeld in `Unit/` of `Integration/`), anders worden ze niet meegebouwd.

Alleen de grenswaarden-, waarschuwingen- en weertesten uitvoeren:

```powershell
dotnet test tests/SmartEnvironment.Api.Tests --filter "FullyQualifiedName~Warning|FullyQualifiedName~WeatherEndpoints|FullyQualifiedName~ClassroomValidation|FullyQualifiedName~ClassroomManagement"
```

De HTTP-tests schakelen de sensorachtergrondtaken uit. De monitortests gebruiken een eigen SQLite-database in het geheugen, vaste sensorwaarden en een bestuurbare klok. Daardoor testen ze exact 59 en 60 seconden zonder echt te wachten of de sensor-API aan te roepen. De weertests vervangen alleen het HTTP-antwoord van Open-Meteo; de echte WeatherService en API verwerken dat antwoord. Ze vereisen geen internetverbinding en testen cachehergebruik, niet de exacte vervaltijd van vijftien minuten.

De compacte selectie richt zich op de kernscenario's voor grenswaarden, waarschuwingen en weerdata. De bestaande 100 gevallen zijn behouden. De bijdrage bevat nu 57 aanvullende gevallen: 2 grensvalidaties, 25 evaluatorgevallen, 9 monitorgevallen, 13 waarschuwing-API-gevallen en 8 weergevallen. De volledige run op 30 november 2026 slaagde: **157 uitgevoerd, 157 geslaagd, 0 mislukt, 0 overgeslagen**. Bewijs: `tests/SmartEnvironment.Api.Tests/TestResults/essential-tests.trx` (lokaal gegenereerd, niet in Git). Dit is backendbewijs; een volledige browser- of echte-sensortest valt hier niet onder.

Code coverage meten:

```powershell
dotnet test tests/SmartEnvironment.Api.Tests --collect:"XPlat Code Coverage"
```

Het resultaat staat daarna in de map `TestResults`.

---

## Samenwerken met Git

- Werk nooit direct op `master`. Maak een eigen branch:

```powershell
  git switch master
  git pull
  git switch -c JouwNaam-onderwerp
```

- Sla je werk op:

```powershell
  git add .
  git commit -m "Korte beschrijving"
  git push
```

- Klaar? Maak een **Pull Request** naar `master` en laat een groepsgenoot het nakijken.

---

## Deployment (Azure)

De app draait live op **Azure Container Apps**:
https://smartenv-app.thankfulforest-5e9148bc.swedencentral.azurecontainerapps.io

### Hoe werkt het?

```
push naar master
   │
   ▼
GitHub Actions (.github/workflows/ci-cd.yml)
   1. verify   → backend-testen + frontend bouwen
   2. publish  → Docker-image bouwen en naar Azure Container Registry sturen
   3. deploy   → Container App krijgt het nieuwe image
   │
   ▼
Azure Container App (smartenv-app) ──► Azure SQL Database (smartenvdb)
```

- **Eén container** voor backend en frontend. De `Dockerfile` bouwt eerst de React-frontend en zet die in `backend/wwwroot`. De backend serveert daarna zowel de API als de website.
- **Bij een Pull Request** draait alleen `verify` (testen). Pas na een merge naar `master` wordt er gedeployd.
- GitHub logt in bij Azure **zonder wachtwoord** via OIDC (een managed identity). In de repo staan alleen *Variables* (ID's), geen geheimen.

### Database: lokaal vs. live

| | Lokaal (je laptop) | Live (Azure) |
|---|---|---|
| Database | SQLite (`backend/auth.db`) | Azure SQL (gratis serverless) |
| Instelling | niets nodig | `Database__Provider=SqlServer` |
| Tabellen maken | migrations (`MigrateAsync`) | `EnsureCreated` bij de eerste start |
| Voorbeelddata | ja (Voorbeeldgebouw) | nee, leeg |

Zonder `Database__Provider` werkt alles zoals altijd met SQLite. Lokaal en in de testen verandert er dus niets.

De live data blijft bewaard bij herstart en nieuwe deploys, omdat die in Azure SQL staat en niet in de container.
De gratis database pauzeert als hij niet gebruikt wordt. Het eerste verzoek daarna kan 10–30 seconden duren.

### Azure-onderdelen (resource group `rg-smartenv-ali`, regio Sweden Central)

| Onderdeel | Naam | Doel |
|---|---|---|
| Container Registry | `acrsmartenvali` | Opslag van de Docker-images |
| Container Apps-omgeving | `cae-smartenv` | Omgeving waarin de app draait |
| Container App | `smartenv-app` | De app zelf |
| SQL Server + database | `sql-smartenv-ali` / `smartenvdb` | Live database |
| Managed identity | `id-smartenv` | App mag images ophalen (AcrPull) |
| Managed identity | `id-github-smartenv` | GitHub Actions mag pushen en deployen |

### Geheimen in Azure

Alle geheimen staan als **secret** in de Container App, nooit in Git:

| Secret | Gebruikt voor |
|---|---|
| `urbansense-key` | Urban Sense API-sleutel |
| `initial-password` | Wachtwoord van het eerste beheerdersaccount |
| `db-conn` | Verbinding met Azure SQL |

Bekijken welke secrets er zijn (zonder waarden):

```powershell
az containerapp secret list -g rg-smartenv-ali -n smartenv-app -o table
```

### Handige commando's

```powershell
# Status van de app
az containerapp revision list -g rg-smartenv-ali -n smartenv-app --query "[?properties.active].{naam:name, gezond:properties.healthState, status:properties.runningState}" -o table

# Logs bekijken
az containerapp logs show -g rg-smartenv-ali -n smartenv-app --type console --tail 40
```

### Lokaal de Docker-container testen

```powershell
docker build -t smart-environment .
docker run --rm -p 8080:8080 --env-file .env smart-environment
```

Open daarna http://localhost:8080. Het bestand `.env` staat in `.gitignore` en bevat je eigen instellingen (zie `Geheimen`).

### Bekende punten

- Na een nieuwe deploy moet je één keer opnieuw inloggen (de inlogsleutels staan nog in de container).
- Een sensor koppelt aan een lokaal via de lokaalnaam: **2.14** → rijswijk-01, **1.02** → rijswijk-02, **3.05** → rijswijk-03.

---

## Geheimen

Zet **nooit** wachtwoorden of API-keys in de code, in `appsettings.json` of in Git.
Gebruik `dotnet user-secrets` in de map `backend`, zoals bij het eerste account.

Voor de Urban Sense API (sensordata):

```powershell
dotnet user-secrets set "UrbanSense:BaseUrl" "https://urban-sense-api.azure-api.net/urban-sense"
dotnet user-secrets set "UrbanSense:ApiKey" "KEY-UIT-DE-MAIL-VAN-DE-DOCENT"
```

Voor Docker gebruik je een `.env`-bestand in de projectmap (staat in `.gitignore`):

```
ASPNETCORE_ENVIRONMENT=Development
Auth__InitialUser__Email=beheerder@test.nl
Auth__InitialUser__Password=KIES-EEN-WACHTWOORD
UrbanSense__ApiKey=KEY-UIT-DE-MAIL-VAN-DE-DOCENT
```

Live staan deze waarden als secrets in Azure (zie [Deployment](#deployment-azure)).

---

## Problemen oplossen

| Probleem | Oplossing |
|---|---|
| `npm.ps1 cannot be loaded because running scripts is disabled` | Eenmalig: `Set-ExecutionPolicy -Scope CurrentUser -ExecutionPolicy RemoteSigned`, of gebruik `npm.cmd` |
| Inloggen lukt niet (401) met het juiste wachtwoord | Controleer de user-secrets (stap 2), verwijder `auth.db` en start de backend opnieuw |
| Backend start niet: `table "AspNetUsers" already exists` | Je hebt een oude database van vóór de migrations. Maak eerst een back-up en werk het schema bij met behoud van accounts |
| `Port 5080 is already in use` | Er draait al een backend. Stop die met **Ctrl+C** of sluit de oude terminal |
| `/api/...` geeft 401 terwijl je ingelogd bent | Je hebt de link vanuit een andere site geopend. **Typ** het adres zelf in de adresbalk (de cookie is `SameSite=Strict`) |
| `dotnet ef` wordt niet herkend | Na `dotnet tool install --global dotnet-ef` de terminal sluiten en een nieuwe openen |
| `dotnet test` zegt `total: 0` of `No test is available` | Het testbestand staat buiten de map `tests/SmartEnvironment.Api.Tests`. Verplaats het naar `Unit/` of `Integration/` in die map |

## Waarschuwingen en grenswaarden

- In **Lokalen** stelt een **Beheerder** bij het toevoegen of wijzigen van ieder lokaal eigen onder- en bovengrenzen in. De velden staan van links naar rechts: temperatuur, luchtvochtigheid, luchtdruk. Docenten kunnen deze instellingen niet wijzigen.
- Beginwaarden voor nieuwe lokalen: temperatuur **19–23,5 °C**, luchtvochtigheid **40–70%**, luchtdruk **1008–1028 hPa**. Dit zijn aanpasbare projectinstellingen, geen vastgestelde gezondheidsnormen.
- Alleen een waarde **onder** de ondergrens of **boven** de bovengrens is een overschrijding. Gelijkheid veroorzaakt geen waarschuwing. De opgeslagen grenzen van het geselecteerde lokaal gelden voor waarschuwingen, grenslijnen en classificatie in de grafiek en CSV-export. De bestaande meetwaarden en lokaal/device-koppeling zijn niet aangepast.
- De backend controleert de gekoppelde sensoren elke 30 seconden zolang de server draait. Een grensoverschrijding wordt pas zichtbaar na verschillende metingen en minimaal één minuut observatie. Dezelfde aanhoudende afwijking veroorzaakt geen dubbele melding. Nieuwe normale metingen beëindigen intern het incident; een latere nieuwe afwijking kan een nieuwe melding veroorzaken.
- **Geen recente sensordata** (ouder dan 5 minuten) en **ongeldige meetwaarde/meettijdstip** zijn aparte regels. Een mislukte API-aanroep wordt als ophaalfout getoond en bewijst niet dat een sensor offline is.
- **Waarschuwingen** toont alleen **Ongelezen/Gelezen**, een lokaalfilter en de nieuwste meldingen eerst. Openen markeert een melding als gelezen; dit wordt per account in SQLite opgeslagen. Ongelezen meldingen hebben een blauwe achtergrond, stip en rand; gelezen meldingen hebben rustiger tekst. Er is geen knop om terug te zetten naar ongelezen. Gelezen betekent niet dat de afwijking is verdwenen.
- De lijst wordt elke 30 seconden opgehaald. Een mislukte sensorcontrole blijft zichtbaar, met het tijdstip van de laatste volledig geslaagde controle.
- `IWarningMeasurementSource` vormt het contract met de sensorintegratie. De huidige adapter hergebruikt de bestaande koppeling; deze wijziging beheert zelf geen lokaal/device-toewijzingen. Bij echte koppelingen hoeft alleen de adapter of gedeelde resolver te worden aangesloten. De waarschuwingenpagina en evaluatieregels hoeven niet te veranderen.
- Het contract gebruikt een stabiel lokaal-ID, device-ID, meettijdstip (UTC) en nullable temperatuur/vochtigheid/druk. Een null device-ID betekent expliciet niet gekoppeld: geen offline-alarm. Een gekoppeld device zonder meting betekent een ophaalfout. Ontbrekende kamers in het antwoord betekenen eveneens een ophaalfout. Bij wisselen van device blijft de oude melding met leesgeschiedenis bewaard; nieuwe meldingen krijgen een eigen incident. De bestaande sensordata-transformaties zijn ongewijzigd; waarschuwingen beoordelen de ruwe metingen uit de adapter.

De migration `AddLokaalGrenswaarden` neemt de eerdere algemene grenzen over voor alle bestaande lokalen. Daarna zijn deze grenzen onafhankelijk per lokaal; de oude algemene instellingen-API is verwijderd.

Na deze wijziging: stop de backend met **Ctrl+C** en voer opnieuw `dotnet run` uit in `backend`. De migrations voor waarschuwingen voegen de tabellen en bronidentificatie automatisch toe en behouden bestaande accounts en lokalen. Gebruik de bestaande Urban Sense-configuratie; zonder werkende sensor-API worden geen meetwaarden verzonnen.