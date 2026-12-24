import { QueryClient } from '@tanstack/react-query';
import { getErrorStatus } from './errors';

export const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 30_000,
      // A 4xx answer won't change by asking again.
      retry: (count, error) => {
        const status = getErrorStatus(error);
        return (status === undefined || status >= 500) && count < 2;
      },
    },
  },
});
