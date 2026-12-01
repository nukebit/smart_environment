import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import SensordataPage from '../../../frontend/src/pages/SensordataPage';

// Onderdelen die niet bij deze pagina horen worden vervangen door simpele versies.
vi.mock('../components/AppHeader', () => ({ default: () => <header>header</header> }));
vi.mock('../components/WeatherValues', () => ({ default: () => null, weatherTime: () => '' }));
vi.mock('../hooks/useWeather', () => ({ useWeather: () => ({ weather: null, error: '' }) }));
vi.mock('../hooks/useDarkMode', () => ({ useDarkMode: () => [false, vi.fn()] }));

type Route = { status?: number; body?: unknown };

// Vervangt fetch: het langste passende pad wint, zodat /api/lokalen/actief niet bij /api/lokalen terechtkomt.
function mockFetch(routes: Record<string, Route>) {
  const paden = Object.keys(routes).sort((a, b) => b.length - a.length);
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
    const url = String(input);
    const pad = paden.find(p => url.startsWith(p));
    const route: Route = pad ? routes[pad] : { status: 404, body: null };
    return new Response(JSON.stringify(route.body ?? null), {
      status: route.status ?? 200,
      headers: { 'Content-Type': 'application/json' },
    });
  }));
}

const lokalen = [
  { id: 1, naam: 'Lokaal 2.14', gebouw: 'Gebouw A' },
  { id: 2, naam: 'Lokaal 1.02', gebouw: 'Gebouw B' },
];

// Standaard: ingelogd als beheerder, twee lokalen, geen live sensordata (dan gebruikt de pagina voorbeelddata).
const basis: Record<string, Route> = {
  '/api/auth/me': { body: { role: 'Beheerder', email: 'beheer@test.nl' } },
  '/api/lokalen/actief': { body: { lokaal: { id: 1 } } },
  '/api/lokalen': { body: lokalen },
  '/api/sensors/room-data': { status: 404, body: null },
};

const replace = vi.fn();

beforeEach(() => {
  replace.mockClear();
  // window.location.replace kan in jsdom niet echt navigeren, dus vervangen we het.
  Object.defineProperty(window, 'location', {
    value: { replace, assign: vi.fn(), href: 'http://localhost/' },
    writable: true,
  });
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

describe('SensordataPage', () => {
  it('stuurt een niet-ingelogde gebruiker naar de loginpagina', async () => {
    mockFetch({ ...basis, '/api/auth/me': { status: 401, body: null } });
    render(<SensordataPage />);
    await waitFor(() => expect(replace).toHaveBeenCalledWith('/login'));
  });

  it('toont een melding als er nog geen lokalen zijn', async () => {
    mockFetch({ ...basis, '/api/lokalen': { body: [] }, '/api/lokalen/actief': { body: { lokaal: null } } });
    render(<SensordataPage />);
    expect(await screen.findByText(/nog geen lokalen/i)).toBeInTheDocument();
  });

  it('start met het actieve lokaal en de temperatuurgrafiek', async () => {
    mockFetch(basis);
    render(<SensordataPage />);
    expect(await screen.findByRole('heading', { name: 'Temperatuurverloop' })).toBeInTheDocument();
    expect(screen.getByLabelText('Gebouw')).toHaveValue('Gebouw A');
    expect(screen.getByLabelText('Lokaal')).toHaveValue('Lokaal 2.14');
  });

  it('wisselt van grafiek als je een ander sensortype kiest', async () => {
    mockFetch(basis);
    const user = userEvent.setup();
    render(<SensordataPage />);
    await screen.findByRole('heading', { name: 'Temperatuurverloop' });
    await user.selectOptions(screen.getByDisplayValue('Temperatuur °C'), 'luchtvochtigheid');
    expect(await screen.findByRole('heading', { name: 'Luchtvochtigheidverloop' })).toBeInTheDocument();
  });

  it('past de periode aan als je een andere periode kiest', async () => {
    mockFetch(basis);
    const user = userEvent.setup();
    render(<SensordataPage />);
    await screen.findByRole('heading', { name: 'Temperatuurverloop' });
    await user.selectOptions(screen.getByDisplayValue('Afgelopen 3 maanden'), '24u');
    expect(await screen.findByText('Laatste 24 uur (uurgemiddelden)')).toBeInTheDocument();
  });

  it('toont het label "Live sensor" als er echte metingen binnenkomen', async () => {
    mockFetch({
      ...basis,
      '/api/sensors/room-data': {
        body: {
          deviceId: 'urban-sense-rijswijk-01',
          telemetry: [{ timestamp: new Date().toISOString(), temperature: 21.5, humidity: 50, pressure: 1015 }],
        },
      },
    });
    render(<SensordataPage />);
    expect(await screen.findByText('Live sensor: urban-sense-rijswijk-01')).toBeInTheDocument();
  });

  it('valt terug op voorbeelddata als de sensor-API niets teruggeeft', async () => {
    mockFetch(basis);
    render(<SensordataPage />);
    await screen.findByRole('heading', { name: 'Temperatuurverloop' });
    expect(screen.queryByText(/Live sensor/)).not.toBeInTheDocument();
  });

  it('zet alle filters terug met "Filters wissen"', async () => {
    mockFetch(basis);
    const user = userEvent.setup();
    render(<SensordataPage />);
    await screen.findByRole('heading', { name: 'Temperatuurverloop' });
    expect(screen.getByText('Standaard')).toBeInTheDocument();

    await user.selectOptions(screen.getByDisplayValue('Temperatuur °C'), 'luchtdruk');
    expect(await screen.findByText('1 actief')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /Filters wissen/ }));
    expect(await screen.findByRole('heading', { name: 'Temperatuurverloop' })).toBeInTheDocument();
    expect(screen.getByText('Standaard')).toBeInTheDocument();
  });

  it('exporteert de gegevens als CSV met de juiste kolommen', async () => {
    mockFetch(basis);
    const user = userEvent.setup();
    const createObjectURL = vi.fn((_obj: Blob | MediaSource) => 'blob:test');
    URL.createObjectURL = createObjectURL;
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});

    render(<SensordataPage />);
    await screen.findByRole('heading', { name: 'Temperatuurverloop' });
    await user.click(screen.getByRole('button', { name: /Data exporteren/ }));

    expect(createObjectURL).toHaveBeenCalledTimes(1);
    const blob = createObjectURL.mock.calls[0][0] as Blob;
    const tekst = await new Promise<string>(resolve => {
      const reader = new FileReader();
      reader.onload = () => resolve(String(reader.result));
      reader.readAsText(blob);
    });
    expect(tekst).toContain('Gebouw;Lokaal;Sensortype;Periode;Tijd_Datum;Waarde;Eenheid;Alarmgrens;Status');
    expect(tekst).toContain('Gebouw A;Lokaal 2.14;Temperatuur °C');
  });
});