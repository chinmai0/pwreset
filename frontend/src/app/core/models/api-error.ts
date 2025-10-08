export interface ApiError {
  code: string;
  message: string;
  details?: any;
  statusCode?: number;
}

export function createApiError(
  code: string,
  message: string,
  statusCode?: number,
  details?: any
): ApiError {
  return { code, message, statusCode, details };
}

export function isApiError(err: any): err is ApiError {
  return err && typeof err.code === 'string' && typeof err.message === 'string';
}

