export type ResourceKind = string;
export type ReservationStatus =
  'approved' | 'pending' | 'canceled' | 'rejected';

export type Resource = {
  building: string;
  buildingCode: string;
  capacity: number | null;
  childResourceCount: number;
  description: string | null;
  features: string[];
  floor: string | null;
  id: number;
  isReservable: boolean;
  kind: ResourceKind;
  name: string;
  openingHours: Record<string, { end: string; start: string }[]> | null;
  parentName: string | null;
  parentResourceId: number | null;
  requiresApproval: boolean;
  reservationMode: 'whole-resource' | 'child-resources';
  timeZoneId: string;
};

export type Building = {
  address: string | null;
  code: string;
  id: number;
  name: string;
  resourceCount: number;
};

export type Catalog = { buildings: Building[]; resources: Resource[] };

export type Reservation = {
  building: string;
  canViewResource: boolean;
  end: string;
  id: number;
  purpose: string | null;
  resourceId: number;
  resourceKind: ResourceKind;
  resourceName: string;
  start: string;
  status: ReservationStatus;
  timeZoneId: string;
};

export const resourceKindLabels: Record<string, string> = {
  bench: 'Bench',
  equipment: 'Equipment',
  room: 'Room',
};

export const reservationStatusLabels: Record<ReservationStatus, string> = {
  approved: 'confirmed',
  canceled: 'cancelled',
  pending: 'pending',
  rejected: 'rejected',
};

export function groupReservations(
  reservations: Reservation[],
  now = Date.now()
) {
  const upcoming = reservations.filter(
    (item) =>
      ['approved', 'pending'].includes(item.status) &&
      Date.parse(item.end) > now
  );
  const upcomingIds = new Set(upcoming.map((item) => item.id));
  return {
    history: reservations
      .filter((item) => !upcomingIds.has(item.id))
      .reverse(),
    upcoming,
  };
}

export function reservationDate(
  value: string,
  timeZone: string,
  options: Intl.DateTimeFormatOptions
) {
  return new Intl.DateTimeFormat('en-US', { ...options, timeZone }).format(
    new Date(value)
  );
}

export function resourceHours(resource: Resource) {
  if (!resource.openingHours) {return 'Hours not published';}
  const day = new Intl.DateTimeFormat('en-US', {
    timeZone: resource.timeZoneId,
    weekday: 'long',
  })
    .format(new Date())
    .toLowerCase();
  const hours = resource.openingHours[day];
  if (!hours) {return 'Hours not published';}
  if (!hours.length) {return 'Closed today';}
  return hours.map(({ end, start }) => `${start}–${end}`).join(', ');
}
