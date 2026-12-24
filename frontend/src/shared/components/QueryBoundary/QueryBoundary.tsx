import type { ReactNode } from 'react';
import { Alert, Button } from '@mui/material';
import { LoadingSpinner } from '../LoadingSpinner/LoadingSpinner';
import { EmptyState } from '../EmptyState/EmptyState';
import { getErrorMessage } from '../../../core/api/errors';

interface QueryLike<T> {
  data: T | undefined;
  isLoading: boolean;
  error: unknown;
  refetch?: () => unknown;
}

interface Props<T> {
  query: QueryLike<T>;
  /** Treat the data as empty; defaults to an empty-array check. */
  isEmpty?: (data: T) => boolean;
  empty?: { title?: string; description?: string; action?: { label: string; onClick: () => void } };
  loading?: ReactNode;
  children: (data: T) => ReactNode;
}

const defaultIsEmpty = (data: unknown) => Array.isArray(data) && data.length === 0;

/** Standard loading / error / empty handling around a TanStack query result. */
export function QueryBoundary<T>({ query, isEmpty = defaultIsEmpty, empty, loading, children }: Props<T>) {
  if (query.isLoading) return <>{loading ?? <LoadingSpinner />}</>;

  if (query.error) {
    return (
      <Alert
        severity="error"
        action={query.refetch
          ? <Button color="inherit" size="small" onClick={() => query.refetch?.()}>Retry</Button>
          : undefined}
      >
        {getErrorMessage(query.error, 'Could not load data.')}
      </Alert>
    );
  }

  if (query.data === undefined || isEmpty(query.data)) return <EmptyState {...empty} />;

  return <>{children(query.data)}</>;
}
