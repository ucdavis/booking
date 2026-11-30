import { queryOptions } from '@tanstack/react-query';
import { fetchJson } from '@/lib/api.ts';

export interface DevelopmentGraphStatus {
  calendarEmail: string | null;
  configured: boolean;
  connected: boolean;
  lastError: string | null;
  message: string;
  testMeetingEnabled: boolean;
  username: string | null;
}

export const developmentGraphStatusOptions = () =>
  queryOptions({
    gcTime: 0,
    queryFn: ({ signal }) =>
      fetchJson<DevelopmentGraphStatus>(
        '/api/development-graph/status',
        { cache: 'no-store' },
        signal
      ),
    queryKey: ['development-graph', 'status'] as const,
    retry: false,
  });

export const connectDevelopmentGraph = () =>
  fetchJson<{ authorizationUrl: string }>('/api/development-graph/connect', {
    method: 'POST',
  });

export const checkDevelopmentGraph = () =>
  fetchJson<{ message: string; succeeded: boolean; username?: string }>(
    '/api/development-graph/check',
    { method: 'POST' }
  );

export interface DevelopmentTestMeeting {
  calendarEmail: string;
  calendarId: string;
  created: boolean;
  end: string;
  eventId: string;
  message: string;
  recipientEmail: string;
  start: string;
  subject: string;
  timeZone: string;
}

export const createDevelopmentTestMeeting = (recipientEmail: string) =>
  fetchJson<DevelopmentTestMeeting>('/api/development-graph/test-meeting', {
    body: JSON.stringify({ recipientEmail }),
    method: 'POST',
  });
