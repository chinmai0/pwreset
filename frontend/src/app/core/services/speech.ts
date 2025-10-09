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
  private activeRecognizer: SpeechSDK.SpeechRecognizer | null = null;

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
    this.activeRecognizer = recognizer;

    // Verbose diagnostics to help troubleshoot "listening but nothing happens"
    // These handlers are no-ops in production but very helpful during dev.
    try {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      (recognizer as any).sessionStarted = (_s: unknown, e: unknown) => console.debug('[Speech] sessionStarted', e);
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      (recognizer as any).recognizing = (_s: unknown, e: any) => console.debug('[Speech] recognizing', e?.result?.text);
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      (recognizer as any).recognized = (_s: unknown, e: any) => console.debug('[Speech] recognized', e?.result?.text);
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      (recognizer as any).canceled = (_s: unknown, e: unknown) => console.warn('[Speech] canceled', e);
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      (recognizer as any).sessionStopped = (_s: unknown, e: unknown) => console.debug('[Speech] sessionStopped', e);
    } catch {
      // Swallow event attachment issues silently; not critical for functionality
    }

    return new Promise((resolve, reject) => {
      recognizer.recognizeOnceAsync(result => {
        try {
          if (result.reason === SpeechSDK.ResultReason.RecognizedSpeech) {
            resolve(result.text);
            return;
          }
          // Surface rich cancellation details when available
          const details = SpeechSDK.CancellationDetails.fromResult(result);
          const reasonLabel = SpeechSDK.ResultReason[result.reason] ?? 'Unknown';
          const msg = details?.errorDetails
            ? `Speech not recognized. Reason: ${reasonLabel}. Details: ${details.errorDetails}`
            : `Speech not recognized. Reason: ${reasonLabel}.`;
          reject(msg);
        } finally {
          recognizer.close();
          if (this.activeRecognizer === recognizer) this.activeRecognizer = null;
        }
      }, error => {
        try {
          console.error('[Speech] recognizeOnce error', error);
          reject(error);
        } finally {
          recognizer.close();
          if (this.activeRecognizer === recognizer) this.activeRecognizer = null;
        }
      });
    });
  }

  cancelListening(): void {
    try {
      if (this.activeRecognizer) {
        // Stop any in-flight recognizeOnce operation.
        this.activeRecognizer.close();
      }
    } finally {
      this.activeRecognizer = null;
    }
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