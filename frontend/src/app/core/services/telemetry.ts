import { Injectable } from '@angular/core';

@Injectable({ providedIn: 'root' })
export class TelemetryService {
  trackEvent(name: string, props?: Record<string, any>) {
    console.log('[telemetry]', name, props ?? {});
  }
}
