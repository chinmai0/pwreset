import { Component, inject, effect } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ToastService } from '../../core/services/toast.service';
 
@Component({
  selector: 'app-toast',
  standalone: true,
  imports: [CommonModule],
  templateUrl: './toast.html',
  styleUrls: ['./toast.css']
})
export class ToastComponent {
  private toastService = inject(ToastService);
  toast = this.toastService.toast;
 
  constructor() {
    // Backward compatibility: expose toast function on window
    (window as any).toast = (m: string) => this.toastService.info(m);
  }

  close() {
    this.toastService.clear();
  }
}