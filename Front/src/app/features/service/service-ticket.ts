import { CurrencyPipe, DatePipe, DOCUMENT } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  input,
  viewChild,
  type ElementRef,
} from '@angular/core';
import type { ServiceOrderDetail } from '../../interfaces/service';
import type { PrintProfile } from '../../interfaces/settings';

const sample = {
  code: 'ST-001',
  receivedAt: '2026-01-15T15:30:00Z',
  customer: { name: 'Cliente de ejemplo', idNumber: '0000000000', phone: '099 000 0000' },
  deviceType: 'Impresora',
  brand: 'Marca',
  model: 'Modelo',
  serialNumber: 'ABC123',
  accessories: 'Cable de alimentación',
  condition: 'Sin daños visibles',
  reportedIssue: 'El equipo enciende pero no imprime.',
  estimatedCost: 25,
  advancePaid: 10,
  advanceMethod: 'Efectivo',
  observations: null,
  receivedBy: { name: 'Recepción' },
  technician: { name: 'Técnico asignado' },
};

const ticketStyles = `
.ticket { color: #17202a; background: white; border: 1px solid #d0d5dd; border-radius: 6px; padding: 12px; font: 12px/1.35 Arial, sans-serif; overflow-wrap: anywhere; }
.ticket + .ticket { margin-top: 12px; }
.ticket-head { display: flex; align-items: flex-start; justify-content: space-between; flex-wrap: wrap; gap: 8px; border-bottom: 1px solid #d0d5dd; padding-bottom: 7px; }
.ticket-identity { display: flex; align-items: center; gap: 9px; min-width: 0; }
.ticket-logo { width: 40px; height: 40px; object-fit: contain; }
.ticket-initials { display: grid; place-items: center; width: 40px; height: 40px; border: 1px solid #d0d5dd; border-radius: 5px; flex: none; }
.ticket-copy { color: #475467; font-size: 10px; }
.ticket h3 { font: bold 16px/1.2 Arial, sans-serif; margin: 7px 0 2px; }
.ticket p { margin: 3px 0; }
.ticket dl { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 4px 12px; margin: 8px 0; }
.ticket dl .wide { grid-column: 1 / -1; }
.ticket dt { font-weight: bold; }
.ticket dd { margin: 0; white-space: pre-wrap; }
.ticket-terms { border-top: 1px solid #d0d5dd; padding-top: 4px; white-space: pre-wrap; }
.ticket-signatures { display: grid; grid-template-columns: repeat(2, 1fr); align-items: end; gap: 22px; padding-top: 20px; text-align: center; break-inside: avoid; }
.ticket-signatures span { border-top: 1px solid #667085; padding-top: 3px; }
.ticket-footer { color: #475467; white-space: pre-wrap; }
.ticket--single { box-sizing: border-box; aspect-ratio: 186 / 273; display: flex; flex-direction: column; padding: clamp(14px, 3vw, 28px); }
.ticket--single .ticket-head { padding-bottom: 13px; }
.ticket--single h3 { margin-top: 15px; font-size: 19px; }
.ticket--single dl { gap: 10px 16px; margin: 16px 0; }
.ticket--single .ticket-end { margin-top: auto; padding-top: 18px; }
.ticket--single .ticket-signatures { padding-top: 24px; }
@media print {
  @page { size: A4; margin: 12mm; }
  body { margin: 0; }
  .ticket { border-radius: 0; padding: 9px; }
  .ticket + .ticket { margin-top: 6mm; border-top-style: dashed; }
  .ticket--single { aspect-ratio: auto; min-height: 272mm; padding: 8mm; font-size: 13px; }
  .ticket--single .ticket-logo, .ticket--single .ticket-initials { width: 16mm; height: 16mm; }
  .ticket--single h3 { font-size: 23px; }
  .ticket--single dl { gap: 4mm 7mm; margin: 6mm 0; }
  .ticket--single .ticket-end { padding-top: 8mm; break-inside: avoid; }
  .ticket--single .ticket-signatures { padding-top: 15mm; }
}
`;

@Component({
  selector: 'nx-service-ticket',
  imports: [DatePipe, CurrencyPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './service-ticket.html',
  styles: [ticketStyles],
})
export class ServiceTicket {
  readonly profile = input.required<PrintProfile>();
  readonly order = input<ServiceOrderDetail>();
  readonly sampleDeviceType = input('Impresora');

  protected readonly data = computed(() => {
    const order = this.order();
    if (order) return order;
    const deviceType = this.sampleDeviceType();
    const technical = this.profile().technical;
    return {
      ...sample,
      ...(deviceType === 'Celular / tablet' ? {
        brand: 'Samsung',
        model: 'Galaxy A55',
        serialNumber: '352099001761481',
        accessories: 'Funda y cable USB-C',
        condition: 'Pantalla agrietada',
        reportedIssue: 'La pantalla enciende y el táctil no responde.',
      } : {}),
      deviceType,
      reviewFee:
        technical?.deviceFees.find(
          (fee) => fee.deviceType.toLowerCase() === deviceType.toLowerCase(),
        )?.amount ??
        technical?.generalReviewFee ??
        null,
    };
  });
  protected readonly copies = computed(() =>
    this.profile().serviceTicket.copies === 2 ? ['Cliente', 'Empresa'] : ['Cliente'],
  );
  private readonly document = inject(DOCUMENT);
  private readonly ticket = viewChild.required<ElementRef<HTMLElement>>('ticket');
  private frame: HTMLIFrameElement | undefined;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.frame?.remove());
  }

  async print(): Promise<void> {
    this.frame?.remove();
    const frame = this.document.createElement('iframe');
    frame.title = 'Impresión del comprobante';
    frame.tabIndex = -1;
    frame.setAttribute('aria-hidden', 'true');
    frame.style.cssText =
      'position:fixed;width:1px;height:1px;opacity:0;pointer-events:none;border:0';
    this.document.body.append(frame);
    const printDocument = frame.contentDocument;
    const printWindow = frame.contentWindow;
    if (!printDocument || !printWindow) {
      frame.remove();
      return;
    }

    this.frame = frame;
    printDocument.title = this.profile().serviceTicket.title;
    const style = printDocument.createElement('style');
    style.textContent = ticketStyles;
    printDocument.head.append(style);
    printDocument.body.append(printDocument.importNode(this.ticket().nativeElement, true));
    await Promise.all(
      [...printDocument.images].map((image) => image.decode().catch(() => undefined)),
    );
    if (!frame.isConnected) return;
    printWindow.addEventListener('afterprint', () => frame.remove(), { once: true });
    printWindow.focus();
    printWindow.print();
  }
}
