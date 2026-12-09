export type VisitStatus = 'Pending' | 'Traveling' | 'Started' | 'Done' | 'Rescheduled' | 'Cancelled';

export interface Visit {
  id: string;
  code: string;
  customerId: string;
  customer: string;
  customerPhone: string | null;
  contactName: string | null;
  address: string;
  city: string;
  province: string;
  reason: string;
  visitType?: string | null;
  assignedUserId: string;
  assigned: string;
  date: string;
  time: string;
  status: VisitStatus;
  startedAt: string | null;
  completedAt: string | null;
  result: string | null;
  nextAction: string | null;
  notes: { text: string; at: string; by: string }[];
  attachments: { fileName: string; at: string; by: string }[];
  canAct: boolean;
}

export interface VisitsSummary {
  open: number;
  done: number;
  rescheduledOrCancelled: number;
  outsideMainCity: number;
  outsideCities: string[];
  mainCity: string | null;
  byStatus: { name: VisitStatus; value: number }[];
  byPerson: { name: string; value: number }[];
  byProvince: { name: string; value: number }[];
  byMonth: { name: string; value: number }[];
  upcoming: Visit[];
}

export interface VisitOptions {
  customers: {
    id: string;
    name: string;
    idNumber: string;
    address: string | null;
    city: string | null;
    phone: string | null;
  }[];
  people: { id: string; name: string; role: string }[];
  provinces: string[];
  places?: { id: string; name: string; address: string | null; city: string | null }[];
}

export interface VisitQuery {
  assignedUserId?: string;
  status?: string;
  province?: string;
  from?: string;
  to?: string;
  openOnly?: boolean;
  withNextAction?: boolean;
}

export interface CreateVisit {
  visitType: string;
  placeType: 'Customer' | 'Branch' | 'Other';
  branchId: string | null;
  customerId: string;
  address: string | null;
  city: string | null;
  province: string | null;
  reason: string;
  assignedUserId: string;
  date: string;
  time: string;
}

export interface VisitProgress {
  result: string | null;
  nextAction: string | null;
  note: string | null;
}

export interface CompleteVisit {
  result: string;
  nextAction: string | null;
  note: string | null;
}

export interface RescheduleVisit {
  date: string;
  time: string;
  reason: string | null;
}

export interface CreateVisitFollowUp {
  description: string;
  dueOn: string;
}
