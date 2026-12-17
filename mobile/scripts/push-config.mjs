// Prüft vor jedem Build, ob android/app/google-services.json da ist, und schreibt das Ergebnis nach
// src/app/core/push-config.generated.ts. Ohne die Datei ist Firebase nicht eingerichtet; dann darf
// die App Push gar nicht erst anfragen, sonst stürzt sie beim Registrieren ab.
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const servicesFile = join(root, 'android', 'app', 'google-services.json');
const target = join(root, 'src', 'app', 'core', 'push-config.generated.ts');

const configured = existsSync(servicesFile);
const content =
  '// Erzeugt von scripts/push-config.mjs, nicht von Hand ändern.\n' +
  `export const PUSH_CONFIGURED = ${configured};\n`;

if (!existsSync(target) || readFileSync(target, 'utf8') !== content) {
  writeFileSync(target, content);
}
console.log(`Push (Firebase): ${configured ? 'eingerichtet' : 'nicht eingerichtet, google-services.json fehlt'}`);
