// import { Injectable } from '@angular/core';
// import { HttpClient } from '@angular/common/http';
// import { firstValueFrom } from 'rxjs';

// @Injectable({ providedIn: 'root' })
// export class SpeechService {
//   constructor(private http: HttpClient) {}

//   private getToken() {
//     return firstValueFrom(
//       this.http.get<{ token: string; region: string }>('http://localhost:7071/api/speech-token')
//     );
//   }

//   async recognizeOnce(language: string = 'en-IN'): Promise<string> {
//     const sdk = await import('microsoft-cognitiveservices-speech-sdk');
//     const { token, region } = await this.getToken();

//     const speechConfig = sdk.SpeechConfig.fromAuthorizationToken(token, region);
//     speechConfig.speechRecognitionLanguage = language;

//     const audioConfig = sdk.AudioConfig.fromDefaultMicrophoneInput();
//     const recognizer = new sdk.SpeechRecognizer(speechConfig, audioConfig);

//     return new Promise((resolve, reject) => {
//       recognizer.recognizeOnceAsync(
//         result => {
//           recognizer.close();
//           resolve(result.text || '');
//         },
//         error => {
//           recognizer.close();
//           reject(error);
//         }
//       );
//     });
//   }
// }




import { Injectable } from '@angular/core';

import { HttpClient } from '@angular/common/http';

import { firstValueFrom } from 'rxjs';
import { API_BASE } from './api-base';

import * as sdk from 'microsoft-cognitiveservices-speech-sdk';

@Injectable({ providedIn: 'root' })

export class SpeechService {

  private recognizer?: sdk.SpeechRecognizer;

  private recognizingText: string = '';

  constructor(private http: HttpClient) {}

private async getToken(): Promise<{ token: string; region: string }> {
  try {
    console.log('🔄 Requesting speech token from backend...');
    const response = await firstValueFrom(
      this.http.get<{ token: string; region: string }>(`${API_BASE}/speech-token`)
    );
    console.log('✅ Speech token received:', response);
    return response;
  } catch (error) {
    console.error('❌ Failed to fetch speech token:', error);
    throw error;
  }
}

  async startListening(language = 'en-IN'): Promise<void> {

    if (this.recognizer) return; // already running

    const { token, region } = await this.getToken();

    const speechConfig = sdk.SpeechConfig.fromAuthorizationToken(token, region);

    speechConfig.speechRecognitionLanguage = language;

    const audioConfig = sdk.AudioConfig.fromDefaultMicrophoneInput();

    this.recognizer = new sdk.SpeechRecognizer(speechConfig, audioConfig);

    this.recognizingText = '';

    this.recognizer.recognizing = (_, e) => {

      if (e.result?.text) {

        this.recognizingText = e.result.text;

        console.log('Partial:', e.result.text);

      }

    };

    this.recognizer.recognized = (_, e) => {

      if (e.result?.text) {

        this.recognizingText += ' ' + e.result.text;

        console.log('Recognized:', e.result.text);

      }

    };

    this.recognizer.canceled = (_, e) => {

      console.error('Canceled:', e.errorDetails);

    };

    this.recognizer.sessionStopped = () => {

      console.log('Session stopped');

    };

    console.log('🎙️ Started listening...');

    this.recognizer.startContinuousRecognitionAsync();

  }

  async stopListening(): Promise<string> {

    return new Promise((resolve) => {

      if (!this.recognizer) {

        resolve('');

        return;

      }

      console.log('⏹️ Stopping recognition...');

      this.recognizer.stopContinuousRecognitionAsync(() => {

        const finalText = this.recognizingText.trim();

        this.recognizer?.close();

        this.recognizer = undefined;

        console.log('Final recognized text:', finalText);

        resolve(finalText);

      });

    });

  }

}
 