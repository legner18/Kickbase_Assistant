/**
 * Bilder von Kickbases Bilder-CDN: Vereinswappen und Spielerfotos. Das sind statische Dateien ohne
 * Anmeldung, also keine Aufrufe der Kickbase-Api. Die Adressen ergeben sich aus den Ids, die die App
 * ohnehin hat (geprüft 12/2026: `pool/teams/{id}.png` für alle Vereine, `pool/playersbig/{id}.png`
 * für die meisten Spieler – fehlt ein Foto, zeigen die Komponenten Initialen bzw. ein Kürzel).
 */
export const KICKBASE_CDN = 'https://kickbase.b-cdn.net';

/** Kickbase-Ids sind Zahlen; alles andere (z. B. Testdaten) bekommt kein Bild. */
function kickbaseId(id: string | number | null | undefined): string | null {
  const text = String(id ?? '').trim();
  return /^\d{1,10}$/.test(text) ? text : null;
}

/** Wappen (180 × 156 px, PNG mit Transparenz). */
export function teamCrestUrl(teamId: string | number | null | undefined): string | null {
  const id = kickbaseId(teamId);
  return id ? `${KICKBASE_CDN}/pool/teams/${id}.png` : null;
}

/** Freigestelltes Spielerfoto (1100 × 800 px, rund 120 kB). */
export function playerPhotoUrl(playerId: string | number | null | undefined): string | null {
  const id = kickbaseId(playerId);
  return id ? `${KICKBASE_CDN}/pool/playersbig/${id}.png` : null;
}

/** "Tim Sturm" → "TS", "Pelé" → "PE", leer → "?". */
export function playerInitials(name: string | null | undefined): string {
  const words = (name ?? '')
    .split(/[\s\-]+/)
    .map((word) => word.replace(/[^\p{L}]/gu, ''))
    .filter((word) => word.length > 0);
  if (words.length === 0) {
    return '?';
  }
  if (words.length === 1) {
    return words[0].slice(0, 2).toUpperCase();
  }
  return (words[0][0] + words[words.length - 1][0]).toUpperCase();
}
