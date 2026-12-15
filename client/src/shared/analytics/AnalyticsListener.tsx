import { useRouter } from '@tanstack/react-router';
import { useEffect } from 'react';

export function AnalyticsListener() {
  const router = useRouter();

  useEffect(() => {
    window.gtag?.('event', 'page_view', {
      page_path: window.location.pathname,
    });

    return router.subscribe('onResolved', ({ pathChanged, toLocation }) => {
      if (!pathChanged) {
        return;
      }

      window.gtag?.('event', 'page_view', {
        page_path: toLocation.pathname,
      });
    });
  }, [router]);

  return null;
}
