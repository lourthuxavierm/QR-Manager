import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useNotify } from './useNotify';

interface Options<TInput, TResult> {
  save: (input: TInput) => Promise<TResult>;
  /** First parts of the query keys to load again, e.g. ['campaigns']. */
  refresh: string[];
  success?: string;
  onDone?: (result: TResult, input: TInput) => void;
}

/** A change: reload the affected lists, then confirm. The form shows the error next to its fields. */
export function useSave<TInput = void, TResult = unknown>({ save, refresh, success, onDone }: Options<TInput, TResult>) {
  const client = useQueryClient();
  const notify = useNotify();
  return useMutation({
    mutationFn: save,
    onSuccess: async (result, input) => {
      await Promise.all(refresh.map((key) => client.invalidateQueries({ queryKey: [key] })));
      if (success) notify.success(success);
      onDone?.(result, input);
    },
  });
}
