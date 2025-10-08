import { Component, signal } from '@angular/core';
import { Router } from '@angular/router';
import { CommonModule } from '@angular/common';
import { SpeechService } from '../../core/services/speech';
import { MicButtonComponent } from '../../shared/components/mic-button';
import { PageHeaderComponent } from '../../shared/components/page-header';
import { AlertComponent } from '../../shared/components/alert';
@Component({
selector: 'app-voice-capture',
standalone: true,
imports: [CommonModule, PageHeaderComponent, AlertComponent, MicButtonComponent],
templateUrl: './voice-capture.html',
styleUrls: ['./voice-capture.css']
})
export class VoiceCaptureComponent {
transcript = signal('');
listening = signal(false);
busy = signal(false);
constructor(private speech: SpeechService, private router: Router) {}
async startRecording() {
try {
this.transcript.set('');
this.listening.set(true);
this.busy.set(false);
await this.speech.startListening('en-IN');
} catch (err) {
console.error('Start failed', err);
alert('Mic/Speech failed');
}
}
async stopRecording() {
try {
this.busy.set(true);
const text = await this.speech.stopListening();
this.transcript.set(text);
} catch (err) {
console.error('Stop failed', err);
alert('Mic/Speech failed');
} finally {
this.listening.set(false);
this.busy.set(false);
}
}
confirm() {
this.router.navigate(['/request/confirm'], {
state: { email: this.transcript() }
}).catch(err => console.error('Navigation error:', err));
}
}