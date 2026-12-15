import { fireEvent, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';
import { http, HttpResponse } from 'msw';
import { server } from '@/test/mswUtils.ts';
import { renderRoute } from '@/test/routerUtils.tsx';

describe('notification route', () => {
  beforeEach(() => {
    server.use(
      http.get('/api/antiforgery', () =>
        HttpResponse.json({
          formFieldName: '__RequestVerificationToken',
          requestToken: 'notification-antiforgery-token',
        })
      )
    );
  });

  it('renders the notification pipeline details and sends a notification email', async () => {
    let postedBody: Record<string, unknown> | undefined;

    server.use(
      http.get('/api/user/me', () =>
        HttpResponse.json({
          email: 'signed-in@example.com',
          id: 'user-1',
          name: 'Taylor',
          roles: [],
        })
      ),
      http.post('/api/notification/default', async ({ request }) => {
        postedBody = (await request.json()) as Record<string, unknown>;
        return HttpResponse.json({ to: 'preview@example.com' });
      })
    );

    const { cleanup } = renderRoute({ initialPath: '/notification' });

    try {
      expect(
        await screen.findByText(
          'Razor templates, MJML, and SMTP in one shared flow'
        )
      ).toBeInTheDocument();
      expect(
        screen.getByText(
          /server\/Examples\/Notifications\/Views\/DefaultNotification_mjml\.cshtml/
        )
      ).toBeInTheDocument();
      const statusRegions = screen.getAllByRole('status');

      fireEvent.input(screen.getByPlaceholderText('Enter subject'), {
        target: { value: 'Client test subject' },
      });
      fireEvent.input(screen.getByPlaceholderText('Enter email header'), {
        target: { value: 'Client test header' },
      });
      fireEvent.input(
        screen.getByPlaceholderText('Write the body of the notification email'),
        {
          target: { value: 'Client test message' },
        }
      );

      fireEvent.click(
        screen.getByRole('button', { name: 'Send Notification Email' })
      );

      const confirmation = await screen.findByText('preview@example.com');
      expect(statusRegions).toContain(confirmation.closest('[role="status"]'));
      expect(confirmation.closest('[role="status"]')).toHaveAttribute(
        'aria-atomic',
        'true'
      );
      expect(postedBody).toMatchObject({
        header: 'Client test header',
        message: 'Client test message',
        subject: 'Client test subject',
        to: '',
      });
    } finally {
      cleanup();
    }
  });

  it('sends an explicit recipient when the to field is filled in', async () => {
    let postedBody: Record<string, unknown> | undefined;

    server.use(
      http.get('/api/user/me', () =>
        HttpResponse.json({
          email: 'signed-in@example.com',
          id: 'user-1',
          name: 'Taylor',
          roles: [],
        })
      ),
      http.post('/api/notification/default', async ({ request }) => {
        postedBody = (await request.json()) as Record<string, unknown>;
        return HttpResponse.json({ to: 'explicit@example.com' });
      })
    );

    const { cleanup } = renderRoute({ initialPath: '/notification' });

    try {
      await screen.findByText(
        'Razor templates, MJML, and SMTP in one shared flow'
      );

      fireEvent.input(
        screen.getByPlaceholderText('Leave blank to use the current user'),
        { target: { value: 'explicit@example.com' } }
      );
      fireEvent.input(screen.getByPlaceholderText('Enter subject'), {
        target: { value: 'Test subject' },
      });
      fireEvent.input(screen.getByPlaceholderText('Enter email header'), {
        target: { value: 'Test header' },
      });
      fireEvent.input(
        screen.getByPlaceholderText('Write the body of the notification email'),
        { target: { value: 'Test message' } }
      );

      fireEvent.click(
        screen.getByRole('button', { name: 'Send Notification Email' })
      );

      expect(
        await screen.findByText('explicit@example.com')
      ).toBeInTheDocument();
      expect(postedBody).toMatchObject({
        to: 'explicit@example.com',
      });
    } finally {
      cleanup();
    }
  });

  it('surfaces API errors from the notification endpoint', async () => {
    server.use(
      http.get('/api/user/me', () =>
        HttpResponse.json({
          email: 'signed-in@example.com',
          id: 'user-1',
          name: 'Taylor',
          roles: [],
        })
      ),
      http.post(
        '/api/notification/default',
        () =>
          new HttpResponse(
            'The notification endpoint is only available in development.',
            {
              status: 404,
            }
          )
      )
    );

    const { cleanup } = renderRoute({ initialPath: '/notification' });

    try {
      await screen.findByText(
        'Razor templates, MJML, and SMTP in one shared flow'
      );
      const alertRegions = screen.getAllByRole('alert');

      fireEvent.click(
        screen.getByRole('button', { name: 'Send Notification Email' })
      );

      const error = await screen.findByText(
        'The notification endpoint is only available in development.'
      );
      expect(alertRegions).toContain(error.closest('[role="alert"]'));
    } finally {
      cleanup();
    }
  });

  it('posts five dummy rows to the table notification endpoint', async () => {
    let postedBody: Record<string, unknown> | undefined;

    server.use(
      http.get('/api/user/me', () =>
        HttpResponse.json({
          email: 'signed-in@example.com',
          id: 'user-1',
          name: 'Taylor',
          roles: [],
        })
      ),
      http.post('/api/notification/table', async ({ request }) => {
        postedBody = (await request.json()) as Record<string, unknown>;
        return HttpResponse.json({ to: 'signed-in@example.com' });
      })
    );

    const { cleanup } = renderRoute({ initialPath: '/notification' });

    try {
      await screen.findByText(
        'Razor templates, MJML, and SMTP in one shared flow'
      );
      const statusRegions = screen.getAllByRole('status');

      fireEvent.click(
        screen.getByRole('button', { name: 'Send Table Example Email' })
      );

      const confirmation = await screen.findByText(
        /table example email sent to/i
      );
      expect(statusRegions).toContain(confirmation.closest('[role="status"]'));
      expect(postedBody).toMatchObject({
        header: 'Five-row statement example',
        subject: 'Table notification example',
        to: '',
        totalAmount: 950,
      });
      expect(postedBody?.rows).toEqual([
        {
          amount: 125,
          details: 'Stakeholder interviews and scope alignment',
          title: 'Discovery workshop',
        },
        {
          amount: 240,
          details: 'Wireframes, review, and component specs',
          title: 'UI design',
        },
        {
          amount: 180,
          details: 'Route wiring and shared component integration',
          title: 'Frontend build',
        },
        {
          amount: 95,
          details: 'Notification endpoint and MJML template data',
          title: 'Backend API',
        },
        {
          amount: 310,
          details: 'Template verification and regression checks',
          title: 'QA pass',
        },
      ]);
    } finally {
      cleanup();
    }
  });

  it('announces table notification errors in an existing alert region', async () => {
    server.use(
      http.get('/api/user/me', () =>
        HttpResponse.json({
          email: 'signed-in@example.com',
          id: 'user-1',
          name: 'Taylor',
          roles: [],
        })
      ),
      http.post(
        '/api/notification/table',
        () =>
          new HttpResponse('The table notification could not be sent.', {
            status: 404,
          })
      )
    );

    const { cleanup } = renderRoute({ initialPath: '/notification' });
    try {
      await screen.findByText(
        'Razor templates, MJML, and SMTP in one shared flow'
      );
      const alertRegions = screen.getAllByRole('alert');
      fireEvent.click(
        screen.getByRole('button', { name: 'Send Table Example Email' })
      );

      const error = await screen.findByText(
        'The table notification could not be sent.'
      );
      expect(alertRegions).toContain(error.closest('[role="alert"]'));
      expect(error.closest('[role="alert"]')).toHaveAttribute(
        'aria-atomic',
        'true'
      );
    } finally {
      cleanup();
    }
  });
});
