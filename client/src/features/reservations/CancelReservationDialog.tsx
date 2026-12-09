import { useEffect, useRef, type RefObject } from 'react';
import type { UpcomingReservation } from '@/queries/reservations.ts';

const dateFormatter = new Intl.DateTimeFormat('en-US', {
  day: 'numeric',
  month: 'long',
  weekday: 'long',
  year: 'numeric',
});

const timeFormatter = new Intl.DateTimeFormat('en-US', {
  hour: 'numeric',
  minute: '2-digit',
});

export function CancelReservationDialog({
  errorMessage,
  isPending,
  onClose,
  onConfirm,
  reservation,
  restoreFocusRef,
}: {
  errorMessage: string | null;
  isPending: boolean;
  onClose: () => void;
  onConfirm: () => void;
  reservation: Pick<
    UpcomingReservation,
    'building' | 'end' | 'resourceName' | 'start'
  >;
  restoreFocusRef: RefObject<HTMLElement | null>;
}) {
  const dialogRef = useRef<HTMLDialogElement>(null);
  const cancelRef = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    const dialog = dialogRef.current;
    const previousFocus = document.activeElement as HTMLElement | null;
    const fallbackFocus = restoreFocusRef.current;
    dialog?.showModal();
    cancelRef.current?.focus();
    return () => {
      dialog?.close();
      if (previousFocus?.isConnected) {
        previousFocus.focus?.();
      } else if (fallbackFocus?.isConnected) {
        fallbackFocus.focus();
      }
    };
  }, [restoreFocusRef]);

  return (
    <dialog
      aria-describedby="cancel-reservation-description"
      aria-labelledby="cancel-reservation-title"
      className="modal"
      onCancel={(event) => {
        event.preventDefault();
        if (!isPending) {
          onClose();
        }
      }}
      onClick={(event) => {
        if (event.target === event.currentTarget && !isPending) {
          onClose();
        }
      }}
      ref={dialogRef}
    >
      <div className="modal-box max-w-2xl">
        <h2
          className="text-2xl font-semibold text-primary"
          id="cancel-reservation-title"
        >
          Cancel reservation?
        </h2>
        <p
          className="mt-3 text-base-content/80"
          id="cancel-reservation-description"
        >
          Do you want to cancel your reservation for {reservation.resourceName}?
        </p>
        <div className="mt-5 rounded-sm border border-base-300 bg-base-200 p-4">
          <p className="font-semibold">{reservation.resourceName}</p>
          <p className="mt-1 text-sm text-base-content/80">
            {reservation.building}
          </p>
          <p className="mt-2 text-sm text-base-content/80">
            {dateFormatter.format(new Date(reservation.start))} ·{' '}
            {timeFormatter.format(new Date(reservation.start))}–
            {timeFormatter.format(new Date(reservation.end))}
          </p>
        </div>
        {errorMessage && (
          <p className="mt-4 text-error" role="alert">
            {errorMessage}
          </p>
        )}
        <div className="modal-action">
          <button
            className="btn btn-ghost"
            disabled={isPending}
            onClick={onClose}
            ref={cancelRef}
            type="button"
          >
            Keep reservation
          </button>
          <button
            className="btn btn-error"
            disabled={isPending}
            onClick={onConfirm}
            type="button"
          >
            {isPending ? 'Canceling…' : 'Confirm cancellation'}
          </button>
        </div>
      </div>
    </dialog>
  );
}
