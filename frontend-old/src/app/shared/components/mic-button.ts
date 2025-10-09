// import { Component, EventEmitter, Input, Output } from '@angular/core';
// import { CommonModule } from '@angular/common';
 
// @Component({
//   selector: 'app-mic-button',
//   standalone: true,
//   imports: [CommonModule],
//   templateUrl: './mic-button.html',
//   styleUrls: ['./mic-button.css']
// })
// export class MicButtonComponent {
//   @Input() busy = false;
//   @Output() clicked = new EventEmitter<void>();
// }


import { Component, EventEmitter, Input, Output } from '@angular/core';

import { CommonModule } from '@angular/common';

@Component({

  selector: 'app-mic-button',

  standalone: true,

  imports: [CommonModule],

  templateUrl: './mic-button.html',

  styleUrls: ['./mic-button.css']

})

export class MicButtonComponent {

  @Input() busy = false;

  @Input() listening = false;

  @Output() start = new EventEmitter<void>();

  @Output() stop = new EventEmitter<void>();

  onClick() {

    if (this.busy) return;

    this.listening ? this.stop.emit() : this.start.emit();

  }

}
 