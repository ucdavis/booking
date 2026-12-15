import {
  ArrowRightIcon,
  CalendarDaysIcon,
  ClockIcon,
  MapPinIcon,
  TagIcon,
  TrashIcon,
} from '@heroicons/react/24/outline';
import { createFileRoute, Link } from '@tanstack/react-router';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { CancelReservationDialog } from '@/features/reservations/CancelReservationDialog.tsx';
import {
  upcomingReservationsQueryOptions,
  upcomingReservationsKey,
  cancelReservation,
  cancellationErrorMessage,
  type UpcomingReservation,
} from '@/queries/reservations.ts';

export const Route = createFileRoute('/temp/reservations')({
  component: MyReservationsPage,
});

const dateFormatter = new Intl.DateTimeFormat('en-US', {
  day: 'numeric',
  month: 'long',
  weekday: 'long',
  year: 'numeric',
});

const timeFormatter = new Intl.DateTimeFormat('en-US', {
  hour: 'numeric',
  minute: '2-digit',
});

const reservationDateFormatter = new Intl.DateTimeFormat('en-US', {
  day: 'numeric',
  month: 'short',
});

function MyReservationsPage() {
  const upcomingHeadingRef = useRef<HTMLHeadingElement>(null);
  const reservationsQuery = useQuery(upcomingReservationsQueryOptions());
  const reservations = reservationsQuery.data ?? [];
  const [reservationToCancel, setReservationToCancel] =
    useState<UpcomingReservation | null>(null);
  const [cancellationMessage, setCancellationMessage] = useState('');
  const queryClient = useQueryClient();
  const cancellationMutation = useMutation({
    mutationFn: cancelReservation,
    onSuccess: async (_, id) => {
      const queryKey = upcomingReservationsKey;
      await queryClient.cancelQueries({ queryKey });
      queryClient.setQueriesData<UpcomingReservation[]>(
        { queryKey },
        (current) => current?.filter((reservation) => reservation.id !== id)
      );
      setReservationToCancel(null);
      setCancellationMessage('Your reservation has been canceled.');
      await queryClient.invalidateQueries({ queryKey });
    },
    retry: false,
  });

  return (
    <main className="content-container py-6 sm:py-10">
      <nav
        aria-label="Breadcrumb"
        className="mb-6 text-sm text-base-content/75"
      >
        <Link className="hover:text-primary hover:underline" to="/temp">
          Home
        </Link>{' '}
        <span aria-hidden="true">/</span>{' '}
        <span aria-current="page">My reservations</span>
      </nav>

      <div className="flex flex-wrap items-end justify-between gap-6 border-b border-base-300 pb-8">
        <div>
          <h1 className="text-3xl font-semibold tracking-tight text-primary sm:text-4xl">
            My reservations
          </h1>
          <p className="mt-3 max-w-2xl text-base leading-7 text-base-content/80">
            Manage your upcoming room, bench, and equipment reservations.
          </p>
        </div>
        <Link className="btn btn-primary" to="/temp/resources">
          Reserve a resource
        </Link>
      </div>

      {cancellationMessage && (
        <p className="mt-5 text-base-content/80" role="status">
          {cancellationMessage}
        </p>
      )}

      <section aria-labelledby="upcoming-heading" className="mt-8">
        <div className="flex flex-wrap items-baseline justify-between gap-3">
          <h2
            className="text-xl font-semibold text-primary"
            id="upcoming-heading"
            ref={upcomingHeadingRef}
            tabIndex={-1}
          >
            Upcoming
          </h2>
          {reservationsQuery.isSuccess && (
            <p className="text-sm text-base-content/75">
              {reservations.length} scheduled
            </p>
          )}
        </div>
        {reservationsQuery.isPending && (
          <p className="mt-4 text-base-content/75" role="status">
            Loading upcoming reservations…
          </p>
        )}
        {reservationsQuery.isError && (
          <div className="alert alert-soft alert-error mt-4" role="alert">
            <span>We could not load your upcoming reservations.</span>
            <button
              className="btn btn-sm"
              onClick={() => void reservationsQuery.refetch()}
              type="button"
            >
              Try again
            </button>
          </div>
        )}
        {reservationsQuery.isSuccess && reservations.length === 0 && (
          <p className="mt-4 text-base-content/75">
            You have no upcoming reservations.
          </p>
        )}
        <div className="mt-4 space-y-3">
          {reservations.map((reservation) => (
            <article
              className="rounded-sm border border-base-300 bg-base-200 p-5 sm:p-6 shadow-sm"
              key={reservation.id}
            >
              <div className="flex flex-wrap items-start justify-between gap-4">
                <div className="flex min-w-0 items-start gap-4">
                  <time
                    className="flex h-12 w-12 shrink-0 flex-col items-center justify-center rounded-md bg-primary/10 text-primary"
                    dateTime={reservation.start}
                  >
                    <span className="text-xs font-semibold uppercase">
                      {
                        reservationDateFormatter
                          .format(new Date(reservation.start))
                          .split(' ')[0]
                      }
                    </span>
                    <span className="text-lg font-bold leading-none">
                      {new Date(reservation.start).getDate()}
                    </span>
                  </time>
                  <div className="min-w-0">
                    <h3 className="text-lg font-semibold text-primary">
                      {reservation.resourceName}
                    </h3>
                    {reservation.purpose && (
                      <p className="mt-1 text-sm text-base-content/80">
                        {reservation.purpose}
                      </p>
                    )}
                  </div>
                </div>
                <span
                  className={`badge badge-soft badge-lg ${reservation.status === 'approved' ? 'badge-success' : 'badge-warning'}`}
                >
                  {reservation.status === 'approved' ? 'confirmed' : 'pending'}
                </span>
              </div>

              <dl className="mt-5 grid gap-4 border-t border-base-300 pt-5 text-sm sm:grid-cols-2 lg:grid-cols-4">
                <div className="flex items-start gap-2.5">
                  <CalendarDaysIcon
                    aria-hidden="true"
                    className="mt-0.5 h-4 w-4 shrink-0 text-base-content/55"
                  />
                  <div>
                    <dt className="text-sm font-normal text-base-content/75">
                      Date
                    </dt>
                    <dd className="mt-0.5 text-base font-normal text-base-content">
                      {dateFormatter.format(new Date(reservation.start))}
                    </dd>
                  </div>
                </div>
                <div className="flex items-start gap-2.5">
                  <ClockIcon
                    aria-hidden="true"
                    className="mt-0.5 h-4 w-4 shrink-0 text-base-content/55"
                  />
                  <div>
                    <dt className="text-sm font-normal text-base-content/75">
                      Time
                    </dt>
                    <dd className="mt-0.5 text-base font-normal text-base-content">
                      {timeFormatter.format(new Date(reservation.start))}–
                      {timeFormatter.format(new Date(reservation.end))}
                    </dd>
                  </div>
                </div>
                <div className="flex items-start gap-2.5">
                  <MapPinIcon
                    aria-hidden="true"
                    className="mt-0.5 h-4 w-4 shrink-0 text-base-content/55"
                  />
                  <div>
                    <dt className="text-sm font-normal text-base-content/75">
                      Building
                    </dt>
                    <dd className="mt-0.5 text-base font-normal text-base-content">
                      {reservation.building}
                    </dd>
                  </div>
                </div>
                <div className="flex items-start gap-2.5">
                  <TagIcon
                    aria-hidden="true"
                    className="mt-0.5 h-4 w-4 shrink-0 text-base-content/55"
                  />
                  <div>
                    <dt className="text-sm font-normal text-base-content/75">
                      Resource type
                    </dt>
                    <dd className="mt-0.5 capitalize text-base font-normal text-base-content">
                      {reservation.resourceKind}
                    </dd>
                  </div>
                </div>
              </dl>

              <div className="mt-5 flex flex-wrap justify-end gap-2 border-t border-base-300 pt-4">
                <button
                  aria-label="Cancel reservation"
                  className="btn btn-sm"
                  onClick={() => {
                    cancellationMutation.reset();
                    setCancellationMessage('');
                    setReservationToCancel(reservation);
                  }}
                  title="Cancel reservation"
                  type="button"
                >
                  <TrashIcon aria-hidden="true" className="h-4 w-4" />
                  Cancel reservation
                </button>
                <Link
                  className="btn btn-sm"
                  params={{ resourceId: String(reservation.resourceId) }}
                  to="/temp/resources/$resourceId"
                >
                  View resource
                  <ArrowRightIcon aria-hidden="true" className="h-4 w-4" />
                </Link>
              </div>
            </article>
          ))}
        </div>
      </section>

      <section
        aria-labelledby="past-heading"
        className="mt-10 flex flex-wrap items-center gap-4 rounded-sm border border-dashed border-base-300 bg-base-200 px-6 py-8"
      >
        <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-md bg-base-300/70 text-base-content/70">
          <ClockIcon aria-hidden="true" className="h-5 w-5" />
        </span>
        <div>
          <h2 className="text-lg font-semibold text-primary" id="past-heading">
            Past reservations
          </h2>
          <p className="mt-1 text-base-content/80">
            Your completed reservations will appear here.
          </p>
        </div>
      </section>
      {reservationToCancel && (
        <CancelReservationDialog
          errorMessage={
            cancellationMutation.isError
              ? cancellationErrorMessage(cancellationMutation.error)
              : null
          }
          isPending={cancellationMutation.isPending}
          key={reservationToCancel.id}
          onClose={() => setReservationToCancel(null)}
          onConfirm={() => cancellationMutation.mutate(reservationToCancel.id)}
          reservation={reservationToCancel}
          restoreFocusRef={upcomingHeadingRef}
        />
      )}
    </main>
  );
}
