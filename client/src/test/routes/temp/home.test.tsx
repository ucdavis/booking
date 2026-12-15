import { describe, expect, it } from 'vitest';
import { screen, within } from '@testing-library/react';
import { userEvent } from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { server } from '@/test/mswUtils.ts';
import { renderRoute } from '@/test/routerUtils.tsx';

const counts = {
  locations: [{ count: 6, name: 'Hunt Hall', spaceId: 8 }],
  types: [
    { category: 'room', count: 4 },
    { category: 'custom instrument', count: 2 },
  ],
};
const reservations = Array.from({ length: 3 }, (_, index) => ({
  building: 'Hunt Hall',
  end: '2027-09-01T18:00:00Z',
  id: index + 1,
  purpose: null,
  resourceId: index + 1,
  resourceKind: 'room',
  resourceName: `Upcoming resource ${index + 1}`,
  start: '2027-09-01T17:00:00Z',
  status: index === 0 ? 'approved' : 'pending',
}));
function mockUser() {
  server.use(
    http.get('/api/user/me', () => HttpResponse.json({ id: 'reader' }))
  );
}

describe('booking homepage', () => {
  it('loads dynamic cards, locations and three reservations, and forwards search', async () => {
    mockUser();
    let requestedLimit: string | null = null;
    server.use(
      http.get('/api/resources/count', () => HttpResponse.json(counts)),
      http.get('/api/reservations/upcoming', ({ request }) => {
        requestedLimit = new URL(request.url).searchParams.get('limit');
        return HttpResponse.json(reservations);
      }),
      http.get('/api/resources', () => HttpResponse.json([]))
    );
    const { cleanup } = renderRoute({ initialPath: '/temp' });
    try {
      const card = await screen.findByRole('link', {
        name: /Browse custom instrument resources/,
      });
      expect(card).toHaveAttribute(
        'href',
        '/temp/resources?kind=custom+instrument'
      );
      expect(within(card).getByText('2 resources')).toBeInTheDocument();
      expect(
        await screen.findByText('Upcoming resource 3')
      ).toBeInTheDocument();
      expect(screen.getByText('confirmed')).toBeInTheDocument();
      expect(requestedLimit).toBe('3');
      const locations = screen.getByRole('region', {
        name: 'Campus locations',
      });
      expect(within(locations).getByText('Hunt Hall')).toBeInTheDocument();
      expect(within(locations).getByText('6 resources')).toBeInTheDocument();
      expect(within(locations).getByRole('link')).toHaveAttribute(
        'href',
        '/temp/resources?building=8'
      );
      await userEvent.type(screen.getByRole('searchbox'), 'projector');
      await userEvent.click(
        screen.getByRole('button', { name: 'Search resources' })
      );
      expect(
        await screen.findByRole('heading', { name: 'Find available resources' })
      ).toBeInTheDocument();
      expect(screen.getByRole('searchbox')).toHaveValue('projector');
    } finally {
      cleanup();
    }
  });

  it('renders reservations while the independent counts request is pending', async () => {
    mockUser();
    let resolveCount!: (response: Response) => void;
    const response = new Promise<Response>((resolve) => {
      resolveCount = resolve;
    });
    server.use(
      http.get('/api/resources/count', () => response),
      http.get('/api/reservations/upcoming', () =>
        HttpResponse.json(reservations)
      )
    );
    const { cleanup } = renderRoute({ initialPath: '/temp' });
    try {
      expect(
        await screen.findByText('Upcoming resource 1')
      ).toBeInTheDocument();
      expect(
        screen.getByText('Loading resource types and locations…')
      ).toBeInTheDocument();
      resolveCount(HttpResponse.json(counts));
      expect(
        await screen.findByRole('heading', { name: 'Rooms' })
      ).toBeInTheDocument();
    } finally {
      resolveCount(HttpResponse.json(counts));
      cleanup();
    }
  });

  it('shows empty states for successful empty responses', async () => {
    mockUser();
    server.use(
      http.get('/api/resources/count', () =>
        HttpResponse.json({ locations: [], types: [] })
      ),
      http.get('/api/reservations/upcoming', () => HttpResponse.json([]))
    );
    const { cleanup } = renderRoute({ initialPath: '/temp' });
    try {
      expect(
        await screen.findByText('No resources are available to you yet.')
      ).toBeInTheDocument();
      expect(
        await screen.findByText('You have no upcoming reservations.')
      ).toBeInTheDocument();
      expect(
        screen.getByText('No locations are available to you yet.')
      ).toBeInTheDocument();
    } finally {
      cleanup();
    }
  });

  it('retries counts failures independently of reservations', async () => {
    mockUser();
    server.use(
      http.get(
        '/api/resources/count',
        () => new HttpResponse(null, { status: 403 })
      ),
      http.get('/api/reservations/upcoming', () => HttpResponse.json([]))
    );
    const { cleanup } = renderRoute({ initialPath: '/temp' });
    try {
      expect(await screen.findByRole('alert')).toHaveTextContent(
        'We could not load resource types and locations.'
      );
      expect(
        screen.queryByText('No resources are available to you yet.')
      ).not.toBeInTheDocument();
      server.use(
        http.get('/api/resources/count', () => HttpResponse.json(counts))
      );
      await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
      expect(
        await screen.findByRole('heading', { name: 'Rooms' })
      ).toBeInTheDocument();
    } finally {
      cleanup();
    }
  });
});
