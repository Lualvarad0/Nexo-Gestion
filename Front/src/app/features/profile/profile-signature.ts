import { AfterViewInit, ChangeDetectionStrategy, Component, DestroyRef, ElementRef, effect, inject, input, output, viewChild } from '@angular/core';

@Component({
  selector: 'nx-profile-signature',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <canvas #pad aria-label="Dibuja tu firma" (pointerdown)="start($event)" (pointermove)="draw($event)"
      (pointerup)="finish($event)" (pointercancel)="finish($event)" (lostpointercapture)="finish($event)"></canvas>
  `,
  styles: [`
    canvas { display: block; width: 100%; height: 110px; touch-action: none; cursor: crosshair; border: 1px dashed var(--color-line); border-radius: 10px; background: var(--color-muted); }
  `],
})
export class ProfileSignature implements AfterViewInit {
  readonly image = input<string | null>(null);
  readonly changed = output<string>();
  private readonly pad = viewChild<ElementRef<HTMLCanvasElement>>('pad');
  private readonly destroy = inject(DestroyRef);
  private pointer: number | null = null;
  private rendered: string | null | undefined;
  private revision = 0;

  constructor() {
    effect(() => {
      const source = this.image();
      if (source !== this.rendered) this.paint(source);
    });
  }

  ngAfterViewInit(): void {
    const observer = new ResizeObserver(() => {
      const canvas = this.pad()?.nativeElement;
      if (!canvas) return;
      const width = Math.max(1, Math.round(canvas.clientWidth * devicePixelRatio));
      const height = Math.max(1, Math.round(canvas.clientHeight * devicePixelRatio));
      if (canvas.width === width && canvas.height === height) return;
      canvas.width = width;
      canvas.height = height;
      this.paint(this.rendered ?? this.image());
    });
    const canvas = this.pad()?.nativeElement;
    if (canvas) observer.observe(canvas);
    this.destroy.onDestroy(() => observer.disconnect());
  }

  private paint(source: string | null): void {
    this.rendered = source;
    const revision = ++this.revision;
    const canvas = this.pad()?.nativeElement;
    if (!canvas) return;
    const context = canvas.getContext('2d');
    if (!context) return;
    context.clearRect(0, 0, canvas.width, canvas.height);
    if (!source) return;
    const image = new Image();
    image.onload = () => {
      if (revision !== this.revision) return;
      const scale = Math.min(canvas.width / image.width, canvas.height / image.height);
      const width = image.width * scale;
      const height = image.height * scale;
      context.drawImage(image, (canvas.width - width) / 2, (canvas.height - height) / 2, width, height);
    };
    image.src = source;
  }

  protected start(event: PointerEvent): void {
    if (this.pointer !== null || event.button !== 0) return;
    const canvas = this.pad()?.nativeElement;
    if (!canvas) return;
    const context = canvas.getContext('2d');
    if (!context) return;
    ++this.revision;
    this.pointer = event.pointerId;
    canvas.setPointerCapture(event.pointerId);
    const [x, y] = this.point(event);
    context.strokeStyle = getComputedStyle(canvas).getPropertyValue('--color-ink').trim() || '#171d2d';
    context.lineWidth = 2 * devicePixelRatio;
    context.lineCap = 'round';
    context.lineJoin = 'round';
    context.beginPath();
    context.moveTo(x, y);
    context.lineTo(x + .01, y);
    context.stroke();
  }

  protected draw(event: PointerEvent): void {
    if (event.pointerId !== this.pointer) return;
    const context = this.pad()?.nativeElement.getContext('2d');
    const [x, y] = this.point(event);
    context?.lineTo(x, y);
    context?.stroke();
  }

  protected finish(event: PointerEvent): void {
    if (event.pointerId !== this.pointer) return;
    this.pointer = null;
    const result = this.pad()?.nativeElement.toDataURL('image/png');
    if (!result) return;
    this.rendered = result;
    this.changed.emit(result);
  }

  private point(event: PointerEvent): [number, number] {
    const canvas = this.pad()?.nativeElement;
    if (!canvas) return [0, 0];
    const rect = canvas.getBoundingClientRect();
    return [
      (event.clientX - rect.left - canvas.clientLeft) * (canvas.width / canvas.clientWidth),
      (event.clientY - rect.top - canvas.clientTop) * (canvas.height / canvas.clientHeight),
    ];
  }
}
