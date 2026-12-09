export type ToolStatus = 'Available' | 'Assigned' | 'InField' | 'Maintenance' | 'Overdue';

export interface Tool {
  id: string;
  code: string;
  name: string;
  type: string;
  status: ToolStatus;
  location: string;
  responsibleId: string | null;
  responsibleName: string | null;
  assignedFrom: string | null;
  dueOn: string | null;
  history: { on: string; description: string }[];
}

export type SaveTool = Omit<Tool, 'id' | 'responsibleName' | 'history'>;

export interface ToolPerson {
  id: string;
  name: string;
}

export interface RepairStockItem {
  id: string;
  code: string;
  name: string;
  category: string;
  available: number;
}
