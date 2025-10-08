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
import * as SpeechSDK from 'microsoft-cognitiveservices-speech-sdk';
import { getApiBase } from './api-base';
import { environment } from '../../../environments/environment';
import { SpeechToken } from '../models/speech.model';

@Injectable({ providedIn: 'root' })
export class SpeechService {
  private speechConfig: SpeechSDK.SpeechConfig | null = null;
  private synthesizer: SpeechSDK.SpeechSynthesizer | null = null;

  private async initSpeechConfig() {
    // Only fetch the token and create the config if it doesn't already exist.
    if (this.speechConfig) {
      return;
    }
    try {
      const response = await fetch(`${getApiBase()}/speech-token`);
      if (!response.ok) {
        throw new Error(`Failed to get speech token: ${response.statusText}`);
      }
      const data: SpeechToken = await response.json();
      this.speechConfig = SpeechSDK.SpeechConfig.fromAuthorizationToken(data.token, data.region);
      this.speechConfig.speechRecognitionLanguage = environment.speechRecognitionLanguage;
      this.speechConfig.speechSynthesisVoiceName = environment.speechSynthesisVoice;
    } catch (error) {
      console.error("Error initializing speech configuration:", error);
      // Invalidate config on error so it can be retried.
      this.speechConfig = null;
      throw error; // Re-throw the error to be caught by the calling function.
    }
  }

  async startListening(): Promise<string> {
    await this.initSpeechConfig();
    const audioConfig = SpeechSDK.AudioConfig.fromDefaultMicrophoneInput();
    const recognizer = new SpeechSDK.SpeechRecognizer(this.speechConfig!, audioConfig);

    return new Promise((resolve, reject) => {
      recognizer.recognizeOnceAsync(result => {
        recognizer.close(); // Clean up the recognizer.
        if (result.reason === SpeechSDK.ResultReason.RecognizedSpeech) {
          resolve(result.text);
        } else {
          // Provide a more descriptive error message.
          reject(`Speech could not be recognized. Reason: ${SpeechSDK.ResultReason[result.reason]}`);
        }
      }, error => {
        recognizer.close(); // Clean up on error as well.
        reject(error);
      });
    });
  }

  // --- THIS IS THE CORRECTED METHOD ---
  async speakText(text: string): Promise<void> {
    await this.initSpeechConfig();
    const audioConfig = SpeechSDK.AudioConfig.fromDefaultSpeakerOutput();
    this.synthesizer = new SpeechSDK.SpeechSynthesizer(this.speechConfig!, audioConfig);

    return new Promise((resolve, reject) => {
      this.synthesizer!.speakTextAsync(
        text,
        result => {
          this.synthesizer!.close(); // Clean up the synthesizer.
          if (result.reason === SpeechSDK.ResultReason.SynthesizingAudioCompleted) {
            resolve(); // Resolve the promise ONLY when speaking is complete.
          } else {
            reject(`Speech synthesis failed. Reason: ${SpeechSDK.ResultReason[result.reason]}`);
          }
        },
        error => {
          this.synthesizer!.close(); // Clean up on error.
          reject(error);
        }
      );
    });
  }
}