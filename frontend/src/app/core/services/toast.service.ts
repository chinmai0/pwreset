import { Injectable, signal } from '@angular/core';

export type ToastLevel = 'info' | 'success' | 'warn' | 'error';

export interface Toast {
  id: string;
  message: string;
  level: ToastLevel;
  duration: number;
}

@Injectable({ providedIn: 'root' })
export class ToastService {
  private toastSignal = signal<Toast | null>(null);
  readonly toast = this.toastSignal.asReadonly();
  
  private timeoutId: any = null;

  show(message: string, level: ToastLevel = 'info', duration = 3000) {
    if (!message) return;
    
    // Clear existing timeout
    if (this.timeoutId) {
      clearTimeout(this.timeoutId);
    }

    const toast: Toast = {
      id: Date.now().toString(),
      message,
      level,
      duration
    };

    this.toastSignal.set(toast);

    if (duration > 0) {
      this.timeoutId = setTimeout(() => {
        this.clear();
      }, duration);
    }
  }

  info(message: string, duration = 3000) {
    this.show(message, 'info', duration);
  }

  success(message: string, duration = 3000) {
    this.show(message, 'success', duration);
  }

  warn(message: string, duration = 4000) {
    this.show(message, 'warn', duration);
  }

  error(message: string, duration = 5000) {
    this.show(message, 'error', duration);
  }

  clear() {
    if (this.timeoutId) {
      clearTimeout(this.timeoutId);
      this.timeoutId = null;
    }
    this.toastSignal.set(null);
  }
}

