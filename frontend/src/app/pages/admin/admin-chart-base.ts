import { DestroyRef, Directive, ElementRef, Signal, computed, inject, signal } from '@angular/core';

/** Breite, Info-Feld und Tastatur der Diagramme im Admin-Bereich. Das Aussehen dazu steht in admin-chart.css. */
@Directive()
export abstract class AdminChartBase {
  /** Echte Breite in Pixeln: Mit fester viewBox wäre die Beschriftung am Handy unlesbar klein. */
  protected readonly width = signal(640);
  protected readonly activeIndex = signal<number | null>(null);

  /** Stelle jedes Datenpunkts auf der x-Achse. */
  protected abstract readonly centers: Signal<number[]>;

  protected readonly activeCenter = computed(() => {
    const index = this.activeIndex();
    return index === null ? null : (this.centers()[index] ?? null);
  });

  /** Das Info-Feld steht neben dem Punkt statt darüber, auf der Seite mit mehr Platz. */
  protected readonly tooltipLeft = computed(() => (this.activeCenter() ?? 0) > this.width() / 2);

  constructor() {
    const host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
    const observer = new ResizeObserver((entries) => {
      const width = Math.round(entries[0].contentRect.width);
      if (width > 0) {
        this.width.set(width);
      }
    });
    observer.observe(host);
    inject(DestroyRef).onDestroy(() => observer.disconnect());
  }

  protected onPointerMove(event: PointerEvent, chart: Element): void {
    const x = event.clientX - chart.getBoundingClientRect().left;
    const distances = this.centers().map((center) => Math.abs(center - x));
    this.activate(distances.indexOf(Math.min(...distances)));
  }

  protected onPointerLeave(event: PointerEvent): void {
    // Am Handy bleibt der angetippte Punkt stehen, bis woanders hingetippt wird (blur).
    if (event.pointerType !== 'touch') {
      this.activeIndex.set(null);
    }
  }

  protected onFocus(): void {
    if (this.activeIndex() === null) {
      this.activate(this.centers().length - 1);
    }
  }

  protected onArrow(event: Event, step: number): void {
    event.preventDefault();
    this.activate((this.activeIndex() ?? this.centers().length - 1) + step);
  }

  protected onBlur(): void {
    this.activeIndex.set(null);
  }

  private activate(index: number): void {
    this.activeIndex.set(Math.min(this.centers().length - 1, Math.max(0, index)));
  }
}
