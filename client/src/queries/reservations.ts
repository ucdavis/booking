import { queryOptions } from '@tanstack/react-query';
import { fetchJson, HttpError } from '@/lib/api.ts';

export type UpcomingReservation = {
  building: string;
  end: string;
  id: number;
  purpose: string | null;
  resourceId: number;
  resourceKind: string;
  resourceName: string;
  start: string;
  status: 'approved' | 'pending';
};

export const upcomingReservationsQueryOptions = () =>
  queryOptions({
    queryFn: ({ signal }) =>
      fetchJson<UpcomingReservation[]>(
        '/api/reservations/upcoming',
        { cache: 'no-store' },
        signal
      ),
    queryKey: ['reservations', 'upcoming'] as const,
    retry: (failureCount, error) =>
      !(
        error instanceof HttpError &&
        error.status >= 400 &&
        error.status < 500
      ) && failureCount < 2,
  });
