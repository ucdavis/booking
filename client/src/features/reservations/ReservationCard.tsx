import {
  ArrowRightIcon,
  CalendarDaysIcon,
  ClockIcon,
  MapPinIcon,
  TagIcon,
  TrashIcon,
} from '@heroicons/react/24/outline';
import { Link } from '@tanstack/react-router';
import {
  type Reservation,
  reservationDate,
  reservationStatusLabels,
} from './catalog.ts';

export function ReservationCard({ reservation }: { reservation: Reservation }) {
  const dateOptions: Intl.DateTimeFormatOptions = {
    day: 'numeric',
    month: 'long',
    year: 'numeric',
  };
  const spansDates =
    reservationDate(reservation.start, reservation.timeZoneId, dateOptions) !==
    reservationDate(reservation.end, reservation.timeZoneId, dateOptions);

  return (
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
              {reservationDate(reservation.start, reservation.timeZoneId, {
                month: 'short',
              })}
            </span>
            <span className="text-lg font-bold leading-none">
              {reservationDate(reservation.start, reservation.timeZoneId, {
                day: 'numeric',
              })}
            </span>
          </time>
          <div className="min-w-0">
            <h3 className="text-lg font-semibold text-primary">
              {reservation.resourceName}
            </h3>
            <p className="mt-1 text-sm text-base-content/80">
              {reservation.purpose}
            </p>
          </div>
        </div>
        <span
          className={`badge badge-lg ${reservation.status === 'approved' ? 'badge-success' : reservation.status === 'pending' ? 'badge-warning' : 'badge-neutral'}`}
        >
          {reservationStatusLabels[reservation.status]}
        </span>
      </div>

      <dl className="mt-5 grid gap-4 border-t border-base-300 pt-5 text-sm sm:grid-cols-2 lg:grid-cols-4">
        <div className="flex items-start gap-2.5">
          <CalendarDaysIcon
            aria-hidden="true"
            className="mt-0.5 h-4 w-4 shrink-0 text-base-content/55"
          />
          <div>
            <dt className="text-sm font-normal text-base-content/75">Date</dt>
            <dd className="mt-0.5 text-base font-normal text-base-content">
              {reservationDate(reservation.start, reservation.timeZoneId, {
                day: 'numeric',
                month: 'long',
                weekday: 'long',
                year: 'numeric',
              })}
            </dd>
          </div>
        </div>
        <div className="flex items-start gap-2.5">
          <ClockIcon
            aria-hidden="true"
            className="mt-0.5 h-4 w-4 shrink-0 text-base-content/55"
          />
          <div>
            <dt className="text-sm font-normal text-base-content/75">Time</dt>
            <dd className="mt-0.5 text-base font-normal text-base-content">
              {reservationDate(reservation.start, reservation.timeZoneId, {
                hour: 'numeric',
                minute: '2-digit',
              })}
              –
              {reservationDate(reservation.end, reservation.timeZoneId, {
                ...(spansDates ? dateOptions : {}),
                hour: 'numeric',
                minute: '2-digit',
                timeZoneName: 'short',
              })}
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
          disabled
          title="Cancellation is coming soon"
          type="button"
        >
          <TrashIcon aria-hidden="true" className="h-4 w-4" />
          Cancel reservation
        </button>
        {reservation.canViewResource && (
          <Link
            className="btn btn-sm"
            params={{ resourceId: String(reservation.resourceId) }}
            to="/temp/resources/$resourceId"
          >
            View resource
            <ArrowRightIcon aria-hidden="true" className="h-4 w-4" />
          </Link>
        )}
      </div>
    </article>
  );
}
