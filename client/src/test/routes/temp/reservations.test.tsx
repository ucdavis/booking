import { describe, expect, it } from 'vitest';
import { screen } from '@testing-library/react';
import { userEvent } from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { server } from '@/test/mswUtils.ts';
import { renderRoute } from '@/test/routerUtils.tsx';
import {
  upcomingReservationsQueryOptions,
  type UpcomingReservation,
} from '@/queries/reservations.ts';

function mockUser() {
  server.use(
    http.get('/api/user/me', () => HttpResponse.json({ id: 'user-1' }))
  );
}

describe('upcoming reservations', () => {
  it('renders API reservation fields and maps approved status to confirmed', async () => {
    mockUser();
    server.use(
      http.get('/api/reservations/upcoming', () =>
        HttpResponse.json([
          {
            building: 'Test building',
            end: '2027-01-02T12:00:00Z',
            id: 42,
            purpose: 'Planning session',
            resourceId: 123,
            resourceKind: 'equipment',
            resourceName: 'Test instrument',
            start: '2027-01-02T10:00:00Z',
            status: 'approved',
          },
          {
            building: 'Other building',
            end: '2027-01-03T12:00:00Z',
            id: 43,
            purpose: null,
            resourceId: 124,
            resourceKind: 'bench',
            resourceName: 'Test bench',
            start: '2027-01-03T10:00:00Z',
            status: 'pending',
          },
        ])
      )
    );
    const { cleanup } = renderRoute({ initialPath: '/temp/reservations' });
    try {
      expect(await screen.findByText('Planning session')).toBeInTheDocument();
      expect(screen.getByText('2 scheduled')).toBeInTheDocument();
      expect(
        screen.getByRole('heading', { name: 'Test instrument' })
      ).toBeInTheDocument();
      expect(screen.getByText('Test building')).toBeInTheDocument();
      expect(screen.getByText('equipment')).toBeInTheDocument();
      expect(screen.getByText('confirmed')).toBeInTheDocument();
      expect(screen.getByText('pending')).toBeInTheDocument();
      expect(
        screen.getAllByRole('link', { name: 'View resource' })[0]
      ).toHaveAttribute('href', '/temp/resources/123');
      expect(
        screen.getByText('Your completed reservations will appear here.')
      ).toBeInTheDocument();
    } finally {
      cleanup();
    }
  });

  it('shows an empty state when the API returns no upcoming reservations', async () => {
    mockUser();
    server.use(
      http.get('/api/reservations/upcoming', () => HttpResponse.json([]))
    );
    const { cleanup } = renderRoute({ initialPath: '/temp/reservations' });
    try {
      expect(
        await screen.findByText('You have no upcoming reservations.')
      ).toBeInTheDocument();
      expect(screen.getByText('0 scheduled')).toBeInTheDocument();
      expect(
        screen.queryByRole('link', { name: 'View resource' })
      ).not.toBeInTheDocument();
    } finally {
      cleanup();
    }
  });

  it('shows an error without a misleading empty count and supports retry', async () => {
    mockUser();
    server.use(
      http.get(
        '/api/reservations/upcoming',
        () => new HttpResponse(null, { status: 403 })
      )
    );
    const { cleanup } = renderRoute({ initialPath: '/temp/reservations' });
    try {
      expect(await screen.findByRole('alert')).toHaveTextContent(
        'We could not load your upcoming reservations.'
      );
      expect(screen.queryByText('0 scheduled')).not.toBeInTheDocument();
      expect(
        screen.queryByText('You have no upcoming reservations.')
      ).not.toBeInTheDocument();
      server.use(
        http.get('/api/reservations/upcoming', () => HttpResponse.json([]))
      );
      await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
      expect(
        await screen.findByText('You have no upcoming reservations.')
      ).toBeInTheDocument();
    } finally {
      cleanup();
    }
  });
});

const cancellationReservation: UpcomingReservation = {
  building: 'Test building',
  end: '2027-01-02T12:00:00Z',
  id: 42,
  purpose: 'Planning session',
  resourceId: 123,
  resourceKind: 'equipment',
  resourceName: 'Test instrument',
  start: '2027-01-02T10:00:00Z',
  status: 'approved',
};

function mockDialog() {
  const originalShowModal = Object.getOwnPropertyDescriptor(
    HTMLDialogElement.prototype,
    'showModal'
  );
  const originalClose = Object.getOwnPropertyDescriptor(
    HTMLDialogElement.prototype,
    'close'
  );
  Object.defineProperty(HTMLDialogElement.prototype, 'showModal', {
    configurable: true,
    value(this: HTMLDialogElement) {
      this.setAttribute('open', '');
    },
  });
  Object.defineProperty(HTMLDialogElement.prototype, 'close', {
    configurable: true,
    value(this: HTMLDialogElement) {
      this.removeAttribute('open');
    },
  });
  return () => {
    if (originalShowModal) {
      Object.defineProperty(
        HTMLDialogElement.prototype,
        'showModal',
        originalShowModal
      );
    } else {
      Reflect.deleteProperty(HTMLDialogElement.prototype, 'showModal');
    }
    if (originalClose) {
      Object.defineProperty(
        HTMLDialogElement.prototype,
        'close',
        originalClose
      );
    } else {
      Reflect.deleteProperty(HTMLDialogElement.prototype, 'close');
    }
  };
}

