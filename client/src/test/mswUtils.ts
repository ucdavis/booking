import { http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import { afterAll, afterEach, beforeAll } from 'vitest';

// Create a shared MSW server instance that can be used across all tests
export const testServer = setupServer(
  http.get('/api/development-graph/status', () =>
    HttpResponse.json({
      calendarEmail: null,
      configured: false,
      connected: false,
      message: 'Development calendar is not configured.',
      testMeetingEnabled: false,
      username: null,
    })
  ),
  http.get('/api/admin/spaces', () => HttpResponse.json([])),
  http.get('/api/teams/:teamSlug/spaces', () => HttpResponse.json([])),
  http.get('/api/teams', () => HttpResponse.json([])),
  http.get('/api/teams/:teamSlug/payments', () =>
    HttpResponse.json({
      maskedApiKey: null,
      message: null,
      paymentsTeamName: null,
      paymentsTeamSlug: null,
      status: 'unconfigured',
    })
  )
);

// Global setup for MSW server
// This will be automatically called when imported in test files
beforeAll(() => {
  testServer.listen({ onUnhandledRequest: 'error' });
});

afterEach(() => {
  testServer.resetHandlers();
});

afterAll(() => {
  testServer.close();
});

export { testServer as server };
