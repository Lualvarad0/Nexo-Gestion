export type CalendarItemKind = 'Event' | 'Visit' | 'ExpectedReception' | 'Reception' | 'SalePickup' | 'ServiceReady' | 'NationalHoliday' | 'Birthday' | 'CompanyAnniversary';
export type EventType = 'InternalMeeting' | 'InPersonMeeting' | 'VirtualMeeting' | 'CompanyEvent' | 'Holiday';

export interface CalendarPerson {
  id: string;
  name: string;
}

export interface CalendarItem {
  id: string;
  kind: CalendarItemKind;
  refId: string | null;
  code: string;
  title: string;
  type: string;
  area: string;
  date: string;
  start: string;
  end: string;
  allDay: boolean;
  responsibleId: string | null;
  responsible: string;
  participants: CalendarPerson[];
  guests: string[];
  customerId: string | null;
  customer: string | null;
  place: string | null;
  platform: string | null;
  link: string | null;
  resource: string | null;
  branchId: string | null;
  branch: string | null;
  status: string;
  informative: boolean;
  blocks: boolean;
  canEdit: boolean;
  notes: string | null;
}

export interface CalendarQuery {
  from: string;
  to: string;
  personId?: string;
  area?: string;
}

export interface CalendarOptions {
  people: CalendarPerson[];
  branches: CalendarPerson[];
  customers: CalendarPerson[];
  resources: string[];
  canCreateCompanyEvents: boolean;
}

export interface ConflictCheckRequest {
  date: string;
  start: string;
  end: string;
  allDay: boolean;
  responsibleId: string;
  participants: string[];
  resource: string | null;
  excludeEventId: string | null;
}

export interface ConflictCheck {
  conflicts: { title: string; date: string; start: string; end: string; why: string }[];
  suggestions: { date: string; start: string; end: string }[];
}

export interface SaveEvent {
  title: string;
  type: EventType;
  date: string;
  start: string;
  end: string;
  allDay: boolean;
  responsibleUserId: string;
  participants: string[];
  guests: { name: string; email: string }[];
  branchId: string | null;
  customerId: string | null;
  resource: string | null;
  platform: string | null;
  link: string | null;
  placeAddress: string | null;
  placeCity: string | null;
  placeReference: string | null;
  notes: string | null;
  notify: boolean;
}