describe('reservation cancellation', () => {
  it.each([false, true])(
    'keeps the reservation until confirmation, sends CSRF protection and restores focus after success (other reservation: %s)',
    async (hasOtherReservation) => {
      const restoreDialog = mockDialog();
      mockUser();
      let canceled = false;
      let cancellationRequests = 0;
      let csrfHeader: string | null = null;
      const otherReservations = hasOtherReservation
        ? [
            {
              ...cancellationReservation,
              id: 43,
              resourceName: 'Other instrument',
            },
          ]
        : [];
      server.use(
        http.get('/api/reservations/upcoming', () =>
          HttpResponse.json(
            canceled
              ? otherReservations
              : [cancellationReservation, ...otherReservations]
          )
        ),
        http.get('/api/antiforgery', () =>
          HttpResponse.json({ requestToken: 'test-csrf-token' })
        ),
        http.post('/api/reservations/42/cancel', ({ request }) => {
          cancellationRequests++;
          csrfHeader = request.headers.get('RequestVerificationToken');
          canceled = true;
          return new HttpResponse(null, { status: 204 });
        })
      );
      const { cleanup, queryClient } = renderRoute({
        initialPath: '/temp/reservations',
      });
      const previewKey = upcomingReservationsQueryOptions(3).queryKey;
      queryClient.setQueryData(previewKey, [
        cancellationReservation,
        ...otherReservations,
      ]);
      try {
        const [trigger] = await screen.findAllByRole('button', {
          name: 'Cancel reservation',
        });
        await userEvent.click(trigger);
        expect(
          screen.getByRole('dialog', { name: 'Cancel reservation?' })
        ).toHaveTextContent('Test instrument');
        expect(
          screen.getByRole('button', { name: 'Keep reservation' })
        ).toHaveFocus();
        await userEvent.click(
          screen.getByRole('button', { name: 'Keep reservation' })
        );
        expect(cancellationRequests).toBe(0);
        expect(trigger).toHaveFocus();
        await userEvent.click(trigger);
        await userEvent.click(
          screen.getByRole('button', { name: 'Confirm cancellation' })
        );
        expect(
          await screen.findByText('Your reservation has been canceled.')
        ).toBeInTheDocument();
        if (hasOtherReservation) {
          expect(await screen.findByText('1 scheduled')).toBeInTheDocument();
          expect(
            screen.getByRole('heading', { name: 'Other instrument' })
          ).toBeInTheDocument();
        } else {
          expect(
            await screen.findByText('You have no upcoming reservations.')
          ).toBeInTheDocument();
        }
        expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
        expect(screen.getByRole('heading', { name: 'Upcoming' })).toHaveFocus();
        expect(queryClient.getQueryData(previewKey)).toEqual(otherReservations);
        expect(queryClient.getQueryState(previewKey)?.isInvalidated).toBe(true);
        expect(cancellationRequests).toBe(1);
        expect(csrfHeader).toBe('test-csrf-token');
      } finally {
        cleanup();
        restoreDialog();
      }
    }
  );

  it('keeps the dialog and reservation when cancellation fails', async () => {
    const restoreDialog = mockDialog();
    mockUser();
    server.use(
      http.get('/api/reservations/upcoming', () =>
        HttpResponse.json([cancellationReservation])
      ),
      http.get('/api/antiforgery', () =>
        HttpResponse.json({ requestToken: 'test-csrf-token' })
      ),
      http.post(
        '/api/reservations/42/cancel',
        () => new HttpResponse(null, { status: 409 })
      )
    );
    const { cleanup } = renderRoute({ initialPath: '/temp/reservations' });
    try {
      await userEvent.click(
        await screen.findByRole('button', { name: 'Cancel reservation' })
      );
      await userEvent.click(
        screen.getByRole('button', { name: 'Confirm cancellation' })
      );
      expect(await screen.findByRole('alert')).toHaveTextContent(
        'This reservation changed or can no longer be canceled.'
      );
      expect(screen.getByRole('dialog')).toBeInTheDocument();
      expect(
        screen.getByRole('button', { name: 'Confirm cancellation' })
      ).toBeEnabled();
      expect(screen.getByText('1 scheduled')).toBeInTheDocument();
      expect(
        screen.queryByText('Your reservation has been canceled.')
      ).not.toBeInTheDocument();
    } finally {
      cleanup();
      restoreDialog();
    }
  });
});
