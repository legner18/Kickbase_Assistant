# Kickbase Assistant – Android-App

Ionic + Angular + Capacitor. Holt alle Daten von der Kickbase-Assistant-Api (`backend/`).

## Einmalig einrichten

1. **Android Studio** installieren (bringt SDK und Java mit) und einmal starten, damit der
   Einrichtungs-Assistent das Android-SDK herunterlädt.
2. **Firebase für Push** (optional, ohne gibt es keine Benachrichtigungen):
   - In der [Firebase-Konsole](https://console.firebase.google.com/) ein Projekt anlegen
     (Google Analytics wird nicht gebraucht).
   - Android-App hinzufügen mit dem Paketnamen `de.lukasegner.kickbaseassistant`.
   - `google-services.json` herunterladen und nach `mobile/android/app/` legen. Die Datei ist in
     `.gitignore`, sie kommt nicht ins Repo.
   - Projekteinstellungen → Dienstkonten → „Neuen privaten Schlüssel generieren“. Diese JSON-Datei
     gehört auf den Server (geheim!) und wird dem Worker und der Api so bekannt gemacht:
     `Firebase__CredentialsPath=/pfad/zur/datei.json`.
3. `npm install`

## Bauen

```powershell
npm run apk
```

Das baut die Web-Dateien, kopiert sie ins Android-Projekt und erzeugt
`android/app/build/outputs/apk/debug/app-debug.apk`.

Zum Ausprobieren im Browser: `npm start -- --port 4300` und als Serveradresse
`http://localhost:5181` eingeben (die lokale Api braucht dann `Cors__AllowedOrigins__0=http://localhost:4300`).

## Aufs Handy

- **Per USB:** Am Handy Entwickleroptionen und USB-Debugging einschalten, Handy anschließen, dann
  `npx cap run android` (oder in Android Studio `npx cap open android` und ▶).
- **Ohne Kabel:** die APK aufs Handy schicken (z. B. Google Drive) und dort öffnen; Android fragt
  einmal, ob die App aus dieser Quelle installieren darf.

Beim ersten Start fragt die App nach der Serveradresse, also der Adresse, unter der die Web-App
läuft, und nach dem Kickbase-Konto (E-Mail + Passwort). Die Adresse wird nur auf dem Handy
gespeichert. Sitzungs-Token und, wenn „Passwort merken“ an ist, E-Mail und Passwort liegen
verschlüsselt im Android-Keystore (`capacitor-secure-storage-plugin`); läuft die Sitzung ab, meldet
sich die App damit selbst an. Neue Konten muss ein Admin unter „Mehr“ freigeben.
