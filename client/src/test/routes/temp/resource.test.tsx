import { describe, expect, it } from 'vitest';
import { screen } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { server } from '@/test/mswUtils.ts';
import { renderRoute } from '@/test/routerUtils.tsx';

function mockUser() {
  server.use(
    http.get('/api/user/me', () => HttpResponse.json({ id: 'user-1' }))
  );
}

describe('resource detail numeric IDs', () => {
  it('loads the database resource identified by the numeric route parameter', async () => {
    mockUser();
    server.use(
      http.get('/api/resources/4', () =>
        HttpResponse.json({
          building: 'Real building',
          capacity: 12,
          category: 'equipment',
          description: 'Real resource description',
          id: 4,
          isReservable: true,
          name: 'Real instrument',
        })
      )
    );
    const { cleanup } = renderRoute({ initialPath: '/temp/resources/4' });
    try {
      expect(
        await screen.findByRole('heading', { name: 'Real instrument' })
      ).toBeInTheDocument();
      expect(screen.getByText('Real resource description')).toBeInTheDocument();
      expect(screen.getByText('12 people')).toBeInTheDocument();
      expect(
        screen.getByRole('heading', { name: 'Reserve this equipment' })
      ).toBeInTheDocument();
      expect(
        screen.getByText(/Availability shown here is sample data/)
      ).toBeInTheDocument();
    } finally {
      cleanup();
    }
  });

  it.each(['resnick-1155', '0', '-1', '4.5', '2147483648'])(
    'rejects invalid numeric parameter %s without requesting a resource',
    async (id) => {
      mockUser();
      let requests = 0;
      server.use(
        http.get('/api/resources/:id', () => {
          requests++;
          return HttpResponse.json({});
        })
      );
      const { cleanup } = renderRoute({ initialPath: `/temp/resources/${id}` });
      try {
        expect(
          await screen.findByRole('heading', { name: 'Resource not found' })
        ).toBeInTheDocument();
        expect(requests).toBe(0);
      } finally {
        cleanup();
      }
    }
  );

  it('shows not found when the numeric ID does not exist', async () => {
    mockUser();
    server.use(
      http.get(
        '/api/resources/999',
        () => new HttpResponse(null, { status: 404 })
      )
    );
    const { cleanup } = renderRoute({ initialPath: '/temp/resources/999' });
    try {
      expect(
        await screen.findByRole('heading', { name: 'Resource not found' })
      ).toBeInTheDocument();
      expect(
        screen.getByRole('link', { name: 'Return to resources' })
      ).toHaveAttribute('href', '/temp/resources');
    } finally {
      cleanup();
    }
  });
});
