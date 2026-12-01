import '@testing-library/jest-dom/vitest';
import { afterEach } from 'vitest';
import { cleanup } from '@testing-library/react';

// Ruim na elke test de gerenderde pagina op.
afterEach(() => cleanup());