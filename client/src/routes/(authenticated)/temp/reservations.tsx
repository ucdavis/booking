import { ClockIcon } from '@heroicons/react/24/outline';
import { useQuery } from '@tanstack/react-query';
import { createFileRoute, Link } from '@tanstack/react-router';
import { groupReservations } from '@/features/reservations/catalog.ts';
import { ReservationCard } from '@/features/reservations/ReservationCard.tsx';
import { QueryFeedback } from '@/features/reservations/QueryFeedback.tsx';
import { myReservationsQueryOptions } from '@/queries/catalog.ts';
import { useUser } from '@/shared/auth/UserContext.tsx';

export const Route = createFileRoute('/(authenticated)/temp/reservations')({
  component: MyReservationsPage,
});

function MyReservationsPage() {
  const user = useUser();
  const query = useQuery(myReservationsQueryOptions(user.iamId ?? user.id));
  const { history, upcoming } = groupReservations(query.data ?? []);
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
      <QueryFeedback
        error={query.isError}
        loading={query.isPending}
        retry={query.refetch}
      />
      {query.isSuccess && (
        <>
          <section aria-labelledby="upcoming-heading" className="mt-8">
            <div className="flex flex-wrap items-baseline justify-between gap-3">
              <h2
                className="text-xl font-semibold text-primary"
                id="upcoming-heading"
              >
                Upcoming
              </h2>
              <p className="text-sm text-base-content/75">
                {upcoming.length} scheduled
              </p>
            </div>
            <div className="mt-4 space-y-3">
              {upcoming.map((reservation) => (
                <ReservationCard
                  key={reservation.id}
                  reservation={reservation}
                />
              ))}
              {!upcoming.length && (
                <p className="rounded-sm border border-dashed border-base-300 bg-base-200 px-6 py-8">
                  You have no upcoming reservations.
                </p>
              )}
            </div>
          </section>
          <section aria-labelledby="past-heading" className="mt-10">
            <div className="flex items-center gap-3">
              <ClockIcon
                aria-hidden="true"
                className="h-5 w-5 text-base-content/60"
              />
              <h2
                className="text-lg font-semibold text-primary"
                id="past-heading"
              >
                Reservation history
              </h2>
            </div>
            <div className="mt-4 space-y-3">
              {history.map((reservation) => (
                <ReservationCard
                  key={reservation.id}
                  reservation={reservation}
                />
              ))}
              {!history.length && (
                <p className="rounded-sm border border-dashed border-base-300 bg-base-200 px-6 py-8">
                  Your past, cancelled, and rejected reservations will appear
                  here.
                </p>
              )}
            </div>
          </section>
        </>
      )}
    </main>
  );
}
