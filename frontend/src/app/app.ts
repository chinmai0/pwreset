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
        <span class="brand">Voicing AI Assistant</span>
        <nav class="row">
          <a [routerLink]="['/']" routerLinkActive="badge" [routerLinkActiveOptions]="{ exact: true }">Home</a>
          <a routerLink="/request" routerLinkActive="badge">Request</a>
          <a routerLink="/status" routerLinkActive="badge">Get Password</a>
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
    const doc = document.documentElement;
    const isDark = doc.classList.toggle('theme-dark');
    try { sessionStorage.setItem('theme', isDark ? 'dark' : 'light'); } catch {}
    (window as any).toast?.(isDark ? 'Dark theme on' : 'Light theme on');
  }
}