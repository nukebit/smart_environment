import { api } from '../lib/api';
import { useEffect, useState } from 'react';
import {
  Bell,
  ChartNoAxesCombined,
  Building2,
  Settings,
  ArrowUpRight,
  ArrowRight,
  ChevronDown,
  ChevronRight,
  ChevronLeft,
  DoorOpen,
  MapPin,
  Check,
} from 'lucide-react';
import AppHeader from '../components/AppHeader';
import WeatherValues, { weatherTime } from '../components/WeatherValues';
import { useWeather, type WeatherReading } from '../hooks/useWeather';
import { useDarkMode } from '../hooks/useDarkMode';
import type { Lokaal, LokaalKeuze } from '../types/lokalen';

type BinnenMeting = Pick<WeatherReading, 'temperature' | 'humidity' | 'pressure'> & { timestamp: string };
type DashboardWarning = {
  id: number;
  lokaalId: number;
  room: string;
  building: string;
  kind: string;
  title: string;
  advice: string;
  measuredAt: string;
  createdAt: string;
  isRead: boolean;
};
type DashboardVoorkeur = {
  lokaal: Lokaal | null;
  meting: WeatherReading | null;
  melding: string;
};

export default function DashboardPage() {
  const [warnings, setWarnings] = useState<DashboardWarning[] | null>(null);
  const [warningsError, setWarningsError] = useState('');
  const [email, setEmail] = useState('');
  const { weather, error: weatherError } = useWeather(Boolean(email));
  const [role, setRole] = useState('');
  const [error, setError] = useState('');
  const [darkMode, toggleDarkMode] = useDarkMode(); // Wordt onthouden tussen pagina's.
  const [activePage, setActivePage] = useState('Dashboard');
  const [lokalen, setLokalen] = useState<Lokaal[] | null>(null);
  const [lokaalDropdownOpen, setLokaalDropdownOpen] = useState(false);
  const [geselecteerdGebouwId, setGeselecteerdGebouwId] = useState<number | null>(null);
  const [lokalenError, setLokalenError] = useState('');
  const [geselecteerdLokaal, setGeselecteerdLokaal] = useState<Lokaal | null>(() => {
    try {
      const opgeslagenLokaal = sessionStorage.getItem('dashboardGeselecteerdLokaal');
      return opgeslagenLokaal ? JSON.parse(opgeslagenLokaal) as Lokaal : null;
    } catch {
      return null;
    }
  });
  const [voorkeur, setVoorkeur] = useState<DashboardVoorkeur>({
    lokaal: null, meting: null, melding: 'Voorkeurslokaal laden…',
  });
  // Binnenmetingen van het lokaal dat op het dashboard wordt getoond.
  const [binnenmeting, setBinnenmeting] = useState<WeatherReading | null>(null);
  const [binnenmetingMelding, setBinnenmetingMelding] = useState('Binnenmetingen laden…');

  useEffect(() => {
    if (!role) return;
    let controller: AbortController | undefined;

    async function laadVoorkeur() {
      controller?.abort();
      controller = new AbortController();
      const { signal } = controller;
      let lokaal: Lokaal | null = null;

      try {
        const keuze = await api<LokaalKeuze>('/api/lokalen/actief', 'GET', undefined, signal);
        if (signal.aborted) return;
        lokaal = keuze.lokaal;
        setVoorkeur({
          lokaal, meting: null, melding: lokaal ? 'Binnenmetingen laden…' : 'Kies een voorkeurslokaal op Lokalen.',
        });
        if (!lokaal) return;

        const naam = lokaal.naam.replace(/^Lokaal\s+/i, '');
        const { latest } = await api<{ latest: BinnenMeting | null }>(
          `/api/sensors/room-data?room=${encodeURIComponent(naam)}&limit=1`, 'GET', undefined, signal,
        );
        if (signal.aborted) return;

        if (latest && [latest.temperature, latest.humidity, latest.pressure].every(Number.isFinite)) {
          const { timestamp, ...waarden } = latest;
          setVoorkeur({ lokaal, meting: { ...waarden, time: timestamp, windSpeed: 0 }, melding: '' });
        } else {
          setVoorkeur({ lokaal, meting: null, melding: 'Geen binnenmetingen beschikbaar.' });
        }
      } catch {
        if (!signal.aborted) {
          setVoorkeur({
            lokaal, meting: null, melding: lokaal ? 'Binnenmetingen laden mislukt.' : 'Voorkeurslokaal laden mislukt.',
          });
        }
      }
    }

    function herlaadBijTerugkeer(event: PageTransitionEvent) {
      if (event.persisted) void laadVoorkeur();
    }

    void laadVoorkeur();
    window.addEventListener('pageshow', herlaadBijTerugkeer);
    return () => {
      controller?.abort();
      window.removeEventListener('pageshow', herlaadBijTerugkeer);
    };
  }, [role]);

  // Laad binnenmetingen van het geselecteerde lokaal.
  useEffect(() => {
  if (!role || !geselecteerdLokaal) return;

  const controller = new AbortController();

  async function laadBinnenmetingen() {
    setBinnenmeting(null);
    setBinnenmetingMelding('Binnenmetingen laden…');

    try {
      const naam = geselecteerdLokaal!.naam.replace(/^Lokaal\s+/i, '');

      const { latest } = await api<{ latest: BinnenMeting | null }>(
        `/api/sensors/room-data?room=${encodeURIComponent(naam)}&limit=1`,
        'GET',
        undefined,
        controller.signal
      );

      if (controller.signal.aborted) return;

      if (latest && [latest.temperature, latest.humidity, latest.pressure].every(Number.isFinite)) {
        const { timestamp, ...waarden } = latest;

        setBinnenmeting({
          ...waarden,
          time: timestamp,
          windSpeed: 0
        });

        setBinnenmetingMelding('');
      } else {
        setBinnenmetingMelding('Geen binnenmetingen beschikbaar.');
      }
    } catch {
      if (!controller.signal.aborted) {
        setBinnenmeting(null);
        setBinnenmetingMelding('Binnenmetingen laden mislukt.');
      }
    }
  }

  void laadBinnenmetingen();

  return () => controller.abort();
  }, [role, geselecteerdLokaal]);

  // Haal waarschuwingen op en vernieuw ze iedere 30 seconden.
  useEffect(() => {
  if (!role) return;

  const controller = new AbortController();
  let timer: ReturnType<typeof setTimeout>;

  async function refresh() {
    try {
      const response = await api<{ items: DashboardWarning[] }>(
        '/api/warnings',
        'GET',
        undefined,
        controller.signal
      );

      if (!controller.signal.aborted) {
        setWarnings(response.items);
        setWarningsError('');
      }
    } catch {
      if (!controller.signal.aborted) {
        setWarningsError('Waarschuwingen ophalen mislukt.');
      }
    } finally {
      if (!controller.signal.aborted) {
        timer = setTimeout(refresh, 30000);
      }
    }
  }

  void refresh();

  return () => {
    controller.abort();
    clearTimeout(timer);
  };
  }, [role]);

  // Controleer of de gebruiker is ingelogd.
  useEffect(() => {
    fetch('/api/auth/me', {
      credentials: 'include',
      cache: 'no-store',
    })
      .then(async response => {
        if (response.status === 401) {
          window.location.replace('/login');
          return;
        }

        if (!response.ok) throw new Error();

        const user = await response.json();
        setEmail(user.email);
        setRole(user.role);
      })
      .catch(() =>
        setError('Sessie controleren mislukt. Vernieuw de pagina.')
      );
  }, []);

  // De lokalenkaart gebruikt hetzelfde overzicht als de lokalenpagina.
  useEffect(() => {
    if (!role) return;
    const controller = new AbortController();

    Promise.all([
      fetch('/api/lokalen', { credentials: 'include', cache: 'no-store', signal: controller.signal }),
      fetch('/api/gebouwen', { credentials: 'include', cache: 'no-store', signal: controller.signal }),
    ])
      .then(async ([lokalenResponse, gebouwenResponse]) => {
        if (lokalenResponse.status === 401 || gebouwenResponse.status === 401) {
          window.location.replace('/login');
          return;
        }
        if (!lokalenResponse.ok || !gebouwenResponse.ok) throw new Error();
        setLokalen(await lokalenResponse.json());
      })
      .catch(() => {
        if (!controller.signal.aborted) setLokalenError('Lokalen laden mislukt. Open het overzicht om opnieuw te proberen.');
      });

    return () => controller.abort();
  }, [role]);

  // Open de gekozen pagina vanuit een dashboardkaart.
  function handleNavigation(page: string, vanuitKaart = false) {
    if (page === 'Lokalen') {
      window.location.assign('/lokalen');
      return;
    }
    if (page === 'Waarschuwingen') {
      if (vanuitKaart && actiefLokaal) {
        window.location.assign(
          `/waarschuwingen?lokaalId=${actiefLokaal.id}`
        );
      } else {
        window.location.assign('/waarschuwingen');
      }
      return;
    }
    if (page === 'Beheer') {
      window.location.assign('/beheer');
      return;
    }
    if (page === 'Sensordata') {
      window.location.assign('/sensordata');
      return;
    }
    setActivePage(page);
  }

  const isBeheerder = role === 'Beheerder';

  // Haal de unieke gebouwen uit de lokalenlijst.
  const gebouwen = Array.from(
    new Map(
      (lokalen ?? []).map(lokaal => [
        lokaal.gebouwId,
        { id: lokaal.gebouwId, naam: lokaal.gebouw }
      ] as const)
    ).values()
  ).sort((a, b) => a.naam.localeCompare(b.naam, 'nl'));

  // Toon alleen lokalen van het gekozen gebouw.
  const gefilterdeLokalen = (lokalen ?? [])
    .filter(lokaal => lokaal.gebouwId === geselecteerdGebouwId)
    .sort((a, b) =>
      a.naam.localeCompare(b.naam, 'nl', { numeric: true })
    );

  // Selecteer tijdelijk een lokaal zonder de voorkeur te wijzigen.
    function kiesLokaal(lokaal: Lokaal) {
    setGeselecteerdLokaal(lokaal);
    sessionStorage.setItem('dashboardGeselecteerdLokaal', JSON.stringify(lokaal));

    setLokaalDropdownOpen(false);
    setGeselecteerdGebouwId(null);
  }

  // Gebruik de tijdelijke selectie, anders het opgeslagen voorkeurslokaal.
  const actiefLokaal = geselecteerdLokaal ?? voorkeur.lokaal;

  // Toon maximaal 3 nieuwste waarschuwingen van het actieve lokaal.
  const lokaalWaarschuwingen = (warnings ?? [])
  .filter(warning => warning.lokaalId === actiefLokaal?.id)
  .sort((a, b) =>
    new Date(b.measuredAt).getTime() - new Date(a.measuredAt).getTime()
  )
  .slice(0, 3);

  // Toon de metingen van de tijdelijke selectie, anders die van de voorkeur.
  const getoondeMeting = geselecteerdLokaal
    ? binnenmeting
    : voorkeur.meting;

  const getoondeMelding = geselecteerdLokaal
    ? binnenmetingMelding
    : voorkeur.melding;

  const kaarten = [
    {
      titel: 'Sensordata',
      beschrijving: actiefLokaal
      ? `${geselecteerdLokaal ? 'Geselecteerd lokaal' : 'Voorkeurslokaal'} ${actiefLokaal.naam} · ${actiefLokaal.gebouw}`
      : 'Bekijk klimaatmetingen per lokaal',
      detail: (
        <div className="space-y-2">
          <div className="flex items-center gap-2 rounded-lg border border-slate-200 bg-slate-50 px-3 py-2.5 dark:border-slate-600 dark:bg-slate-900/40">
            <p className="w-11 shrink-0 text-xs font-semibold text-slate-700 dark:text-slate-200">Buiten</p>
            <div className="min-w-0 flex-1 border-l border-slate-200 pl-2 dark:border-slate-600">
              {weather ? <WeatherValues weather={weather} /> : <p role="status" className="text-sm text-slate-500 dark:text-slate-400">{weatherError || 'Weergegevens laden…'}</p>}
            </div>
          </div>
          <div className="flex items-center gap-2 rounded-lg border border-slate-200 bg-slate-50 px-3 py-2.5 dark:border-slate-600 dark:bg-slate-900/40">
            <p className="w-11 shrink-0 text-xs font-semibold text-slate-700 dark:text-slate-200">Binnen</p>
            <div className="min-w-0 flex-1 border-l border-slate-200 pl-2 dark:border-slate-600">
              {getoondeMeting ? (
                  <>
                    <WeatherValues weather={getoondeMeting} />
                    <time
                      dateTime={getoondeMeting.time}
                      className="mt-1 block text-xs text-slate-500 dark:text-slate-400"
                    >
                      {new Date(getoondeMeting.time).toLocaleString('nl-NL', {
                        timeZone: 'Europe/Amsterdam',
                        dateStyle: 'short',
                        timeStyle: 'short'
                      })}
                    </time>
                  </>
                ) : (
                  <p role="status" className="text-sm text-slate-500 dark:text-slate-400">
                    {getoondeMelding}
                  </p>
              )}
            </div>
          </div>
          <p className="text-xs text-slate-500 dark:text-slate-400">
            <a href="https://open-meteo.com/" target="_blank" rel="noreferrer" className="hover:underline">Open-Meteo</a> · Den Haag{weather && ' · ' + weatherTime(weather.time)}
          </p>
        </div>
      ),
      icon: ChartNoAxesCombined,
      kleur: 'emerald',
      pagina: 'Sensordata',
    },
    {
      titel: 'Lokalenoverzicht',
      beschrijving: isBeheerder ? 'Beheer gebouwen en lokalen' : 'Bekijk alle lokalen',
      detail: (
      <div className="space-y-3 text-slate-900 dark:text-white">

        {/* HUIDIG GESELECTEERD LOKAAL */}
        <div className="rounded-lg border-l-2 border-blue-600 bg-slate-50 p-3 dark:bg-slate-900/60">
          <p className="text-xs text-slate-500 dark:text-slate-400">
            Huidig geselecteerd lokaal
          </p>

          {actiefLokaal ? (
            <>
              <div className="mt-2 flex items-center gap-2 font-semibold">
                <MapPin size={17} className="text-emerald-600" />
                {actiefLokaal.naam}
              </div>

              <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
                {actiefLokaal.gebouw}
              </p>
            </>
          ) : (
            <p className="mt-2 text-sm">
              Geen lokaal geselecteerd
            </p>
          )}
        </div>

        {/* KNOP OM DROPDOWN TE OPENEN */}
        <button
          type="button"
          disabled={lokalen === null}
          onClick={() => {
            setLokaalDropdownOpen(!lokaalDropdownOpen);
            setGeselecteerdGebouwId(null);
          }}
          aria-expanded={lokaalDropdownOpen}
          className="flex w-full cursor-pointer items-center justify-between rounded-lg border border-slate-300 bg-white px-3 py-3 text-sm font-medium transition hover:bg-slate-50 disabled:opacity-50 dark:border-slate-600 dark:bg-slate-800 dark:hover:bg-slate-700"
        >
          <span className="flex items-center gap-2">
            <DoorOpen size={17} />
            Lokaal kiezen
          </span>

          <ChevronDown
            size={17}
            className={`transition-transform ${
              lokaalDropdownOpen ? 'rotate-180' : ''
            }`}
          />
        </button>

        {/* DROPDOWN MET GEBOUWEN EN LOKALEN */}
        {lokaalDropdownOpen && (
          <div className="rounded-lg border border-slate-200 bg-white p-2 shadow-sm dark:border-slate-600 dark:bg-slate-800">

            {geselecteerdGebouwId === null ? (
              <>
                <p className="px-2 py-2 text-xs font-semibold uppercase text-slate-500 dark:text-slate-400">
                  Selecteer een gebouw
                </p>

                {gebouwen.map(gebouw => (
                  <button
                    key={gebouw.id}
                    type="button"
                    onClick={() => setGeselecteerdGebouwId(gebouw.id)}
                    className="flex w-full cursor-pointer items-center justify-between rounded-md px-3 py-3 text-left text-sm hover:bg-slate-100 dark:hover:bg-slate-700"
                  >
                    <span className="flex items-center gap-2">
                      <Building2 size={17} />
                      {gebouw.naam}
                    </span>

                    <ChevronRight size={16} />
                  </button>
                ))}

                {gebouwen.length === 0 && (
                  <p className="px-3 py-2 text-sm text-slate-500">
                    Geen gebouwen beschikbaar.
                  </p>
                )}
              </>
            ) : (
              <>
                {/* TERUG NAAR GEBOUWEN */}
                <button
                  type="button"
                  onClick={() => setGeselecteerdGebouwId(null)}
                  className="flex cursor-pointer items-center gap-2 px-2 py-2 text-sm font-semibold hover:text-emerald-600"
                >
                  <ChevronLeft size={17} />
                  {gebouwen.find(g => g.id === geselecteerdGebouwId)?.naam}
                </button>

                <div className="my-2 border-t border-slate-200 dark:border-slate-600" />

                {/* LOKALEN VAN HET GEKOZEN GEBOUW */}
                {gefilterdeLokalen.map(lokaal => (
                  <button
                    key={lokaal.id}
                    type="button"
                    onClick={() => void kiesLokaal(lokaal)}
                    className="flex w-full cursor-pointer items-center justify-between rounded-md px-3 py-3 text-left text-sm hover:bg-slate-100 disabled:opacity-50 dark:hover:bg-slate-700"
                  >
                    <span className="flex items-center gap-2">
                      <DoorOpen size={16} />
                      {lokaal.naam}
                    </span>

                    {actiefLokaal?.id === lokaal.id && (
                      <Check size={17} className="text-emerald-600" />
                    )}
                  </button>
                ))}

                {gefilterdeLokalen.length === 0 && (
                  <p className="px-3 py-2 text-sm text-slate-500">
                    Geen lokalen beschikbaar in dit gebouw.
                  </p>
                )}
              </>
            )}
          </div>
        )}

        {lokalenError && (
          <p role="alert" className="text-xs text-red-600">
            {lokalenError}
          </p>
        )}
      </div>
    ),
      icon: Building2,
      kleur: 'blue',
      pagina: 'Lokalen',
    },
    {
      titel: 'Waarschuwingen',
      beschrijving: 'Meldingen die aandacht vereisen',
      detail: (
      <div className="rounded-lg border-l-2 border-amber-500 bg-slate-50 p-3 text-slate-900 dark:bg-slate-900/60 dark:text-slate-100">

        {warningsError ? (
          <p className="text-xs text-red-600">{warningsError}</p>
        ) : warnings === null || !actiefLokaal ? (
          <p className="text-xs text-slate-500">
            {warnings === null ? 'Waarschuwingen laden…' : 'Geen lokaal geselecteerd.'}
          </p>
        ) : lokaalWaarschuwingen.length === 0 ? (
          <p className="text-xs text-slate-500 dark:text-slate-400">
            Geen waarschuwingen voor dit lokaal.
          </p>
        ) : (
          <div className="divide-y divide-slate-200 dark:divide-slate-700">
            {lokaalWaarschuwingen.map(warning => (
              <div key={warning.id} className="py-2 first:pt-0 last:pb-0">

                {/* Titel en meettijd */}
                <div className="flex items-center justify-between gap-2">
                  <p className="min-w-0 truncate text-xs font-semibold">
                    {warning.title}
                  </p>

                  <time
                    dateTime={warning.measuredAt}
                    className="shrink-0 text-[11px] text-slate-500 dark:text-slate-400"
                  >
                    {new Date(warning.measuredAt).toLocaleTimeString('nl-NL', {
                      timeZone: 'Europe/Amsterdam',
                      hour: '2-digit',
                      minute: '2-digit'
                    })}
                  </time>
                </div>

                {/* Gebouw, lokaal en advies naast elkaar */}
                <div className="mt-1 flex items-center gap-2 text-[11px]">
                  <span className="shrink-0 text-slate-500 dark:text-slate-400">
                    {warning.building} · {warning.room}
                  </span>

                  <span className="min-w-0 truncate" title={warning.advice}>
                    <span className="font-semibold">Advies:</span> {warning.advice}
                  </span>
                </div>

              </div>
            ))}
          </div>
        )}
      </div>
      ),

      icon: Bell,
      kleur: 'amber',
      pagina: 'Waarschuwingen',
    },
    {
      titel: 'Beheer',
      beschrijving: 'Beheer de Smart Environment omgeving',
      detail: (
        <div className="rounded-lg border-l-2 border-green-600 bg-slate-50 p-3 text-slate-900 dark:bg-slate-900/60 dark:text-slate-100">
          <p className="font-semibold">
            Accounts beheren
          </p>
          <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
            Docenten- en beheerdersaccounts
          </p>
        </div>
      ),

      icon: Settings,
      kleur: 'green',
      pagina: 'Beheer',
    },
  ];

  // Accountbeheer is alleen zichtbaar voor beheerders; het lokalenoverzicht is voor iedereen.
  const zichtbareKaarten = kaarten.filter(
    kaart => isBeheerder || kaart.pagina !== 'Beheer'
  );

  const iconKleuren: Record<string, string> = {
    emerald: 'bg-emerald-100 text-emerald-700',
    blue: 'bg-blue-100 text-blue-700',
    amber: 'bg-amber-100 text-amber-700',
    green: 'bg-green-100 text-green-700',
  };

  // Toon geen dashboard zolang de sessie niet is gecontroleerd.
  if (!email) {
    return (
      <main className="p-6">
        {error ? (
          <p role="alert" className="text-red-600">{error}</p>
        ) : (
          <p role="status">Sessie controleren…</p>
        )}
      </main>
    );
  }

  return (
    <div className={darkMode ? 'min-h-screen bg-slate-900 text-white' : 'min-h-screen bg-slate-50 text-slate-900'}>

      {/* NAVIGATIEBALK (gedeeld met de Beheer-pagina, zie AppHeader.tsx) */}
      <AppHeader
        activePage={activePage}
        role={role}
        darkMode={darkMode}
        onToggleDarkMode={toggleDarkMode}
        onNavigate={handleNavigation}
      />

      {/* DASHBOARDINHOUD */}
      <main className="mx-auto max-w-7xl px-5 py-10">

        {/* WELKOMST */}
        <section className="mb-10">
          <p className="mb-2 text-xs font-bold uppercase tracking-wider text-emerald-700">
            Smart Environment
          </p>

          <div className="flex flex-wrap items-end justify-between gap-4">
            <div>
              <h1 className="text-3xl font-semibold">
                Welkom terug
              </h1>
              <p className={`mt-2 text-sm ${darkMode ? 'text-slate-300' : 'text-slate-500'}`}>
                Kies een onderdeel om het binnenklimaat van je school te bekijken.
              </p>
              <p className="mt-2 text-xs text-slate-500">
                Ingelogd als {email}{role && ` · ${role}`}
              </p>
            </div>

          </div>
        </section>

        {/* SNEL NAAR */}
        <section>
          <div className="mb-5 flex items-end justify-between">
            <div>
              <h2 className="text-xl font-semibold">Snel naar</h2>
              <p className={`mt-1 text-sm ${darkMode ? 'text-slate-300' : 'text-slate-500'}`}>
                Alle onderdelen van je Smart Environment dashboard
              </p>
            </div>
            <span className="hidden items-center gap-2 text-xs sm:flex">
              <span className="h-2 w-2 rounded-full bg-green-500" />
              Systeemstatus: demo
            </span>
          </div>

          {/* DASHBOARDKAARTEN */}
          <div className="grid grid-cols-1 gap-5 md:grid-cols-2">
            {zichtbareKaarten.map(kaart => {
              const Icon = kaart.icon;

              return (
                <article
                  key={kaart.titel}
                  className={`flex flex-col rounded-xl border p-6 shadow-sm transition hover:shadow-md ${
                    darkMode
                      ? 'border-slate-700 bg-slate-800'
                      : 'border-slate-200 bg-white'
                  }`}
                >
                  <div className="mb-6 flex items-center justify-between">
                    <div className={`rounded-xl p-3 ${iconKleuren[kaart.kleur]}`}>
                      <Icon size={22} />
                    </div>

                    <button
                      type="button"
                      onClick={() => handleNavigation(kaart.pagina, true)}
                      aria-label={`Ga naar ${kaart.titel}`}
                      className="flex cursor-pointer rounded-md p-2 text-slate-400 transition hover:bg-slate-700/20 hover:text-emerald-500 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-emerald-500"
                      >
                      <ArrowUpRight size={19} />
                    </button>
                  </div>

                  <h3 className="mb-2 text-lg font-semibold">
                    {kaart.titel}
                  </h3>

                  <p className={`mb-5 text-sm ${darkMode ? 'text-slate-300' : 'text-slate-500'}`}>
                    {kaart.beschrijving}
                  </p>

                  <div className="mb-5 text-slate-900">
                    {kaart.detail}
                  </div>

                  <button
                    onClick={() => handleNavigation(kaart.pagina, true)}
                    className="mt-auto flex cursor-pointer items-center gap-2 self-start text-sm font-semibold text-emerald-700 hover:underline"
                  >
                    {kaart.pagina === 'Lokalen' ? (isBeheerder ? 'Lokalen beheren' : 'Lokalen bekijken') : 'Bekijk'} <ArrowRight size={16} />
                  </button>
                </article>
              );
            })}
          </div>
        </section>

        {error && (
          <p role="alert" className="mt-6 text-red-600">
            {error}
          </p>
        )}
      </main>
    </div>
  );
}
