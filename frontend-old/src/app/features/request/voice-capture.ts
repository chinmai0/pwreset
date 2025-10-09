import { Component } from '@angular/core';
import { SpeechService } from '../../core/services/speech';
@Component({
selector: 'app-voice-capture',
standalone: true,
templateUrl: './voice-capture.html',
styleUrls: ['./voice-capture.css']
})
export class VoiceCaptureComponent {
transcript: string = '';
response: string = '';
isListening: boolean = false;
constructor(private speechService: SpeechService) {}
async startListening() {
this.isListening = true;
try {
this.transcript = await this.speechService.startListening();
this.isListening = false;
// Call backend API for processing transcript
const res = await fetch('http://127.0.0.1:7071/api/process-text', {
method: 'POST',
headers: { 'Content-Type': 'application/json' },
body: JSON.stringify({ text: this.transcript })
});
const data = await res.json();
this.response = data.reply || 'No response from backend';
await this.speechService.speakText(this.response);
} catch (err) {
console.error(err);
this.isListening = false;
}
}
}