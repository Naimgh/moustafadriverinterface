// Shapes of the API (src/DeliveryTracker.Api/Contracts.cs). Days are "yyyy-MM-dd".

export interface Settings {
  companyName: string;
  currencyCode: string;
  currencySymbol: string;
  defaultDeliveryFee: number;
  timeZone: string;
}

export interface Me {
  id: string;
  userName: string;
  fullName: string;
  isAdmin: boolean;
  today: string;
  settings: Settings;
}

export interface SetupStatus {
  needsSetup: boolean;
  needsSetupKey: boolean;
  setupDisabled: boolean;
}

export interface Problem {
  title?: string;
  status?: number;
  detail?: string;
}

export interface Driver {
  id: number;
  name: string;
  phone: string;
  notes: string | null;
  commissionPerOrder: number | null;
  isActive: boolean;
}

export interface DriverInput {
  name: string;
  phone: string;
  notes: string | null;
  commissionPerOrder: number | null;
  isActive: boolean;
}

export interface Area {
  id: number;
  name: string;
  isActive: boolean;
}

export type OrderStatus = 'Assigned' | 'Delivered' | 'Returned';

export interface Order {
  id: number;
  orderDate: string;
  reference: string | null;
  customerName: string | null;
  customerPhone: string;
  areaId: number;
  areaName: string | null;
  address: string | null;
  amount: number;
  driverId: number;
  driverName: string | null;
  status: OrderStatus;
  commission: number;
  notes: string | null;
  createdAt: string;
  deliveredAt: string | null;
  version: number;
}

export interface OrderInput {
  orderDate: string;
  reference: string | null;
  customerName: string | null;
  customerPhone: string;
  areaId: number;
  address: string | null;
  amount: number;
  driverId: number;
  notes: string | null;
  status: OrderStatus;
  version: number;
}

export interface DaySummary {
  total: number;
  assigned: number;
  delivered: number;
  returned: number;
  deliveredAmount: number;
  deliveredCommission: number;
  net: number;
}

export interface Settlement {
  deliveredCount: number;
  returnedCount: number;
  collectedAmount: number;
  commission: number;
  previousBalance: number;
  amountDue: number;
  amountReceived: number;
  /** due − received: positive = the driver still owes it, negative = the company owes the driver. */
  balance: number;
  notes: string | null;
  settledAt: string;
  settledBy: string;
}

export interface SettlementRow {
  driverId: number;
  driverName: string;
  driverPhone: string;
  summary: DaySummary;
  dayNet: number;
  carried: number;
  due: number;
  isSettled: boolean;
  hasOpenOrders: boolean;
  canReopen: boolean;
  settled: Settlement | null;
}

export interface SearchResult {
  items: Order[];
  totalCount: number;
  summary: DaySummary;
}

export interface TaskListRow {
  no: number;
  issueNum: string;
  client: string;
  customer: string;
  phone: string;
  address: string;
  amount: number;
  driver: string;
}

export interface ParsedFile {
  fileName: string;
  date: string | null;
  rows: TaskListRow[];
  footerCount: number | null;
  footerTotal: number | null;
  rowsTotal: number;
  warnings: string[];
}

export interface ParseResult {
  files: ParsedFile[];
  areaMatches: Record<string, number | null>;
  driverMatches: Record<string, number | null>;
  existingReferences: string[];
}

export interface ImportOutcome {
  issueNum: string;
  error: string | null;
}

export type Role = 'Admin' | 'Staff';

export interface UserRow {
  id: string;
  userName: string;
  fullName: string;
  role: Role;
  isDisabled: boolean;
}
