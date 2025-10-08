export interface SpeechToken {
  token: string;
  region: string;
}

export interface SpeechCapabilities {
  hasRecognition: boolean;
  hasSynthesis: boolean;
  hasMicrophone: boolean;
}

