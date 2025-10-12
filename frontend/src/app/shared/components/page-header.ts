import { Component, Input } from '@angular/core';
import { CommonModule } from '@angular/common';

@Component({
  selector: 'app-page-header',
  standalone: true,
  imports: [CommonModule],
  template: `
    <section class="card ghost" style="padding:0; margin-bottom:var(--space-4);">
      <div style="display:flex; align-items:end; justify-content:space-between; gap:16px; padding:16px">
        <div>
          <h1 style="margin:0">{{ title }}</h1>
          <p class="help" style="margin:6px 0 0">{{ subtitle }}</p>
        </div>
        <div class="row">
          <button *ngIf="help" class="btn btn--ghost" (click)="helpOpen = !helpOpen" aria-label="Toggle info" [attr.aria-expanded]="helpOpen">
            <span>Info</span>
          </button>
          <ng-content></ng-content>
        </div>
      </div>
      <div *ngIf="helpOpen" style="padding:0 16px 16px;">
        <div class="alert alert--info">
          <div class="help">{{ help }}</div>
        </div>
      </div>
      <hr style="border:none; border-top:1px solid var(--line); margin:0" />
    </section>
  `
})
export class PageHeaderComponent {
  @Input() title = '';
  @Input() subtitle = '';
  @Input() help = '';
  helpOpen = false;
}
