/** Ein Teil der Punkte, die ein Spieler bei einem Einsatz ab 60 Minuten holt. */
export interface ForecastFactor {
  key: string;
  label: string;
  points: number;
}

/** Prognose für das nächste Spiel eines Spielers; ältere Server schicken sie nicht. */
export interface PointsForecast {
  /** Mit allen Einsatzchancen verrechnet. */
  expectedPoints: number;
  /** Wenn er mindestens 60 Minuten spielt. */
  pointsIfPlaying: number;
  /** Von `low` bis `high` liegen zwei von drei solchen Einsätzen. */
  low: number;
  high: number;
  /** Chance auf mindestens 60 Minuten, 0–1. */
  startProbability: number;
  /** Chance auf einen kürzeren Einsatz, 0–1. */
  substituteProbability: number;
  substitutePoints: number;
  factors: ForecastFactor[];
  match: {
    matchdayNumber: number;
    kickoffAt: string;
    opponentTeamName: string | null;
    isHome: boolean;
    /** Die Siegchance stammt aus Wettquoten, sonst aus den bisherigen Ergebnissen. */
    hasOdds: boolean;
  } | null;
}

const REASONS: Record<string, string> = {
  form: 'Einsätze ab 60 Minuten aus dieser und der letzten Saison',
  chances: 'Tore im Vergleich zu seinen Torchancen',
  penalties: 'Wie oft er künftig schießt, statt wie viele er schon hatte',
  setPieces: 'Tritt Ecken oder Freistöße',
  midweek: 'Sein Verein hat wenige Tage vorher gespielt',
};

/** Erklärung zu einem Teil der Prognose; null, wenn der Name reicht. */
export function forecastReason(factor: ForecastFactor, forecast: PointsForecast): string | null {
  if (factor.key === 'opponent') {
    return forecast.match?.hasOdds ? 'Siegchance laut Wettquoten' : 'Siegchance nach den bisherigen Ergebnissen';
  }
  return REASONS[factor.key] ?? null;
}
