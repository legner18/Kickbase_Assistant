import { formatDate, formatNumber } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Pipe, PipeTransform } from '@angular/core';

/** Beschriftung und Badge-Klasse zu einem Zustand. */
export interface StateBadge {
  text: string;
  css: string;
}

const DAY_MS = 86_400_000;

function startOfDay(date: Date): number {
  return new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime();
}

export function formatDay(date: Date, now: number): string {
  const today = new Date(now);
  switch (Math.round((startOfDay(date) - startOfDay(today)) / DAY_MS)) {
    case -1:
      return 'gestern';
    case 0:
      return 'heute';
    case 1:
      return 'morgen';
  }
  return formatDate(date, date.getFullYear() === today.getFullYear() ? 'dd.MM.' : 'dd.MM.yyyy', 'en-US');
}

export function formatWhen(value: string, now: number, dateOnly = false): string {
  if (dateOnly) {
    // Ein reines Datum ist ein Kalendertag; als Zeitpunkt gelesen läge es in UTC und rutschte um einen Tag.
    const [year, month, day] = value.slice(0, 10).split('-').map(Number);
    return formatDay(new Date(year, month - 1, day), now);
  }
  const date = new Date(value);
  return `${formatDay(date, now)} ${formatDate(date, 'HH:mm', 'en-US')}`;
}

export function formatDuration(milliseconds: number): string {
  if (milliseconds < 1_000) {
    return `${Math.round(milliseconds)} ms`;
  }
  if (milliseconds < 60_000) {
    return `${formatNumber(milliseconds / 1_000, 'de', '1.0-1')} s`;
  }
  const seconds = Math.round(milliseconds / 1_000);
  return seconds % 60 === 0 ? `${seconds / 60} Min.` : `${Math.floor(seconds / 60)} Min. ${seconds % 60} s`;
}

/** Laufzeit in der größten passenden Einheit: „6 Tage“, „5 Std.“, „12 Min.“. */
export function formatUptime(milliseconds: number): string {
  const minutes = Math.floor(milliseconds / 60_000);
  if (minutes < 60) {
    return `${minutes} Min.`;
  }
  const hours = Math.floor(minutes / 60);
  return hours < 24 ? `${hours} Std.` : formatCount(Math.floor(hours / 24), 'Tag', 'Tage');
}

// Geschützte Leerzeichen: Zahl und Einheit sollen in schmalen Kacheln nicht auseinanderbrechen.
export function formatPercent(percent: number): string {
  return `${formatNumber(percent, 'de', percent < 10 ? '1.0-1' : '1.0-0')}\u00a0%`;
}

export function formatLoad(load: number): string {
  return formatNumber(load, 'de', '1.2-2');
}

export function formatBytes(bytes: number): string {
  const units = ['B', 'kB', 'MB', 'GB', 'TB'];
  let value = bytes;
  let unit = 0;
  while (value >= 1024 && unit < units.length - 1) {
    value /= 1024;
    unit++;
  }
  return `${formatNumber(value, 'de', unit > 0 && value < 10 ? '1.0-1' : '1.0-0')}\u00a0${units[unit]}`;
}

export function formatCount(count: number, singular: string, plural: string): string {
  return `${formatNumber(count, 'de', '1.0-0')} ${count === 1 ? singular : plural}`;
}

export function describeError(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) {
      return 'Der Server ist gerade nicht erreichbar.';
    }
    if (typeof error.error?.detail === 'string') {
      return error.error.detail;
    }
    if (error.status === 403) {
      return 'Dieses Konto hat keine Admin-Rechte.';
    }
  }
  return 'Das hat nicht geklappt. Details stehen im Log der Api.';
}

/** „heute 10:05“, „gestern 22:10“, „12.12. 08:00“. Mit `now` bleibt die Angabe auch nach Mitternacht richtig. */
@Pipe({ name: 'when' })
export class WhenPipe implements PipeTransform {
  transform(value: string | null | undefined, now = Date.now(), dateOnly = false): string {
    return value ? formatWhen(value, now, dateOnly) : '–';
  }
}

@Pipe({ name: 'duration' })
export class DurationPipe implements PipeTransform {
  transform(milliseconds: number | null | undefined): string {
    return milliseconds === null || milliseconds === undefined ? '–' : formatDuration(milliseconds);
  }
}

@Pipe({ name: 'percentOf' })
export class PercentPipe implements PipeTransform {
  transform(percent: number): string {
    return formatPercent(percent);
  }
}

@Pipe({ name: 'bytes' })
export class BytesPipe implements PipeTransform {
  transform(bytes: number): string {
    return formatBytes(bytes);
  }
}
