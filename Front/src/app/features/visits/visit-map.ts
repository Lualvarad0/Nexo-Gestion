import { Component, ElementRef, afterNextRender, effect, inject, input, output, signal, viewChild, DestroyRef } from '@angular/core';
import * as L from 'leaflet';

export interface Point { latitud: number; longitud: number }
interface Stop { latitud: number | null; longitud: number | null; cliente: string }

@Component({
  selector: 'nx-visit-map',
  template: '<div #canvas role="region" aria-label="Mapa de visitas"></div>',
  styles: [':host,div{display:block;isolation:isolate}div{height:260px;border-radius:10px}']
})
export class VisitMap {
  readonly stops = input<Stop[]>([]);
  readonly pick = input(false);
  readonly marked = output<Point>();
  private readonly canvas = viewChild.required<ElementRef<HTMLElement>>('canvas');
  private readonly map = signal<L.Map | null>(null);
  constructor() {
    const destroy = inject(DestroyRef);
    afterNextRender(() => {
      const el = this.canvas().nativeElement;
      const map = L.map(el, { scrollWheelZoom: false }).setView([-2.19, -79.89], 12);
      void import('@maplibre/maplibre-gl-leaflet').then(({ maplibreGL }) => {
        if (destroy.destroyed) return;
        const layer = maplibreGL({
          style: 'https://tiles.openfreemap.org/styles/liberty',
          interactive: false
        });
        layer.addTo(map);
      });
      const observer = new ResizeObserver(() => map.invalidateSize());
      observer.observe(el);
      if (this.pick()) map.on('click', ({ latlng }) => {
        const p = latlng.wrap();
        this.marked.emit({ latitud: p.lat, longitud: p.lng });
      });
      this.map.set(map);
      destroy.onDestroy(() => { observer.disconnect(); map.remove(); });
    });
    effect(cleanup => {
      const map = this.map();
      if (!map) return;
      const group = L.layerGroup().addTo(map);
      cleanup(() => { group.remove(); });
      const points: L.LatLngTuple[] = [];
      const pins = new Map<string, { pos: L.LatLngTuple; numbers: number[]; labels: string[] }>();
      this.stops().forEach((s, i) => {
        if (s.latitud == null || s.longitud == null) return;
        const pos: L.LatLngTuple = [s.latitud, s.longitud];
        points.push(pos);
        const key = pos.join(',');
        const pin = pins.get(key) ?? { pos, numbers: [], labels: [] };
        pin.numbers.push(i + 1);
        pin.labels.push(s.cliente);
        pins.set(key, pin);
      });
      pins.forEach(({ pos, numbers, labels }) => {
        const caption = numbers.join(' · ');
        const width = Math.max(30, caption.length * 7 + 16);
        const label = document.createElement('span');
        label.textContent = labels.join(' · ');
        L.marker(pos, { title: label.textContent, icon: L.divIcon({ className: 'visit-pin', iconSize: [width,30],
          html: '<b style="display:grid;place-items:center;width:' + width + 'px;height:30px;border:3px solid white;border-radius:16px;background:#2563eb;color:white">' + caption + '</b>' }) })
          .bindTooltip(label).addTo(group);
      });
      if (points.length > 1) L.polyline(points, { dashArray: '4 8', weight: 3, color: '#2563eb' }).addTo(group);
      if (points.length) map.fitBounds(points, { padding: [30,30], maxZoom: 16 });
    });
  }
}

@Component({
  selector: 'nx-visit-picker',
  imports: [VisitMap],
  template: `
    <button class="btn btn-secondary" type="button" (click)="visible.set(!visible())">Marcar ubicación</button>
    @if (visible()) {
      <p>Selecciona el punto de la visita en el mapa.</p>
      <nx-visit-map [pick]="true" [stops]="points()" (marked)="select($event)" />
    }
    @if (points()[0]; as p) { <small>{{ p.latitud.toFixed(5) }}, {{ p.longitud.toFixed(5) }}</small> }
  `
})
export class VisitPicker {
  readonly visible = signal(false);
  readonly points = signal<(Point & { cliente: string })[]>([]);
  readonly marked = output<Point>();
  protected select(point: Point) {
    this.points.set([{ ...point, cliente: 'Ubicación' }]);
    this.marked.emit(point);
  }
}
