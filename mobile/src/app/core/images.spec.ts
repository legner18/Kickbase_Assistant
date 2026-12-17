import { playerInitials, playerPhotoUrl, teamCrestUrl } from './images';

describe('images', () => {
  it('baut Wappen- und Foto-Adressen aus Kickbase-Ids', () => {
    expect(teamCrestUrl('2')).toBe('https://kickbase.b-cdn.net/pool/teams/2.png');
    expect(teamCrestUrl(40)).toBe('https://kickbase.b-cdn.net/pool/teams/40.png');
    expect(playerPhotoUrl(' 10004 ')).toBe('https://kickbase.b-cdn.net/pool/playersbig/10004.png');
  });

  it('gibt für fremde Ids kein Bild', () => {
    expect(teamCrestUrl(null)).toBeNull();
    expect(teamCrestUrl('t1')).toBeNull();
    expect(playerPhotoUrl('p3')).toBeNull();
    expect(playerPhotoUrl('../1')).toBeNull();
  });

  it('bildet Initialen', () => {
    expect(playerInitials('Tim Sturm')).toBe('TS');
    expect(playerInitials('Jean-Luc Dompé')).toBe('JD');
    expect(playerInitials('Pelé')).toBe('PE');
    expect(playerInitials('')).toBe('?');
  });
});
