export function QueryFeedback({
  error,
  loading,
  retry,
}: {
  error?: boolean;
  loading?: boolean;
  retry: () => unknown;
}) {
  if (error)
    {return (
      <div className="content-container py-8" role="alert">
        <p>We could not load this information. Please try again.</p>
        <button
          className="btn btn-sm mt-3"
          onClick={() => {
            void retry();
          }}
          type="button"
        >
          Try again
        </button>
      </div>
    );}
  if (loading)
    {return (
      <p className="content-container py-8" role="status">
        Loading…
      </p>
    );}
  return null;
}
