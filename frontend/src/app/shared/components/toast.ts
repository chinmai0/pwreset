import { Component, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
 
@Component({
  selector: 'app-toast',
  standalone: true,
  imports: [CommonModule],
  templateUrl: './toast.html',
  styleUrls: ['./toast.css']
})
export class ToastComponent {
  message = signal<string | null>(null);
 
  constructor() {
    (window as any).toast = (m: string) => {
      this.message.set(m);
      setTimeout(() => this.message.set(null), 3000);
    };
  }
}