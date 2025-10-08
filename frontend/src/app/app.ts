import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { ToastComponent } from './shared/components/toast';
import { TelemetryService } from './core/services/telemetry';
import { HttpClient } from '@angular/common/http';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive, ToastComponent],
  template: `
    <div class="app-shell">
      <header class="app-topbar">
        <a routerLink="/" class="brand">Voicing AI Assistant</a>
        <nav class="row">
          <a routerLink="/" routerLinkActive="badge">Home</a>
          <a routerLink="/request" routerLinkActive="badge">Request</a>
          <a routerLink="/status" routerLinkActive="badge">Status</a>
        </nav>
        <div class="topbar-right">
          <span class="avatar" title="Signed in">
            <span class="dot" aria-hidden="true"></span>
          </span>
          <button class="btn btn--ghost" (click)="toggleTheme()" aria-label="Toggle theme">
            <span>Theme</span>
          </button>
        </div>
      </header>
      <main class="container">
        <router-outlet></router-outlet>
      </main>
      <app-toast></app-toast>
    </div>
  `
})
export class AppComponent {
  private telemetry = inject(TelemetryService);
  private http = inject(HttpClient);

  constructor() {
    this.telemetry.trackEvent('app_loaded');
  }

  toggleTheme() {
    const isDark = document.body.classList.toggle('theme-dark');
    (window as any).toast?.(isDark ? 'Dark theme on' : 'Light theme on');
  }
}