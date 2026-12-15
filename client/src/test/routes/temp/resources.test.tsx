import { screen } from '@testing-library/react';
import { userEvent } from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { server } from '@/test/mswUtils.ts';
import { renderRoute } from '@/test/routerUtils.tsx';

let cleanup: (() => void) | undefined;

beforeEach(() => {
  server.use(
    http.get('/api/user/me', () =>
      HttpResponse.json({
        email: 'viewer@example.com',
        id: 'viewer',
        isSiteAdmin: false,
        name: 'Viewer',
        roles: [],
      })
    ),
    http.get('/api/resources', () =>
      HttpResponse.json([
        {
          building: 'Hunt Hall',
          capacity: 12,
          category: 'room',
          description: 'Meeting space',
          id: 4,
          isReservable: true,
          name: 'Conference room',
          parentName: null,
          requiresApproval: false,
          spaceId: 1,
        },
        {
          building: 'Resnick Center',
          capacity: 1,
          category: 'equipment',
          description: 'Lab instrument',
          id: 5,
          isReservable: true,
          name: 'Test instrument',
          parentName: null,
          requiresApproval: true,
          spaceId: 2,
        },
      ])
    )
  );
});

afterEach(() => {
  cleanup?.();
  cleanup = undefined;
});

describe('resource directory announcements', () => {
  it('announces search results and no matches while keeping focus on the search field', async () => {
    const user = userEvent.setup();
    ({ cleanup } = renderRoute({ initialPath: '/temp/resources' }));
    const results = await screen.findByRole('heading', {
      name: /resources found/,
    });
    expect(results).toHaveAttribute('aria-live', 'polite');
    expect(results).toHaveAttribute('aria-atomic', 'true');
    expect(results).toHaveTextContent(/^[1-9]\d* resources found$/);
    const unfilteredCount = results.textContent;

    const search = screen.getByRole('searchbox', {
      name: 'Resource or location',
    });
    await user.type(search, 'no-matching-resource');

    expect(results).toHaveTextContent('0 resources found');
    expect(
      screen.getByText('No resources match those filters')
    ).toBeInTheDocument();
    expect(search).toHaveFocus();

    await user.clear(search);
    expect(results).toHaveTextContent(/^[1-9]\d* resources found$/);
    expect(search).toHaveFocus();
    expect(
      screen.queryByText('No resources match those filters')
    ).not.toBeInTheDocument();

    const type = screen.getByRole('combobox', { name: 'Resource type' });
    await user.selectOptions(type, 'equipment');
    expect(results).toHaveTextContent(/^[1-9]\d* resources found$/);
    expect(results.textContent).not.toBe(unfilteredCount);
    expect(type).toHaveFocus();
  });
});
