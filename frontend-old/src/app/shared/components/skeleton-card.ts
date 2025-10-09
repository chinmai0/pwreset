import { Component, Input } from '@angular/core';

@Component({
  selector: 'app-skeleton-card',
  standalone: true,
  template: `<div class="skeleton" [style.width.px]="width" [style.height.px]="height"></div>`,
  styles: [`
    .skeleton {
      border-radius: 12px;
      background: linear-gradient(90deg, #eee 25%, #f5f5f5 37%, #eee 63%);
      background-size: 400% 100%;
      animation: shimmer 1.2s ease-in-out infinite;
    }
    @keyframes shimmer { 0%{background-position:100% 0} 100%{background-position:0 0} }
  `]
})
export class SkeletonCardComponent {
  @Input() width = 320;
  @Input() height = 120;
}
