import { isAxiosError } from 'axios';
import type { ApiResponse } from '../types';

/** Turns any value thrown by an API call into a message a user can read. */
export function getErrorMessage(error: unknown, fallback = 'The request failed.'): string {
  if (isAxiosError<ApiResponse<unknown>>(error)) {
    return error.response?.data?.message || error.message || fallback;
  }
  if (error instanceof Error && error.message) return error.message;
  if (typeof error === 'string' && error) return error;
  return fallback;
}

/** An API call that failed with an HTTP status (thrown by the apiClient response interceptor). */
export class ApiRequestError extends Error {
  readonly status: number | undefined;
  /** `errors` of the ApiResponse envelope, when the server sent any. */
  readonly errors: string[];
  /** Field key the server attached to a validation error, when it sent one. */
  readonly field: string | undefined;
  /** `data` of the error envelope, when the server sent one (problem payloads such as capability guards). */
  readonly data: unknown;

  constructor(message: string, status?: number, details?: { errors?: unknown; field?: unknown; data?: unknown }) {
    super(message);
    this.name = 'ApiRequestError';
    this.status = status;
    this.errors = Array.isArray(details?.errors) ? details.errors.filter((e): e is string => typeof e === 'string') : [];
    this.field = typeof details?.field === 'string' && details.field ? details.field : undefined;
    this.data = details?.data ?? null;
  }
}

/** HTTP status of a failed API call, when known. */
export function getErrorStatus(error: unknown): number | undefined {
  if (error instanceof ApiRequestError) return error.status;
  if (isAxiosError(error)) return error.response?.status;
  return undefined;
}

/** 409: the record changed since it was loaded, or the same request is still running. */
export const isConflictError = (error: unknown) => getErrorStatus(error) === 409;

/** 403 because the organization's plan does not include the feature or its limit is reached. */
export const isPlanLimit = (error: unknown) => error instanceof ApiRequestError && error.errors[0] === 'PLAN_LIMIT';
