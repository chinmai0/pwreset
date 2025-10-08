import { Component, Input } from '@angular/core';

@Component({
  selector: 'app-page-header',
  standalone: true,
  template: `
    <section class="card ghost" style="padding:0; margin-bottom:var(--space-4);">
      <div style="display:flex; align-items:end; justify-content:space-between; gap:16px; padding:16px">
        <div>
          <h1 style="margin:0">{{ title }}</h1>
          <p class="help" style="margin:6px 0 0">{{ subtitle }}</p>
        </div>
        <div class="row">
          <ng-content></ng-content>
        </div>
      </div>
      <hr style="border:none; border-top:1px solid var(--line); margin:0" />
    </section>
  `
})
export class PageHeaderComponent {
  @Input() title = '';
  @Input() subtitle = '';
}
