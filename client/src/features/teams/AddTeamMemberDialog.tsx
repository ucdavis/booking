import { MagnifyingGlassIcon, UserPlusIcon } from '@heroicons/react/24/outline';
import { useStore } from '@tanstack/react-form';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState, type FormEvent } from 'react';
import type { TeamMember } from './models/TeamMember.ts';
import {
  createTeamRoleSelection,
  selectedTeamRoles,
  TeamRole,
  teamRoleLabels,
} from './models/TeamRole.ts';
import { TeamRoleFields } from './TeamRoleFields.tsx';
import { HttpError } from '@/lib/api.ts';
import {
  addTeamMember,
  invalidateTeamMemberQueries,
  teamPeopleQueryOptions,
} from '@/queries/teams.ts';
import { useAppForm } from '@/shared/forms/formContext.tsx';

export function AddTeamMemberDialog({
  onAccessDenied,
  onAdded,
  onClose,
  teamSlug,
  userId,
}: {
  onAccessDenied: () => void;
  onAdded: (member: TeamMember) => void;
  onClose: () => void;
  teamSlug: string;
  userId: string;
}) {
  const dialogRef = useRef<HTMLDialogElement>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const [searchText, setSearchText] = useState('');
  const [submittedQuery, setSubmittedQuery] = useState<string | null>(null);
  const queryClient = useQueryClient();
  const peopleQuery = useQuery(
    teamPeopleQueryOptions(teamSlug, userId, submittedQuery)
  );
  const people = submittedQuery ? peopleQuery.data : undefined;
  const findSelectedPerson = (iamId: string | null) =>
    people?.find(
      (person) =>
        person.isActive &&
        person.roles.length === 0 &&
        (person.iamId === iamId || (iamId === null && people.length === 1))
    );
  const addMutation = useMutation({
    mutationFn: ({ iamId, roles }: { iamId: string; roles: TeamRole[] }) =>
      addTeamMember(teamSlug, iamId, roles),
    onError: (error) => {
      if (error instanceof HttpError && error.status === 403) {
        onAccessDenied();
      }
    },
    onSuccess: async (member) => {
      await invalidateTeamMemberQueries(queryClient, teamSlug);
      onAdded(member);
    },
  });
  const form = useAppForm({
    defaultValues: {
      roles: createTeamRoleSelection([TeamRole.Editor]),
      selectedIamId: null as string | null,
    },
    onSubmit: async ({ value }) => {
      const person = findSelectedPerson(value.selectedIamId);
      const roles = selectedTeamRoles(value.roles);
      if (
        !person ||
        roles.length === 0 ||
        peopleQuery.isFetching ||
        peopleQuery.isError ||
        addMutation.isPending
      ) {
        return;
      }
      try {
        await addMutation.mutateAsync({ iamId: person.iamId, roles });
      } catch {
        // Keep the selected person and roles available when adding fails.
      }
    },
  });
  const selectedIamId = useStore(
    form.store,
    (state) => state.values.selectedIamId
  );
  const isSubmitting = useStore(form.store, (state) => state.isSubmitting);
  const roleSelection = useStore(form.store, (state) => state.values.roles);
  const roles = selectedTeamRoles(roleSelection);
  const isPending = isSubmitting || addMutation.isPending;
  const selectedPerson = findSelectedPerson(selectedIamId);

  useEffect(() => {
    const dialog = dialogRef.current;
    const previousFocus = document.activeElement as HTMLElement | null;
    dialog?.showModal();

    return () => {
      dialog?.close();
      if (previousFocus?.isConnected) {
        previousFocus.focus?.();
      }
    };
  }, []);

  useEffect(() => {
    if (
      peopleQuery.error instanceof HttpError &&
      peopleQuery.error.status === 403
    ) {
      onAccessDenied();
    }
  }, [onAccessDenied, peopleQuery.error]);

  function searchPeople(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const query = searchText.trim();
    if (!query || isPending) {
      return;
    }

    form.setFieldValue('selectedIamId', null);
    addMutation.reset();
    if (query === submittedQuery) {
      void peopleQuery.refetch();
    } else {
      setSubmittedQuery(query);
    }
  }

  function searchAgain() {
    setSubmittedQuery(null);
    form.setFieldValue('selectedIamId', null);
    addMutation.reset();
    inputRef.current?.focus();
    inputRef.current?.select();
  }

  const canAdd =
    selectedPerson &&
    roles.length > 0 &&
    !peopleQuery.isFetching &&
    !peopleQuery.isError &&
    !isPending;
  let addError =
    'We could not add this team member. Search again to check their current details, then retry.';
  if (addMutation.error instanceof HttpError) {
    if (addMutation.error.status === 409) {
      addError =
        'This person is already a team member or is no longer eligible. Search again to check their current status.';
    } else if (addMutation.error.status === 400) {
      addError =
        'This person cannot be added. Search again to check their current status.';
    }
  }

  return (
    <dialog
      aria-describedby="add-team-member-description"
      aria-labelledby="add-team-member-title"
      className="modal"
      onCancel={(event) => {
        event.preventDefault();
        if (!isPending) {
          onClose();
        }
      }}
      ref={dialogRef}
    >
      <div className="modal-box max-w-2xl">
        <div className="mb-4 flex h-12 w-12 items-center justify-center rounded-xl bg-primary/10 text-primary">
          <UserPlusIcon aria-hidden="true" className="h-6 w-6" />
        </div>
        <h2
          className="text-2xl font-semibold text-primary"
          id="add-team-member-title"
        >
          Add a team member
        </h2>
        <p
          className="mt-2 text-base-content/80"
          id="add-team-member-description"
        >
          Find a person, review their details, and choose their roles on this
          team.
        </p>

        <form className="mt-6" onSubmit={searchPeople}>
          <label
            className="mb-2 block text-sm font-semibold text-base-content"
            htmlFor="team-person-search"
          >
            Email, IAM ID, or Kerberos ID
          </label>
          <div className="flex flex-col gap-3 sm:flex-row">
            <input
              autoComplete="off"
              className="input input-bordered w-full"
              disabled={isPending}
              id="team-person-search"
              maxLength={128}
              onChange={(event) => {
                setSearchText(event.target.value);
                setSubmittedQuery(null);
                form.setFieldValue('selectedIamId', null);
                addMutation.reset();
              }}
              placeholder="Enter a complete email or ID"
              ref={inputRef}
              required
              type="text"
              value={searchText}
            />
            <button
              className="btn btn-primary"
              disabled={
                !searchText.trim() || peopleQuery.isFetching || isPending
              }
              type="submit"
            >
              <MagnifyingGlassIcon aria-hidden="true" className="h-4 w-4" />
              {peopleQuery.isFetching ? 'Searching…' : 'Search'}
            </button>
          </div>
          <p className="mt-2 text-sm text-base-content/70">
            Use the exact email address or ID. Names and partial matches are not
            searched.
          </p>
        </form>

        <div aria-live="polite" className="mt-5">
          {submittedQuery && peopleQuery.isFetching && (
            <p className="text-base-content/80" role="status">
              Searching for a matching person…
            </p>
          )}
          {submittedQuery && peopleQuery.isError && (
            <p className="alert alert-soft alert-error" role="alert">
              We could not search for that person. Please try again.
            </p>
          )}
          {people &&
            !peopleQuery.isFetching &&
            !peopleQuery.isError &&
            (people.length === 0 ? (
              <p className="rounded-lg bg-base-200 p-4" role="status">
                No people matched that email, IAM ID, or Kerberos ID.
              </p>
            ) : (
              <fieldset>
                <legend className="mb-3 font-semibold text-base-content">
                  {people.length === 1
                    ? 'Review the matching person'
                    : 'Select a matching person'}
                </legend>
                {people.length === 10 && (
                  <p className="mb-3 text-sm text-base-content/80">
                    Showing the first 10 matches. Search by IAM ID or Kerberos
                    ID to narrow the results.
                  </p>
                )}
                <div className="space-y-3">
                  {people.map((person) => (
                    <label
                      className={`flex gap-3 rounded-sm border p-4 ${selectedPerson?.iamId === person.iamId ? 'border-primary bg-primary/5' : 'border-base-300'}`}
                      key={person.iamId}
                    >
                      <input
                        aria-label={person.name}
                        checked={selectedPerson?.iamId === person.iamId}
                        className="radio radio-primary mt-1 shrink-0"
                        disabled={
                          person.roles.length > 0 ||
                          !person.isActive ||
                          isPending
                        }
                        form="add-team-member-form"
                        name="team-person"
                        onChange={() => {
                          form.setFieldValue('selectedIamId', person.iamId);
                          addMutation.reset();
                        }}
                        type="radio"
                        value={person.iamId}
                      />
                      <div className="min-w-0">
                        <p className="font-semibold">{person.name}</p>
                        <dl className="mt-2 grid gap-x-6 gap-y-2 sm:grid-cols-[auto_1fr]">
                          <dt className="text-sm font-normal text-base-content/75">Email</dt>
                          <dd className="break-all text-base font-normal text-base-content">
                            {person.email || 'Not available'}
                          </dd>
                          <dt className="text-sm font-normal text-base-content/75">IAM ID</dt>
                          <dd className="text-base font-normal text-base-content">
                            {person.iamId}
                          </dd>
                          <dt className="text-sm font-normal text-base-content/75">
                            Kerberos ID
                          </dt>
                          <dd className="text-base font-normal text-base-content">
                            {person.kerberos || 'Not available'}
                          </dd>
                        </dl>
                        {person.roles.length > 0 && (
                          <p className="mt-3 text-sm font-medium">
                            Already a team member (
                            {person.roles
                              .map((role) => teamRoleLabels[role])
                              .join(', ')}
                            )
                          </p>
                        )}
                        {!person.isActive && (
                          <p className="mt-3 text-sm text-error">
                            This user is inactive and cannot be added.
                          </p>
                        )}
                      </div>
                    </label>
                  ))}
                </div>
              </fieldset>
            ))}
        </div>

        <form
          className="mt-6"
          id="add-team-member-form"
          onSubmit={(event) => {
            event.preventDefault();
            event.stopPropagation();
            void form.handleSubmit();
          }}
        >
          <TeamRoleFields
            disabled={isPending}
            error={roles.length === 0 ? 'Select at least one role.' : undefined}
            fields="roles"
            form={form}
            includeViewer={false}
            onChange={() => addMutation.reset()}
          />
        </form>

        {addMutation.isError && (
          <p className="alert alert-soft alert-error mt-4" role="alert">
            {addError}
          </p>
        )}

        <div className="modal-action flex-wrap">
          <button
            className="btn btn-ghost"
            disabled={isPending}
            onClick={onClose}
            type="button"
          >
            Cancel
          </button>
          {submittedQuery && (
            <button
              className="btn btn-outline"
              disabled={isPending}
              onClick={searchAgain}
              type="button"
            >
              Search again
            </button>
          )}
          <button
            className="btn btn-primary"
            disabled={!canAdd}
            form="add-team-member-form"
            type="submit"
          >
            {isPending ? 'Adding…' : 'Add member'}
          </button>
        </div>
      </div>
    </dialog>
  );
}
