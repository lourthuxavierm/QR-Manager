import { useState } from 'react';
import type { SortState } from '../components/DataTable/DataTable';
import { useDebounce } from './useDebounce';
import { usePagination } from './usePagination';

/** Search + paging + sort state for a list screen; `query` is ready to pass to a `useList` hook. */
export function useListState(initialPageSize = 25) {
  const [search, setSearchValue] = useState('');
  const debouncedSearch = useDebounce(search);
  const pagination = usePagination(initialPageSize);
  const [sort, setSortValue] = useState<SortState | null>(null);

  const setSearch = (value: string) => {
    setSearchValue(value);
    pagination.reset();
  };

  const setSort = (value: SortState) => {
    setSortValue(value);
    pagination.reset();
  };

  return {
    search,
    setSearch,
    sort,
    setSort,
    ...pagination,
    query: { page: pagination.page + 1, pageSize: pagination.pageSize, search: debouncedSearch || undefined,
      ...(sort && { sortBy: sort.by, sortDirection: sort.direction }) },
  };
}

export type ListState = ReturnType<typeof useListState>;
