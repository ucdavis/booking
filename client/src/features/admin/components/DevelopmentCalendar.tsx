import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useAppForm } from '@/shared/forms/formContext.tsx';
import { z } from 'zod';
import { HttpError } from '@/lib/api.ts';
import {
  checkDevelopmentGraph,
  connectDevelopmentGraph,
  developmentGraphStatusOptions,
  createDevelopmentTestMeeting,
} from '@/queries/developmentGraph.ts';

export function DevelopmentCalendar() {
  const queryClient = useQueryClient();
  const status = useQuery(developmentGraphStatusOptions());
  const connect = useMutation({
    mutationFn: connectDevelopmentGraph,
    onSuccess: ({ authorizationUrl }) =>
      window.location.assign(authorizationUrl),
  });
  const check = useMutation({
    mutationFn: checkDevelopmentGraph,
    onSuccess: () =>
      queryClient.invalidateQueries({
        queryKey: developmentGraphStatusOptions().queryKey,
      }),
  });
  const meeting = useMutation({
    mutationFn: createDevelopmentTestMeeting,
    retry: false,
  });
  const form = useAppForm({
    defaultValues: { recipientEmail: '' },
    onSubmit: async ({ value }) => {
      if (
        !status.data?.connected ||
        connect.isPending ||
        check.isPending ||
        meeting.isPending
      ) {
        return;
      }
      try {
        await meeting.mutateAsync(value.recipientEmail.trim());
        form.reset();
      } catch {
        // Keep the entered address and show the safe API error below.
      }
    },
  });
  const outcome = new URLSearchParams(window.location.search).get(
    'graphConnection'
  );
  const error = connect.error ?? check.error ?? status.error;
  const busy = connect.isPending || check.isPending || meeting.isPending;

  const showTestMeeting = status.data?.testMeetingEnabled === true;

  return (
    <section
      aria-labelledby="development-calendar-title"
      className="mt-8 rounded-sm border border-base-300 p-6"
    >
      <h2
        className="text-xl font-semibold text-primary"
        id="development-calendar-title"
      >
        {showTestMeeting ? 'Development calendar' : 'Calendar connection'}
      </h2>
      <p className="mt-2 text-base-content/80">
        Connect the Microsoft account whose default calendar you want to use.
        This account is separate from your Booking login.
      </p>
      <div aria-live="polite" className="mt-4">
        {status.isPending && <p>Loading calendar connection…</p>}
        {status.data && (
          <>
            <p className="font-semibold">
              {status.data.connected
                ? 'Microsoft authentication cached'
                : 'Not connected'}
            </p>
            {status.data.connected && status.data.calendarEmail && (
              <p>Connected calendar: {status.data.calendarEmail}</p>
            )}
            {status.data.username && (
              <p>Cached Microsoft account: {status.data.username}</p>
            )}
            <p>{status.data.message}</p>
          </>
        )}
        {outcome === 'connected' && (
          <p>
            Calendar authentication completed. Run the read-only check to verify
            access.
          </p>
        )}
        {outcome === 'failed' && (
          <p role="alert">
            {status.data?.lastError ??
              'Calendar authentication failed or expired. Start the connection again.'}
          </p>
        )}
        {error && <p role="alert">{calendarErrorMessage(error)}</p>}
        {check.data && (
          <div
            className="whitespace-pre-line"
            role={check.data.succeeded ? 'status' : 'alert'}
          >
            {check.data.username && (
              <p>Microsoft account used for check: {check.data.username}</p>
            )}
            <p>{check.data.message}</p>
          </div>
        )}
      </div>
      <div className="mt-4 flex flex-wrap gap-3">
        <button
          className="btn btn-primary"
          disabled={!status.data?.configured || busy}
          onClick={() => connect.mutate()}
          type="button"
        >
          {connect.isPending
            ? 'Opening Microsoft sign-in…'
            : showTestMeeting
              ? 'Connect Development Calendar'
              : 'Connect Calendar'}
        </button>
        <button
          className="btn btn-outline"
          disabled={!status.data?.connected || busy}
          onClick={() => check.mutate()}
          type="button"
        >
          {check.isPending
            ? 'Checking calendar…'
            : 'Run read-only connectivity check'}
        </button>
      </div>
      {showTestMeeting && (
        <>
          <form
            className="mt-6 max-w-xl space-y-3"
            onSubmit={(event) => {
              event.preventDefault();
              if (!busy) {
                void form.handleSubmit();
              }
            }}
          >
            <p>
              Create a 30-minute test meeting. Microsoft must verify the
              connected calendar before creating it. The recipient will be added
              as a required attendee.
            </p>
            <form.AppField
              name="recipientEmail"
              validators={{
                onChange: z
                  .email('Enter a valid recipient email address.')
                  .max(254),
              }}
            >
              {(field) => (
                <div>
                  <label
                    className="block font-semibold"
                    htmlFor="test-meeting-recipient"
                  >
                    Recipient email address
                  </label>
                  <input
                    aria-describedby={
                      !field.state.meta.isValid
                        ? 'test-meeting-email-error'
                        : undefined
                    }
                    aria-invalid={!field.state.meta.isValid || undefined}
                    className="input input-bordered w-full"
                    disabled={busy || !status.data?.connected}
                    id="test-meeting-recipient"
                    maxLength={254}
                    name={field.name}
                    onBlur={field.handleBlur}
                    onChange={(event) => field.handleChange(event.target.value)}
                    required
                    type="email"
                    value={field.state.value}
                  />
                  {!field.state.meta.isValid && (
                    <p
                      className="text-error"
                      id="test-meeting-email-error"
                      role="alert"
                    >
                      Enter a valid recipient email address.
                    </p>
                  )}
                </div>
              )}
            </form.AppField>
            <form.Subscribe
              selector={(state) => [state.canSubmit, state.isSubmitting]}
            >
              {([canSubmit, isSubmitting]) => (
                <button
                  className="btn btn-primary"
                  disabled={
                    !status.data?.connected ||
                    busy ||
                    !canSubmit ||
                    isSubmitting
                  }
                  type="submit"
                >
                  {meeting.isPending
                    ? 'Creating test meeting…'
                    : 'Create Test Meeting'}
                </button>
              )}
            </form.Subscribe>
            <div aria-live="polite">
              {meeting.isPending && (
                <p className="flex items-center gap-2" role="status">
                  <span
                    aria-hidden="true"
                    className="loading loading-spinner loading-sm"
                  />
                  Creating the event on the development calendar. Please wait…
                </p>
              )}
              {meeting.error && (
                <p className="alert alert-soft alert-error" role="alert">
                  {calendarErrorMessage(meeting.error)}
                </p>
              )}
            </div>
          </form>
          {meeting.data && (
            <div className="mt-4 break-words" role="status">
              <p className="font-semibold">
                Microsoft Graph successfully created the event.
              </p>
              <dl>
                <dt>Calendar used</dt>
                <dd>{meeting.data.calendarEmail}</dd>
                <dt>Calendar ID</dt>
                <dd>{meeting.data.calendarId}</dd>
                <dt>Subject</dt>
                <dd>{meeting.data.subject}</dd>
                <dt>Start (Pacific Time)</dt>
                <dd>{formatPacific(meeting.data.start)}</dd>
                <dt>End (Pacific Time)</dt>
                <dd>{formatPacific(meeting.data.end)}</dd>
                <dt>Invited email address</dt>
                <dd>{meeting.data.recipientEmail}</dd>
                <dt>Graph event ID</dt>
                <dd>{meeting.data.eventId}</dd>
              </dl>
              <p>{meeting.data.message}</p>
            </div>
          )}
        </>
      )}
    </section>
  );
}

function formatPacific(value: string) {
  return new Intl.DateTimeFormat('en-US', {
    dateStyle: 'full',
    timeStyle: 'long',
    timeZone: 'America/Los_Angeles',
  }).format(new Date(value));
}

function calendarErrorMessage(error: unknown): string {
  if (error instanceof HttpError) {
    // ASP.NET routing/antiforgery failures can have an empty response body.
    if (typeof error.body === 'string' && error.body.trim()) {
      return error.body;
    }
    switch (error.status) {
      case 404:
      case 405:
        return 'The running backend does not have the requested calendar endpoint available. Restart the backend, refresh this page, and try again. No meeting was created by this request.';
      case 400:
        return 'The request was rejected. Refresh this page to renew your session verification token, confirm the recipient email address, and try again.';
      case 401:
      case 403:
        return 'Calendar access was denied. Sign into Booking as a site administrator and stop emulating before trying again.';
      default:
        return `The calendar request failed (HTTP ${error.status}). Check the development calendar before retrying if event creation is uncertain.`;
    }
  }
  return 'The calendar request could not be completed. Check your connection and the development calendar before retrying to avoid a duplicate meeting.';
}
