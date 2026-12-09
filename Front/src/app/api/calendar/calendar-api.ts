import { Injectable, inject } from '@angular/core';
import { Api } from '../core';
import type { CalendarItem, CalendarOptions, CalendarQuery, ConflictCheck, ConflictCheckRequest, SaveEvent } from '../../interfaces/calendar';

@Injectable({ providedIn: 'root' })
export class CalendarApi {
  private readonly api = inject(Api);

  items(query: CalendarQuery) {
    return this.api.get<CalendarItem[]>('/calendar', query);
  }

  options() {
    return this.api.get<CalendarOptions>('/calendar/options');
  }

  conflicts(body: ConflictCheckRequest) {
    return this.api.post<ConflictCheck>('/calendar/conflicts', body);
  }

  save(id: string | null, body: SaveEvent) {
    return id ? this.api.put<string>(`/calendar/events/${id}`, body) : this.api.post<string>('/calendar/events', body);
  }

  cancel(id: string, reason: string | null) {
    return this.api.post<void>(`/calendar/events/${id}/cancel`, { reason });
  }
}
