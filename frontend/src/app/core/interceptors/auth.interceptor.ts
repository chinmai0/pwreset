import { HttpInterceptorFn } from '@angular/common/http';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const headers: Record<string, string> = { 'X-App-Client': 'VoicingAI' };
  const cloned = req.clone({ setHeaders: headers });
  return next(cloned);
};
