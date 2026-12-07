import { queryOptions } from '@tanstack/react-query';
import type {
  Catalog,
  Reservation,
  Resource,
} from '@/features/reservations/catalog.ts';
import { fetchJson, HttpError } from '@/lib/api.ts';

const retry = (failureCount: number, error: Error) =>
  !(error instanceof HttpError && error.status >= 400 && error.status < 500) &&
  failureCount < 2;

export const catalogQueryOptions = () =>
  queryOptions({
    queryFn: ({ signal }) =>
      fetchJson<Catalog>('/api/catalog', { cache: 'no-store' }, signal),
    queryKey: ['catalog'] as const,
    retry,
  });

export const catalogResourceQueryOptions = (id: string) =>
  queryOptions({
    queryFn: ({ signal }) =>
      fetchJson<Resource>(
        `/api/catalog/resources/${encodeURIComponent(id)}`,
        { cache: 'no-store' },
        signal
      ),
    queryKey: ['catalog', 'resources', id] as const,
    retry,
  });

// Personal data is isolated by effective identity, including during emulation.
export const myReservationsQueryOptions = (identity: string) =>
  queryOptions({
    queryFn: ({ signal }) =>
      fetchJson<Reservation[]>(
        '/api/reservations/mine',
        { cache: 'no-store' },
        signal
      ),
    queryKey: ['reservations', 'mine', identity] as const,
    retry,
  });
