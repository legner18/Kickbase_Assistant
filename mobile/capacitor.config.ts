import type { CapacitorConfig } from '@capacitor/cli';

const config: CapacitorConfig = {
  appId: 'de.lukasegner.kickbaseassistant',
  appName: 'Kickbase Assistant',
  webDir: 'www',
  android: {
    // Nur HTTPS zum Server; die App selbst läuft unter https://localhost.
    allowMixedContent: false,
  },
  plugins: {
    // Anfragen an die Api gehen über den nativen HTTP-Stack. Dadurch braucht der Server keine
    // CORS-Freigabe für die App, und das Login-Cookie wird wie bei einer normalen App gespeichert.
    CapacitorHttp: {
      enabled: true,
    },
    CapacitorCookies: {
      enabled: true,
    },
    PushNotifications: {
      presentationOptions: ['badge', 'sound', 'alert'],
    },
    Keyboard: {
      resize: 'body',
    },
  },
};

export default config;
