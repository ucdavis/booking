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

export const upcomingReservationsKey = ['reservations', 'upcoming'] as const;

export const upcomingReservationsQueryOptions = (limit?: number) =>
  queryOptions({
    queryFn: ({ signal }) =>
      fetchJson<UpcomingReservation[]>(
        `/api/reservations/upcoming${limit === undefined ? '' : `?limit=${limit}`}`,
        { cache: 'no-store' },
        signal
      ),
    queryKey: [...upcomingReservationsKey, limit] as const,
    retry: (failureCount, error) =>
      !(
        error instanceof HttpError &&
        error.status >= 400 &&
        error.status < 500
      ) && failureCount < 2,
  });

export const cancelReservation = (id: number) =>
  fetchJson<void>(`/api/reservations/${id}/cancel`, { method: 'POST' });

export function cancellationErrorMessage(error: unknown): string {
  if (error instanceof HttpError) {
    if (error.status === 404) {
      return 'This reservation could not be found. Refresh your reservations.';
    }
    if (error.status === 409) {
      return 'This reservation changed or can no longer be canceled. Refresh your reservations and try again.';
    }
    if (error.status === 403) {
      return 'Your account could not be verified. Sign in again and retry.';
    }
  }
  return 'We could not cancel your reservation. Please try again.';
}
