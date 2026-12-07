import {
  act,
  fireEvent,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import type {
  Catalog,
  Reservation,
  Resource,
} from '@/features/reservations/catalog.ts';
import { groupReservations } from '@/features/reservations/catalog.ts';
import { myReservationsQueryOptions } from '@/queries/catalog.ts';
import { server } from '@/test/mswUtils.ts';
import { renderRoute } from '@/test/routerUtils.tsx';

const user = {
  email: 'reader@example.test',
  iamId: 'reader-123',
  id: 'reader',
  isSiteAdmin: false,
  name: 'Reader',
  roles: ['User'],
};
const room: Resource = {
  building: 'API Science Hall',
  buildingCode: 'science',
  capacity: 7,
  childResourceCount: 0,
  description: 'A database-backed meeting space',
  features: ['Hybrid display'],
  floor: 'Third floor',
  id: 47,
  isReservable: true,
  kind: 'room',
  name: 'API Meeting Room',
  openingHours: Object.fromEntries(
    [
      'monday',
      'tuesday',
      'wednesday',
      'thursday',
      'friday',
      'saturday',
      'sunday',
    ].map((day) => [day, [{ end: '18:00', start: '08:00' }]])
  ),
  parentName: null,
  parentResourceId: null,
  requiresApproval: false,
  reservationMode: 'whole-resource',
  timeZoneId: 'America/Los_Angeles',
};
const equipment: Resource = {
  ...room,
  building: 'API Research Hall',
  buildingCode: 'research',
  features: ['Camera'],
  id: 82,
  kind: 'equipment',
  name: 'API Camera',
};
const catalog: Catalog = {
  buildings: [
    {
      address: null,
      code: 'science',
      id: 10,
      name: room.building,
      resourceCount: 1,
    },
    {
      address: null,
      code: 'research',
      id: 20,
      name: equipment.building,
      resourceCount: 1,
    },
  ],
  resources: [room, equipment],
};
function reservation(overrides: Partial<Reservation> = {}): Reservation {
  return {
    building: room.building,
    canViewResource: true,
    end: '2099-01-06T19:30:00Z',
    id: 1,
    purpose: 'API planning session',
    resourceId: room.id,
    resourceKind: room.kind,
    resourceName: room.name,
    start: '2099-01-06T18:00:00Z',
    status: 'approved',
    timeZoneId: room.timeZoneId,
    ...overrides,
  };
}

let cleanup: (() => void) | undefined;
beforeEach(() => {
  server.use(
    http.get('/api/user/me', () => HttpResponse.json(user)),
    http.get('/api/catalog', () => HttpResponse.json(catalog)),
    http.get('/api/catalog/resources/:id', ({ params }) => {
      const resource = catalog.resources.find(
        (item) => String(item.id) === params.id
      );
      return resource
        ? HttpResponse.json(resource)
        : new HttpResponse(null, { status: 404 });
    }),
    http.get('/api/reservations/mine', () => HttpResponse.json([reservation()]))
  );
});
afterEach(() => {
  cleanup?.();
  cleanup = undefined;
});
function open(path: string) {
  const result = renderRoute({ initialPath: path });
  cleanup = result.cleanup;
  return result;
}

describe('Database-backed catalog screens', () => {
  it('renders API records and filters by features, building, and resource type', async () => {
    open('/temp/resources');
    expect(
      await screen.findByRole('heading', { name: room.name })
    ).toBeInTheDocument();
    expect(
      screen.getByRole('heading', { name: '2 resources found' })
    ).toBeInTheDocument();
    expect(screen.queryByText('Room 1155')).not.toBeInTheDocument();
    fireEvent.change(
      screen.getByRole('searchbox', { name: 'Resource or feature' }),
      { target: { value: 'Hybrid' } }
    );
    expect(
      screen.getByRole('heading', { name: '1 resources found' })
    ).toBeInTheDocument();
    expect(
      screen.queryByRole('heading', { name: equipment.name })
    ).not.toBeInTheDocument();
    fireEvent.change(
      screen.getByRole('searchbox', { name: 'Resource or feature' }),
      { target: { value: '' } }
    );
    fireEvent.change(screen.getByRole('combobox', { name: 'Building' }), {
      target: { value: 'research' },
    });
    expect(
      screen.queryByRole('heading', { name: room.name })
    ).not.toBeInTheDocument();
    fireEvent.change(screen.getByRole('combobox', { name: 'Resource type' }), {
      target: { value: 'room' },
    });
    expect(
      screen.getByText('No resources match those filters')
    ).toBeInTheDocument();
    expect(screen.getByRole('checkbox')).toBeDisabled();
  });

  it('loads details by database ID and retains the resource page layout', async () => {
    open('/temp/resources/47');
    expect(
      await screen.findByRole('heading', { name: room.name })
    ).toBeInTheDocument();
    expect(screen.getByText('Hybrid display')).toBeInTheDocument();
    expect(screen.getByText('08:00–18:00')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Reserve room' })).toBeDisabled();
    expect(screen.queryByText('Room 1155')).not.toBeInTheDocument();
  });

  it('shows child resources from the API and preserves their database links', async () => {
    const lab: Resource = {
      ...room,
      childResourceCount: 1,
      id: 50,
      isReservable: false,
      name: 'API Lab',
      reservationMode: 'child-resources',
    };
    const bench: Resource = {
      ...room,
      id: 51,
      kind: 'bench',
      name: 'API Bench',
      parentName: lab.name,
      parentResourceId: lab.id,
    };
    server.use(
      http.get('/api/catalog', () =>
        HttpResponse.json({ ...catalog, resources: [lab, bench] })
      ),
      http.get('/api/catalog/resources/50', () => HttpResponse.json(lab))
    );
    open('/temp/resources/50');
    expect(
      await screen.findByRole('heading', { name: 'API Bench' })
    ).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Reserve' })).toHaveAttribute(
      'href',
      '/temp/resources/51'
    );
  });

  it('distinguishes an empty catalog, a failed request, and a missing detail', async () => {
    server.use(
      http.get('/api/catalog', () =>
        HttpResponse.json({ buildings: [], resources: [] })
      )
    );
    const rendered = open('/temp/resources');
    expect(
      await screen.findByText('No resources match those filters')
    ).toBeInTheDocument();
    server.use(
      http.get('/api/catalog', () => new HttpResponse(null, { status: 400 }))
    );
    await act(async () => {
      await rendered.queryClient.refetchQueries({ queryKey: ['catalog'] });
    });
    expect(await screen.findByRole('alert')).toHaveTextContent(
      'We could not load'
    );
    expect(
      screen.queryByText('No resources match those filters')
    ).not.toBeInTheDocument();
    server.use(http.get('/api/catalog', () => HttpResponse.json(catalog)));
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(
      await screen.findByRole('heading', { name: room.name })
    ).toBeInTheDocument();
    await act(async () => {
      await rendered.router.navigate({
        params: { resourceId: '999' },
        to: '/temp/resources/$resourceId',
      });
    });
    expect(
      await screen.findByRole('heading', { name: 'Resource not found' })
    ).toBeInTheDocument();
  });

  it('shows database counts and personal upcoming bookings on the home screen', async () => {
    open('/temp');
    expect(await screen.findByText('API Meeting Room')).toBeInTheDocument();
    expect(screen.getAllByText('1 resources')).toHaveLength(4);
    expect(screen.getByText('0 resources')).toBeInTheDocument();
    expect(screen.queryByText('Room 1155')).not.toBeInTheDocument();
  });
});

describe('My reservations', () => {
  it('groups API reservations, maps statuses, and formats dates in the reservation time zone', async () => {
    server.use(
      http.get('/api/reservations/mine', () =>
        HttpResponse.json([
          reservation(),
          reservation({
            id: 2,
            purpose: 'API pending request',
            status: 'pending',
          }),
          reservation({
            end: '2020-01-01T01:30:00Z',
            id: 3,
            purpose: 'API completed session',
            start: '2020-01-01T00:30:00Z',
          }),
          reservation({
            canViewResource: false,
            id: 4,
            purpose: 'API cancelled request',
            status: 'canceled',
          }),
        ])
      )
    );
    open('/temp/reservations');
    expect(await screen.findByText('2 scheduled')).toBeInTheDocument();
    const upcoming = document.querySelector(
      '[aria-labelledby="upcoming-heading"]'
    )! as HTMLElement;
    const history = document.querySelector(
      '[aria-labelledby="past-heading"]'
    )! as HTMLElement;
    expect(
      within(upcoming).getByText('API planning session')
    ).toBeInTheDocument();
    expect(within(upcoming).getByText('confirmed')).toBeInTheDocument();
    expect(within(upcoming).getByText('pending')).toBeInTheDocument();
    expect(
      within(history).getByText('API completed session')
    ).toBeInTheDocument();
    expect(
      within(history).getByText('Tuesday, December 31, 2019')
    ).toBeInTheDocument();
    const canceled = within(history)
      .getByText('API cancelled request')
      .closest('article')!;
    expect(within(canceled).getByText('cancelled')).toBeInTheDocument();
    expect(
      within(canceled).queryByRole('link', { name: 'View resource' })
    ).not.toBeInTheDocument();
    expect(
      within(upcoming).getAllByRole('button', { name: 'Cancel reservation' })
    ).toSatisfy((buttons: HTMLButtonElement[]) =>
      buttons.every((button) => button.disabled)
    );
  });

  it('shows an empty state for a user without bookings', async () => {
    server.use(http.get('/api/reservations/mine', () => HttpResponse.json([])));
    open('/temp/reservations');
    expect(
      await screen.findByText('You have no upcoming reservations.')
    ).toBeInTheDocument();
    expect(
      screen.queryByText('Project planning meeting')
    ).not.toBeInTheDocument();
  });

  it('uses separate cache entries for different effective users', async () => {
    const rendered = open('/temp/reservations');
    await screen.findByText('API planning session');
    expect(
      rendered.queryClient.getQueryData(
        myReservationsQueryOptions('reader-123').queryKey
      )
    ).toHaveLength(1);
    expect(
      rendered.queryClient.getQueryData(
        myReservationsQueryOptions('another-user').queryKey
      )
    ).toBeUndefined();
    server.use(
      http.get('/api/user/me', () =>
        HttpResponse.json({ ...user, iamId: 'another-user' })
      ),
      http.get('/api/reservations/mine', () => HttpResponse.json([]))
    );
    await act(async () => {
      await rendered.queryClient.invalidateQueries({
        queryKey: ['users', 'me'],
      });
    });
    await waitFor(() =>
      expect(screen.queryByText('API planning session')).not.toBeInTheDocument()
    );
    expect(
      await screen.findByText('You have no upcoming reservations.')
    ).toBeInTheDocument();
  });

  it('does not classify rejected and canceled future reservations as upcoming', () => {
    const grouped = groupReservations(
      [
        reservation(),
        reservation({ id: 2, status: 'rejected' }),
        reservation({ id: 3, status: 'canceled' }),
      ],
      Date.parse('2026-12-03T00:00:00Z')
    );
    expect(grouped.upcoming.map((item) => item.id)).toEqual([1]);
    expect(grouped.history.map((item) => item.id)).toEqual([3, 2]);
  });
});
