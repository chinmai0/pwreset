import { inject } from '@angular/core';
import { Router, CanActivateFn } from '@angular/router';
import { AppStateService } from '../services/app-state.service';
import { ToastService } from '../services/toast.service';

export const hasEmailGuard: CanActivateFn = (route, state) => {
  const appState = inject(AppStateService);
  const router = inject(Router);
  const toast = inject(ToastService);

  if (appState.hasUserEmail()) {
    return true;
  }

  toast.warn('Please provide your email first');
  return router.createUrlTree(['/request']);
};

