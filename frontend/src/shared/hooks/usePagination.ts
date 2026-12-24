import { useState } from 'react';

export function usePagination(initialPageSize = 25) {
  const [page, setPage] = useState(0);
  const [pageSize, setPageSize] = useState(initialPageSize);

  const handlePageChange = (newPage: number) => setPage(newPage);
  const handlePageSizeChange = (newSize: number) => { setPageSize(newSize); setPage(0); };
  const reset = () => { setPage(0); };

  return { page, pageSize, handlePageChange, handlePageSizeChange, reset };
}
