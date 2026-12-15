import { describe, expect, it } from 'vitest';
import { screen } from '@testing-library/react';
import { userEvent } from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { server } from '@/test/mswUtils.ts';
import { renderRoute } from '@/test/routerUtils.tsx';

const resources = [
  {
    building: 'Hunt Hall',
    capacity: 12,
    category: 'room',
    description: 'Meeting space',
    id: 4,
    isReservable: true,
    name: 'Conference room',
    parentName: null,
    requiresApproval: true,
    spaceId: 1,
  },
  {
    building: 'Resnick Center',
    capacity: 20,
    category: 'room',
    description: null,
    id: 5,
    isReservable: false,
    name: 'Teaching lab',
    parentName: null,
    requiresApproval: false,
    spaceId: 2,
  },
  {
    building: 'Resnick Center',
    capacity: 2,
    category: 'bench',
    description: 'Wet lab bench',
    id: 6,
    isReservable: true,
    name: 'Bench A',
    parentName: 'Teaching lab',
    requiresApproval: false,
    spaceId: 2,
  },
];

function mockUser() {
  server.use(
    http.get('/api/user/me', () => HttpResponse.json({ id: 'reader' }))
  );
}

describe('resource directory', () => {
  it.each(['__proto__', 'constructor', 'toString', 'Custom instrument'])(
    'renders the custom category %s without using inherited category-map properties',
    async (category) => {
      mockUser();
      server.use(
        http.get('/api/resources', () =>
          HttpResponse.json([{ ...resources[0], category }])
        )
      );
      const { cleanup } = renderRoute({ initialPath: '/temp/resources' });
      try {
        expect(
          await screen.findByText('1 resources found')
        ).toBeInTheDocument();
        expect(
          screen.getAllByText(category, { exact: true }).length
        ).toBeGreaterThan(0);
        expect(
          screen.getByRole('heading', { name: 'Conference room' })
        ).toBeInTheDocument();
        expect(screen.getByRole('link', { name: 'Reserve' })).toHaveAttribute(
          'href',
          '/temp/resources/4'
        );
      } finally {
        cleanup();
      }
    }
  );

  it.each(['Room', 'Bench', 'Equipment'])(
    'filters %s categories from the editor alongside lowercase categories',
    async (category) => {
      mockUser();
      const categories = [
        'Room',
        'Bench',
        'Equipment',
        'room',
        'bench',
        'equipment',
      ];
      const mixedCaseResources = categories.map((value, index) => ({
        ...resources[0],
        category: value,
        id: index + 20,
        name: `${value} example`,
      }));
      server.use(
        http.get('/api/resources', () => HttpResponse.json(mixedCaseResources))
      );
      const kind = category.toLowerCase();
      const { cleanup } = renderRoute({
        initialPath: `/temp/resources?kind=${kind}`,
      });
      try {
        expect(
          await screen.findByText('2 resources found')
        ).toBeInTheDocument();
        expect(
          screen.getByRole('heading', { name: `${category} example` })
        ).toBeInTheDocument();
        expect(
          screen.getByRole('heading', { name: `${kind} example` })
        ).toBeInTheDocument();
        await userEvent.selectOptions(
          screen.getByLabelText('Resource type'),
          ''
        );
        expect(screen.getByText('6 resources found')).toBeInTheDocument();
        await userEvent.selectOptions(
          screen.getByLabelText('Resource type'),
          kind
        );
        expect(screen.getByText('2 resources found')).toBeInTheDocument();
      } finally {
        cleanup();
      }
    }
  );

  it('loads one list, uses numeric links and filters by building, type and search', async () => {
    mockUser();
    let requests = 0;
    server.use(
      http.get('/api/resources', () => {
        requests++;
        return HttpResponse.json(resources);
      })
    );
    const { cleanup } = renderRoute({ initialPath: '/temp/resources' });
    try {
      expect(await screen.findByText('3 resources found')).toBeInTheDocument();
      expect(
        screen.getAllByRole('link', { name: 'Reserve' })[0]
      ).toHaveAttribute('href', '/temp/resources/4');
      expect(
        screen.getByRole('link', { name: 'View resource' })
      ).toHaveAttribute('href', '/temp/resources/5');
      expect(screen.getByText('Reserve child resources')).toBeInTheDocument();
      expect(
        screen.getByLabelText(/Show only resources available now/)
      ).toBeDisabled();
      expect(screen.queryByText('Next opening')).not.toBeInTheDocument();
      await userEvent.selectOptions(screen.getByLabelText('Building'), '2');
      expect(screen.getByText('2 resources found')).toBeInTheDocument();
      await userEvent.selectOptions(
        screen.getByLabelText('Resource type'),
        'bench'
      );
      expect(screen.getByText('1 resources found')).toBeInTheDocument();
      expect(
        screen.getAllByRole('link', { name: 'Reserve' })[0]
      ).toHaveAttribute('href', '/temp/resources/6');
      await userEvent.type(screen.getByRole('searchbox'), 'missing');
      expect(
        screen.getByText('No resources match those filters')
      ).toBeInTheDocument();
      expect(
        screen.getByRole('option', { name: 'Hunt Hall' })
      ).toBeInTheDocument();
      expect(requests).toBe(1);
    } finally {
      cleanup();
    }
  });

  it('filters custom categories and follows URL changes on an already mounted directory', async () => {
    mockUser();
    server.use(
      http.get('/api/resources', () =>
        HttpResponse.json([
          ...resources,
          {
            ...resources[0],
            category: 'Custom Instrument',
            id: 10,
            name: 'Spectrometer',
          },
        ])
      )
    );
    const { cleanup, router } = renderRoute({
      initialPath: '/temp/resources?kind=custom%20instrument',
    });
    try {
      expect(await screen.findByText('1 resources found')).toBeInTheDocument();
      expect(screen.getByLabelText('Resource type')).toHaveValue(
        'custom instrument'
      );
      await router.navigate({
        search: { kind: 'bench' },
        to: '/temp/resources',
      });
      expect(
        await screen.findByRole('heading', { name: 'Bench A' })
      ).toBeInTheDocument();
      expect(screen.getByLabelText('Resource type')).toHaveValue('bench');
      expect(
        screen.queryByRole('heading', { name: 'Spectrometer' })
      ).not.toBeInTheDocument();
    } finally {
      cleanup();
    }
  });

  it('uses the initial search parameter', async () => {
    mockUser();
    server.use(http.get('/api/resources', () => HttpResponse.json(resources)));
    const { cleanup } = renderRoute({
      initialPath: '/temp/resources?q=Conference',
    });
    try {
      expect(await screen.findByText('1 resources found')).toBeInTheDocument();
      expect(
        screen.getByRole('heading', { name: 'Conference room' })
      ).toBeInTheDocument();
      expect(
        screen.queryByRole('heading', { name: 'Teaching lab' })
      ).not.toBeInTheDocument();
    } finally {
      cleanup();
    }
  });

  it('handles failed loads and retries without showing a misleading empty list', async () => {
    mockUser();
    server.use(
      http.get('/api/resources', () => new HttpResponse(null, { status: 403 }))
    );
    const { cleanup } = renderRoute({ initialPath: '/temp/resources' });
    try {
      expect(await screen.findByRole('alert')).toHaveTextContent(
        'We could not load resources.'
      );
      expect(
        screen.queryByText('No resources match those filters')
      ).not.toBeInTheDocument();
      server.use(http.get('/api/resources', () => HttpResponse.json([])));
      await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
      expect(await screen.findByText('0 resources found')).toBeInTheDocument();
      expect(
        screen.getByText('No resources match those filters')
      ).toBeInTheDocument();
    } finally {
      cleanup();
    }
  });
});
