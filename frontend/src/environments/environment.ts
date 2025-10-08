// export const environment = {
//   production: false,
//   apiBase: '/api',
//   appInsightsConnectionString: ''
// };

export const environment = {
  production: false,
  apiBase: '/api',
  appInsightsConnectionString: '',
  
  // Speech config
  speechRecognitionLanguage: 'en-IN',
  speechSynthesisVoice: 'en-IN-NeerjaNeural',
  
  // Timeouts and durations
  toastDuration: {
    info: 3000,
    success: 3000,
    warn: 4000,
    error: 5000
  },
  
  // Feature flags
  enableVoiceConfirmation: true
};