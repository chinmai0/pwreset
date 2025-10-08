import { Component, Input } from '@angular/core';
import { CommonModule } from '@angular/common';
type AlertType = 'info'|'success'|'warn'|'danger';
@Component({
selector: 'app-alert',
standalone: true,
imports: [CommonModule],
template: `<div class="alert" [ngClass]="'alert--' + type"><ng-content></ng-content></div>`
})
export class AlertComponent {
@Input() type: AlertType = 'info';
}