import { HttpInterceptorFn, HttpErrorResponse } from '@angular/common/http';
import { catchError, throwError } from 'rxjs';
import { inject } from '@angular/core';
import { ToastService } from '../services/toast.service';
import { createApiError, ApiError } from '../models/api-error';

export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  const toast = inject(ToastService);

  return next(req).pipe(
    catchError((err: HttpErrorResponse) => {
      console.error('[HTTP Error]', err);

      let apiError: ApiError;

      if (err.error && typeof err.error === 'object' && err.error.error) {
        // Backend returned structured error: { error: "message" }
        apiError = createApiError(
          err.status.toString(),
          err.error.error,
          err.status,
          err.error
        );
      } else if (err.error && typeof err.error === 'string') {
        apiError = createApiError(
          err.status.toString(),
          err.error,
          err.status
        );
      } else if (err.message) {
        apiError = createApiError(
          err.status?.toString() || 'UNKNOWN',
          err.message,
          err.status
        );
      } else {
        apiError = createApiError(
          'UNKNOWN',
          'An unexpected error occurred',
          err.status
        );
      }

      // Don't auto-toast for certain status codes (let components handle them)
      if (err.status !== 401 && err.status !== 404 && err.status !== 409) {
        toast.error(apiError.message);
      }

      return throwError(() => apiError);
    })
  );
};
